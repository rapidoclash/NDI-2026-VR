// WebSocket endpoint of the voice guide: GET /api/visits/:code/voice (upgrade).
// Binary frames carry PCM16 at 24 kHz (up: microphone, down: the guide's voice); text frames are JSON messages.
// Close codes: 4400 invalid message, 4403 voice disabled, 4404 unknown visit, 4408 idle or too long,
// 4409 a voice session is already open for this visit, 4429 too many voice sessions from this IP.

import type { IncomingMessage, Server } from 'node:http';
import type { Duplex } from 'node:stream';
import { WebSocketServer, type WebSocket } from 'ws';
import { z } from 'zod';
import type { Config } from '../config.ts';
import type { Context } from '../tour.ts';
import type { ClientMessage, ServerMessage, VoiceSession } from './session.ts';

export type VoiceConfig = Pick<Config['voice'], 'enabled' | 'tier' | 'maxSessionMs' | 'idleMs'> & Pick<Config, 'trustProxy'>;

const PATH = /^\/api\/visits\/([^/?]+)\/voice(?:\?.*)?$/;
const MAX_SESSIONS_PER_IP = 2;
/** Largest frame accepted (1 s of audio at 24 kHz, 16-bit). */
const MAX_FRAME_BYTES = 48_000;

const Message = z.discriminatedUnion('type', [
  z.strictObject({ type: z.literal('start') }),
  z.strictObject({ type: z.literal('stop') }),
  z.strictObject({ type: z.literal('mute'), muted: z.boolean() }),
]);

export function attachVoice(
  server: Server,
  deps: {
    ctx: Context;
    config: VoiceConfig;
    makeSession(
      visit: { code: string; ip: string },
      send: (message: ServerMessage | Int16Array) => void,
      hangUp: () => void,
    ): VoiceSession;
  },
): void {
  const wss = new WebSocketServer({ noServer: true, maxPayload: MAX_FRAME_BYTES });
  const openVisits = new Set<string>();
  const perIp = new Map<string, number>();

  server.on('upgrade', (req: IncomingMessage, socket: Duplex, head: Buffer) => {
    const match = PATH.exec(req.url ?? '');
    if (!match) {
      socket.destroy();
      return;
    }
    let code: string;
    try {
      code = decodeURIComponent(match[1]!);
    } catch {
      socket.destroy(); // malformed percent-encoding
      return;
    }
    wss.handleUpgrade(req, socket, head, (ws) => accept(ws, code, clientIp(req, deps.config.trustProxy)));
  });

  function accept(ws: WebSocket, rawCode: string, ip: string): void {
    if (!deps.config.enabled) return ws.close(4403, 'voice disabled');
    const visit = deps.ctx.visits.find(rawCode);
    if (!visit) return ws.close(4404, 'unknown visit');
    if (openVisits.has(visit.code)) return ws.close(4409, 'voice session already open');
    if ((perIp.get(ip) ?? 0) >= MAX_SESSIONS_PER_IP) return ws.close(4429, 'too many voice sessions');

    openVisits.add(visit.code);
    perIp.set(ip, (perIp.get(ip) ?? 0) + 1);
    const send = (message: ServerMessage | Int16Array) => {
      if (ws.readyState !== ws.OPEN) return;
      if (message instanceof Int16Array) ws.send(Buffer.from(message.buffer, message.byteOffset, message.byteLength));
      else ws.send(JSON.stringify(message));
    };
    // Protocol errors (oversized frame, invalid UTF-8…): ws closes the socket; without a listener they would crash the process.
    ws.on('error', (error) => console.error('voice socket:', error.message));
    const session = deps.makeSession({ code: visit.code, ip }, send, () => ws.close(1011, 'speech engine lost'));

    let idle: NodeJS.Timeout;
    const resetIdle = () => {
      clearTimeout(idle);
      idle = setTimeout(() => ws.close(4408, 'idle'), deps.config.idleMs);
    };
    resetIdle();
    const lifetime = setTimeout(() => ws.close(4408, 'session too long'), deps.config.maxSessionMs);

    ws.on('message', (data, isBinary) => {
      const bytes = Buffer.isBuffer(data) ? data : Buffer.concat(Array.isArray(data) ? data : [Buffer.from(data)]);
      if (isBinary) {
        resetIdle();
        const samples = new Int16Array(Math.floor(bytes.length / 2));
        for (let i = 0; i < samples.length; i++) samples[i] = bytes.readInt16LE(i * 2);
        session.onAudio(samples);
        return;
      }
      let message: ClientMessage;
      try {
        message = Message.parse(JSON.parse(bytes.toString('utf8')));
      } catch {
        ws.close(4400, 'invalid message');
        return;
      }
      session.onMessage(message);
    });

    ws.on('close', () => {
      clearTimeout(idle);
      clearTimeout(lifetime);
      session.close();
      openVisits.delete(visit.code);
      const count = (perIp.get(ip) ?? 1) - 1;
      if (count > 0) perIp.set(ip, count);
      else perIp.delete(ip);
    });
  }
}

/**
 * The client's address, as Express computes it with a numeric `trust proxy`: trust that many hops from the socket,
 * walking X-Forwarded-For from the right.
 */
export function clientIp(req: IncomingMessage, trustProxy: number): string {
  const forwarded = String(req.headers['x-forwarded-for'] ?? '')
    .split(',')
    .map((a) => a.trim())
    .filter(Boolean)
    .reverse();
  const chain = [req.socket.remoteAddress ?? '', ...forwarded];
  return chain[Math.min(trustProxy, chain.length - 1)]!;
}
