// Starting the knowledge base never holds up or breaks the server's startup.

import assert from 'node:assert/strict';
import { test } from 'vitest';
import { startKnowledge } from './knowledge-setup.ts';
import type { ChatModel } from './llm.ts';
import { fakeEmbedder } from './test-cases/fake-embedder.ts';
import { testMuseum } from './test-fixture.ts';
import { VisitStore } from './visits.ts';

const museum = testMuseum();
const ctx = { museum, visits: new VisitStore({ ttlMs: 60_000, maxVisits: 10, maxVisitsPerIp: 10, maxStreamsPerVisit: 1 }) };
const model: ChatModel = async function* () {};
const options = (embedder: ReturnType<typeof fakeEmbedder>) => ({
  ctx,
  embedder,
  expert: model,
  verifier: model,
  models: { expert: 'e', verifier: 'v' },
  knowledge: { file: undefined, reviewMonths: 6, rejectedTtlMonths: 3 },
});

test('the embeddings provider being down does not stop the startup', async () => {
  const knowledge = await startKnowledge(options(fakeEmbedder('fake-1', { fail: true })));
  assert.ok(knowledge?.extras);
  await knowledge.indexed; // indexing failed, logged, never thrown
});

test('a slow embeddings provider does not hold the startup', async () => {
  const start = Date.now();
  const knowledge = await startKnowledge(options(fakeEmbedder('fake-1', { delayMs: 3_000 })));
  assert.ok(knowledge);
  assert.ok(Date.now() - start < 1_000, 'waited for the indexing');
});
