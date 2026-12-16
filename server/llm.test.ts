// OpenAI-compatible connectors: chat (streamed, with tools) and embeddings, for any provider.

import assert from 'node:assert/strict';
import { test } from 'vitest';
import { completeText, openAiChatModel, openAiEmbedder } from './llm.ts';

type Recorded = { url: string; init: RequestInit };

function fakeFetch(body: string, contentType = 'text/event-stream') {
  const calls: Recorded[] = [];
  const impl = (async (url: string | URL, init?: RequestInit) => {
    calls.push({ url: String(url), init: init ?? {} });
    return new Response(body, { status: 200, headers: { 'content-type': contentType } });
  }) as typeof fetch;
  return { impl, calls };
}

const sse = (...chunks: unknown[]) => chunks.map((c) => `data: ${JSON.stringify(c)}\n\n`).join('') + 'data: [DONE]\n\n';
const request = { messages: [{ role: 'user' as const, content: 'Bonjour' }], tools: [], toolChoice: 'auto' as const, maxTokens: 50 };

async function collect<T>(it: AsyncIterable<T>): Promise<T[]> {
  const out: T[] = [];
  for await (const x of it) out.push(x);
  return out;
}

test('openAiChatModel posts to baseUrl/chat/completions with model, extraBody and bearer key', async () => {
  const net = fakeFetch(sse({ choices: [{ delta: { content: 'Salut' } }] }));
  const model = openAiChatModel(
    { baseUrl: 'https://example.test/v1', apiKey: 'k', model: 'm', extraBody: { provider: { data_collection: 'deny' } }, headers: { 'X-Title': 'Musée' } },
    net.impl,
  );
  const events = await collect(model(request, AbortSignal.timeout(1000)));
  assert.deepEqual(events, [{ type: 'text', text: 'Salut' }]);
  const { url, init } = net.calls[0]!;
  assert.equal(url, 'https://example.test/v1/chat/completions');
  const headers = new Headers(init.headers);
  assert.equal(headers.get('authorization'), 'Bearer k');
  assert.equal(headers.get('x-title'), 'Musée');
  const body = JSON.parse(String(init.body));
  assert.equal(body.model, 'm');
  assert.equal(body.stream, true);
  assert.deepEqual(body.provider, { data_collection: 'deny' });
});

test('openAiChatModel omits Authorization when there is no apiKey (Ollama)', async () => {
  const net = fakeFetch(sse({ choices: [{ delta: { content: 'x' } }] }));
  await collect(openAiChatModel({ baseUrl: 'http://localhost:11434/v1/', model: 'qwen' }, net.impl)(request, AbortSignal.timeout(1000)));
  assert.equal(new Headers(net.calls[0]!.init.headers).get('authorization'), null);
  assert.equal(net.calls[0]!.url, 'http://localhost:11434/v1/chat/completions');
});

test('openAiChatModel assembles streamed tool calls', async () => {
  const net = fakeFetch(
    sse(
      { choices: [{ delta: { tool_calls: [{ index: 0, id: 'a', function: { name: 'move_', arguments: '{"to"' } }] } }] },
      { choices: [{ delta: { tool_calls: [{ index: 0, function: { name: 'visitor', arguments: ':"hall"}' } }] } }] },
    ),
  );
  const events = await collect(openAiChatModel({ baseUrl: 'https://e.test', model: 'm' }, net.impl)(request, AbortSignal.timeout(1000)));
  assert.deepEqual(events, [{ type: 'tool_calls', calls: [{ id: 'a', type: 'function', function: { name: 'move_visitor', arguments: '{"to":"hall"}' } }] }]);
});

test('openAiEmbedder returns embeddings in input order', async () => {
  const net = fakeFetch(
    JSON.stringify({ data: [{ index: 1, embedding: [0, 1] }, { index: 0, embedding: [1, 0] }] }),
    'application/json',
  );
  const embedder = openAiEmbedder({ baseUrl: 'https://e.test/v1', apiKey: 'k', model: 'emb' }, net.impl);
  assert.equal(embedder.model, 'emb');
  assert.deepEqual(await embedder.embed(['a', 'b']), [[1, 0], [0, 1]]);
  assert.equal(net.calls[0]!.url, 'https://e.test/v1/embeddings');
  assert.deepEqual(JSON.parse(String(net.calls[0]!.init.body)), { model: 'emb', input: ['a', 'b'] });
});

test('openAiEmbedder throws on an HTTP error', async () => {
  const impl = (async () => new Response('nope', { status: 500 })) as typeof fetch;
  await assert.rejects(openAiEmbedder({ baseUrl: 'https://e.test', model: 'emb' }, impl).embed(['a']), /500/);
});

test('completeText joins the text events and sends no tools', async () => {
  const net = fakeFetch(sse({ choices: [{ delta: { content: 'Bon' } }] }, { choices: [{ delta: { content: 'jour' } }] }));
  const model = openAiChatModel({ baseUrl: 'https://e.test', model: 'm' }, net.impl);
  assert.equal(await completeText(model, [{ role: 'user', content: 'x' }], 100, AbortSignal.timeout(1000)), 'Bonjour');
  const body = JSON.parse(String(net.calls[0]!.init.body));
  // Some providers (OpenAI among them) refuse an empty tools array, or tool_choice without tools.
  assert.ok(!('tools' in body), 'tools sent');
  assert.ok(!('tool_choice' in body), 'tool_choice sent');
  assert.equal(body.max_tokens, 100);
});
