// Voice WebSocket endpoint: /api/visits/:code/voice, close codes, limits.

import assert from 'node:assert/strict';
import { createServer, type Server } from 'node:http';
import type { AddressInfo } from 'node:net';
import { afterAll, test } from 'vitest';
import WebSocket from 'ws';
import { BusyVisits } from '../guide.ts';
import { testMuseum } from '../test-fixture.ts';
import { VisitStore } from '../visits.ts';
import { attachVoice, type VoiceConfig } from './endpoint.ts';
import type { SpeechToText, TextToSpeech } from './engines.ts';
import { queue } from './queue.ts';
import { VoiceSession } from './session.ts';

const visits = new VisitStore({ ttlMs: 60_000, maxVisits: 100, maxVisitsPerIp: 50, maxStreamsPerVisit: 5 });
const ctx = { museum: testMuseum(), visits };
const stt: SpeechToText = {
  streaming: true,
  open() {
    const q = queue<never>();
    return { push() {}, end() {}, events: q.iterable, close: () => q.end() };
  },
};
const tts: TextToSpeech = { async *speak() {} };
const servers: Server[] = [];
afterAll(() => {
  visits.closeAll();
  for (const s of servers) {
    s.closeAllConnections();
    s.close();
  }
});

function serve(config: Partial<VoiceConfig> = {}) {
  const server = createServer();
  servers.push(server);
  const busy = new BusyVisits();
  attachVoice(server, {
    ctx,
    config: { enabled: true, tier: 'boost', maxSessionMs: 60_000, idleMs: 60_000, trustProxy: 0, ...config },
    makeSession: (visit, send) => new VoiceSession({ tier: 'boost', stt, tts, busy, visitCode: visit.code, runTurn: async () => {} }, send),
  });
  server.listen(0);
  return `ws://localhost:${(server.address() as AddressInfo).port}`;
}

/** Opens a socket and resolves with its first message (parsed) or its close code. */
function connect(url: string, headers: Record<string, string> = {}) {
  const socket = new WebSocket(url, { headers });
  const first = new Promise<{ message?: unknown; code?: number }>((resolve) => {
    socket.once('message', (data) => resolve({ message: JSON.parse(String(data)) }));
    socket.once('close', (code) => resolve({ code }));
  });
  const closed = new Promise<number>((resolve) => socket.once('close', resolve));
  return { socket, first, closed };
}

const base = serve();
const newVisit = () => visits.create('10.1.1.1', 'hall').code;

test('ready message carries tier and sampleRate 24000', async () => {
  const c = connect(`${base}/api/visits/${newVisit()}/voice`);
  assert.deepEqual((await c.first).message, { type: 'ready', tier: 'boost', sampleRate: 24000 });
  c.socket.close();
});

test('4404 for an unknown visit', async () => {
  assert.equal(await connect(`${base}/api/visits/MUSE-AAAA-BBBB/voice`).closed, 4404);
});

test('4403 when voice is disabled', async () => {
  assert.equal(await connect(`${serve({ enabled: false })}/api/visits/${newVisit()}/voice`).closed, 4403);
});

test('a second session for the same visit → 4409', async () => {
  const code = newVisit();
  const a = connect(`${base}/api/visits/${code}/voice`);
  await a.first;
  assert.equal(await connect(`${base}/api/visits/${code}/voice`).closed, 4409);
  a.socket.close();
});

test('invalid JSON message → 4400', async () => {
  const c = connect(`${base}/api/visits/${newVisit()}/voice`);
  await c.first;
  c.socket.send('{"type":"dance"}');
  assert.equal(await c.closed, 4400);
});

test('idle timeout → 4408; audio resets it', async () => {
  const url = serve({ idleMs: 150 });
  const c = connect(`${url}/api/visits/${newVisit()}/voice`);
  await c.first;
  const start = Date.now();
  const keepAlive = setInterval(() => c.socket.send(new Uint8Array(8)), 50);
  await new Promise((r) => setTimeout(r, 300));
  clearInterval(keepAlive);
  assert.equal(await c.closed, 4408);
  assert.ok(Date.now() - start >= 400);
});

test('at most 2 voice sessions per IP → 4429', async () => {
  const url = serve();
  const a = connect(`${url}/api/visits/${newVisit()}/voice`);
  const b = connect(`${url}/api/visits/${newVisit()}/voice`);
  await Promise.all([a.first, b.first]);
  assert.equal(await connect(`${url}/api/visits/${newVisit()}/voice`).closed, 4429);
  a.socket.close();
  b.socket.close();
});

test('another path is refused', async () => {
  const socket = new WebSocket(`${base}/api/other`);
  const outcome = await new Promise<string>((resolve) => {
    socket.once('error', () => resolve('error'));
    socket.once('open', () => resolve('open'));
  });
  assert.equal(outcome, 'error');
});

test('an oversized frame closes that socket only; the server keeps serving', async () => {
  const c = connect(`${base}/api/visits/${newVisit()}/voice`);
  await c.first;
  c.socket.send(Buffer.alloc(100_000));
  assert.equal(await c.closed, 1009);
  const d = connect(`${base}/api/visits/${newVisit()}/voice`);
  assert.equal(((await d.first).message as { type: string }).type, 'ready');
  d.socket.close();
});

test('a malformed percent-encoding in the path is refused; the server keeps serving', async () => {
  const bad = new WebSocket(`${base}/api/visits/%E0%A4%A/voice`);
  const outcome = await new Promise<string>((resolve) => {
    bad.once('error', () => resolve('error'));
    bad.once('close', (code) => resolve(String(code)));
  });
  assert.ok(outcome === 'error' || outcome === '4404');
  const d = connect(`${base}/api/visits/${newVisit()}/voice`);
  assert.equal(((await d.first).message as { type: string }).type, 'ready');
  d.socket.close();
});

test('behind a trusted proxy, the per-IP limit counts the forwarded client address', async () => {
  const url = serve({ trustProxy: 1 });
  const open = [1, 2, 3].map((i) => connect(`${url}/api/visits/${newVisit()}/voice`, { 'X-Forwarded-For': `203.0.113.${i}` }));
  for (const c of open) assert.equal(((await c.first).message as { type: string }).type, 'ready');
  const same = [1, 2].map(() => connect(`${url}/api/visits/${newVisit()}/voice`, { 'X-Forwarded-For': '198.51.100.7' }));
  for (const c of same) await c.first;
  assert.equal(await connect(`${url}/api/visits/${newVisit()}/voice`, { 'X-Forwarded-For': '198.51.100.7' }).closed, 4429);
  for (const c of [...open, ...same]) c.socket.close();
});
