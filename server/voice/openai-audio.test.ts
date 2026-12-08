// Light tier engines: speaches (faster-whisper + Piper) through the OpenAI audio API.

import assert from 'node:assert/strict';
import { test } from 'vitest';
import type { SttEvent } from './engines.ts';
import { openAiStt, openAiTts } from './openai-audio.ts';

async function collect<T>(it: AsyncIterable<T>): Promise<T[]> {
  const out: T[] = [];
  for await (const x of it) out.push(x);
  return out;
}

test('stt posts one wav with language fr on end() and yields one final', async () => {
  const calls: { url: string; form: FormData }[] = [];
  const fetchImpl = (async (url: string | URL, init?: RequestInit) => {
    calls.push({ url: String(url), form: init!.body as FormData });
    return Response.json({ text: ' Bonjour le guide. ' });
  }) as typeof fetch;
  const stt = openAiStt({ url: 'http://speaches:8000/', model: 'whisper-small', fetch: fetchImpl });
  assert.equal(stt.streaming, false);
  const stream = stt.open(new AbortController().signal);
  stream.push(new Int16Array(480));
  stream.push(new Int16Array(480));
  assert.equal(calls.length, 0, 'posted before end()');
  stream.end();
  const events = await collect(stream.events);
  assert.deepEqual(events, [{ type: 'final', text: 'Bonjour le guide.' }] satisfies SttEvent[]);
  assert.equal(calls[0]!.url, 'http://speaches:8000/v1/audio/transcriptions');
  assert.equal(calls[0]!.form.get('language'), 'fr');
  assert.equal(calls[0]!.form.get('model'), 'whisper-small');
  const file = calls[0]!.form.get('file') as File;
  assert.equal(file.size, 44 + 960 * 2);
});

test('stt yields nothing for a blank transcript or no audio', async () => {
  const fetchImpl = (async () => Response.json({ text: '  ' })) as unknown as typeof fetch;
  const stream = openAiStt({ url: 'http://s', model: 'm', fetch: fetchImpl }).open(new AbortController().signal);
  stream.push(new Int16Array(10));
  stream.end();
  assert.deepEqual(await collect(stream.events), []);
  let called = false;
  const empty = openAiStt({ url: 'http://s', model: 'm', fetch: (async () => ((called = true), Response.json({ text: 'x' }))) as unknown as typeof fetch }).open(new AbortController().signal);
  empty.end();
  assert.deepEqual(await collect(empty.events), []);
  assert.equal(called, false);
});

test('tts posts the text and re-chunks an odd-length byte stream into whole samples', async () => {
  let body: Record<string, unknown> = {};
  const fetchImpl = (async (_url: string | URL, init?: RequestInit) => {
    body = JSON.parse(String(init!.body));
    const stream = new ReadableStream<Uint8Array>({
      start(c) {
        c.enqueue(Uint8Array.from([1, 0, 2]));
        c.enqueue(Uint8Array.from([0, 3, 0]));
        c.close();
      },
    });
    return new Response(stream, { headers: { 'content-type': 'audio/pcm' } });
  }) as typeof fetch;
  const tts = openAiTts({ url: 'http://speaches:8000', voice: 'fr_FR-siwis-medium', model: 'piper', rate: 24_000, fetch: fetchImpl });
  const chunks = await collect(tts.speak('Bonjour.', new AbortController().signal));
  assert.deepEqual(chunks.flatMap((c) => [...c]), [1, 2, 3]);
  assert.deepEqual(body, { model: 'piper', voice: 'fr_FR-siwis-medium', input: 'Bonjour.', response_format: 'pcm' });
});

test('tts resamples to 24 kHz when the engine rate differs', async () => {
  const fetchImpl = (async () => new Response(new Uint8Array(2 * 1600))) as unknown as typeof fetch;
  const tts = openAiTts({ url: 'http://s', voice: 'v', rate: 16_000, fetch: fetchImpl });
  const chunks = await collect(tts.speak('x', new AbortController().signal));
  assert.equal(chunks.reduce((n, c) => n + c.length, 0), 2400);
});

test('tts aborts the fetch when the signal aborts', async () => {
  let seen: AbortSignal | undefined;
  const fetchImpl = (async (_u: string | URL, init?: RequestInit) => {
    seen = init!.signal!;
    return new Response(new Uint8Array(4));
  }) as typeof fetch;
  const controller = new AbortController();
  const it = openAiTts({ url: 'http://s', voice: 'v', rate: 24_000, fetch: fetchImpl }).speak('x', controller.signal);
  controller.abort();
  await collect(it).catch(() => []);
  assert.equal(seen?.aborted, true);
});

test('stt caps an utterance at 30 s of audio (a client holding the button cannot fill the memory)', async () => {
  let size = 0;
  const fetchImpl = (async (_url: string | URL, init?: RequestInit) => {
    size = ((init!.body as FormData).get('file') as File).size;
    return Response.json({ text: 'ok' });
  }) as typeof fetch;
  const stream = openAiStt({ url: 'http://s', model: 'm', fetch: fetchImpl }).open(new AbortController().signal);
  for (let i = 0; i < 40; i++) stream.push(new Int16Array(24_000)); // 40 s
  stream.end();
  await collect(stream.events);
  assert.equal(size, 44 + 30 * 24_000 * 2);
});
