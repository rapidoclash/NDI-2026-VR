// Boost tier engines: Kyutai STT and TTS served by moshi-server (msgpack over WebSocket).
// The fake server below speaks the protocol recorded in docs/voice.md (to confirm by the spike, Task 1).

import assert from 'node:assert/strict';
import type { AddressInfo } from 'node:net';
import { decode, encode } from '@msgpack/msgpack';
import { afterAll, test } from 'vitest';
import { WebSocketServer, type WebSocket } from 'ws';
import type { SttEvent } from './engines.ts';
import { END_OF_TURN_THRESHOLD, KYUTAI_FRAME, kyutaiStt, kyutaiTts } from './kyutai.ts';

type Msg = Record<string, unknown>;
const servers: WebSocketServer[] = [];
afterAll(() => servers.forEach((s) => s.close()));

/** A moshi-server stand-in; `onConnection` gets the socket, the URL and the headers of each client. */
function fakeServer(onConnection: (socket: WebSocket, url: string, headers: Record<string, unknown>) => void) {
  const server = new WebSocketServer({ port: 0 });
  servers.push(server);
  server.on('connection', (socket, req) => onConnection(socket, req.url ?? '', req.headers));
  return `ws://localhost:${(server.address() as AddressInfo).port}`;
}
const send = (socket: WebSocket, msg: Msg) => socket.send(encode(msg));
const until = async (p: () => boolean) => {
  for (let i = 0; i < 300; i++) {
    if (p()) return;
    await new Promise((r) => setTimeout(r, 5));
  }
  assert.fail('timed out');
};

test('stt sends 1920-sample float frames on /api/asr-streaming with the api key header', async () => {
  const received: Msg[] = [];
  let path = '';
  let key: unknown;
  const url = fakeServer((socket, u, headers) => {
    path = u;
    key = headers['kyutai-api-key'];
    socket.on('message', (data) => received.push(decode(data as Buffer) as Msg));
  });
  const stream = kyutaiStt({ url, apiKey: 'k' }).open(new AbortController().signal);
  stream.push(new Int16Array(1000));
  stream.push(new Int16Array(3000)); // 4000 samples: 2 full frames, 160 kept for later
  await until(() => received.length === 2);
  assert.equal(path, '/api/asr-streaming');
  assert.equal(key, 'k');
  assert.equal(KYUTAI_FRAME, 1920);
  for (const m of received) {
    assert.equal(m.type, 'Audio');
    assert.equal((m.pcm as number[]).length, 1920);
  }
  stream.close();
});

test('stt yields speech_start, partials and one final when the end-of-turn probability passes the threshold', async () => {
  const url = fakeServer((socket) => {
    send(socket, { type: 'Ready' });
    send(socket, { type: 'Word', text: 'Bonjour', start_time: 0.1 });
    send(socket, { type: 'Step', step_idx: 1, prs: [0, 0, 0.1, 0] });
    send(socket, { type: 'Word', text: 'guide', start_time: 0.5 });
    send(socket, { type: 'Step', step_idx: 2, prs: [0, 0, END_OF_TURN_THRESHOLD + 0.1, 0] });
    send(socket, { type: 'Step', step_idx: 3, prs: [0, 0, 0.9, 0] }); // no new word: no second final
    send(socket, { type: 'Word', text: 'Encore', start_time: 2 });
  });
  const stt = kyutaiStt({ url });
  assert.equal(stt.streaming, true);
  const stream = stt.open(new AbortController().signal);
  const events: SttEvent[] = [];
  void (async () => {
    for await (const e of stream.events) events.push(e);
  })();
  await until(() => events.length === 6);
  assert.deepEqual(events, [
    { type: 'speech_start' },
    { type: 'partial', text: 'Bonjour' },
    { type: 'partial', text: 'Bonjour guide' },
    { type: 'final', text: 'Bonjour guide' },
    { type: 'speech_start' },
    { type: 'partial', text: 'Encore' },
  ]);
  stream.close();
});

test('tts sends Text then Eos and yields audio frames until the server closes', async () => {
  const received: Msg[] = [];
  let path = '';
  const url = fakeServer((socket, u) => {
    path = u;
    socket.on('message', (data) => {
      const m = decode(data as Buffer) as Msg;
      received.push(m);
      if (m.type === 'Eos') {
        send(socket, { type: 'Audio', pcm: [0, 0.5] });
        send(socket, { type: 'Audio', pcm: [-0.5] });
        socket.close();
      }
    });
  });
  const tts = kyutaiTts({ url, voice: 'expresso/fr.wav', apiKey: 'k' });
  const chunks: Int16Array[] = [];
  for await (const c of tts.speak('Bonjour.', new AbortController().signal)) chunks.push(c);
  assert.deepEqual(received, [{ type: 'Text', text: 'Bonjour.' }, { type: 'Eos' }]);
  assert.deepEqual(chunks.flatMap((c) => [...c]), [0, 16384, -16384]);
  assert.match(path, /^\/api\/tts_streaming\?/);
  const query = new URLSearchParams(path.split('?')[1]);
  assert.equal(query.get('voice'), 'expresso/fr.wav');
  assert.equal(query.get('format'), 'PcmMessagePack');
});

test('tts closes the socket when the signal aborts', async () => {
  let closed = false;
  const url = fakeServer((socket) => {
    socket.on('close', () => (closed = true));
    socket.on('message', () => send(socket, { type: 'Audio', pcm: [0.1] }));
  });
  const controller = new AbortController();
  const it = kyutaiTts({ url, voice: 'v' }).speak('Bonjour.', controller.signal);
  for await (const _ of it) {
    controller.abort();
  }
  await until(() => closed);
});

test('stt survives a message that is not msgpack (unverified protocol)', async () => {
  const url = fakeServer((socket) => {
    socket.send('not msgpack', { binary: false });
    send(socket, { type: 'Word', text: 'bonjour' });
  });
  const stream = kyutaiStt({ url }).open(new AbortController().signal);
  const seen: SttEvent[] = [];
  void (async () => {
    for await (const e of stream.events) seen.push(e);
  })();
  await until(() => seen.some((e) => e.type === 'partial'));
  stream.close();
});
