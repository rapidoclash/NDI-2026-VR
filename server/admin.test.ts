// Admin API of the knowledge base: list, validate (re-checking edited answers), reject; bearer token required.

import assert from 'node:assert/strict';
import type { AddressInfo } from 'node:net';
import { afterAll, beforeEach, test } from 'vitest';
import { createApp } from './app.ts';
import type { ExpertDeps } from './expert.ts';
import { KnowledgeBase, type ProposeInput } from './knowledge/index.ts';
import { museumGuard } from './knowledge-museum.ts';
import type { ChatModel } from './llm.ts';
import { fakeEmbedder } from './test-cases/fake-embedder.ts';
import { testMuseum } from './test-fixture.ts';
import { VisitStore } from './visits.ts';

const TOKEN = 'secret-token-0123456789';
const museum = testMuseum();
const visits = new VisitStore({ ttlMs: 60_000, maxVisits: 100, maxVisitsPerIp: 50, maxStreamsPerVisit: 5 });
const ctx = { museum, visits };
const limits = { site: 1000, api: 1000, mcp: 1000, newVisits: 1000 };

let kb: KnowledgeBase;
/** What the verifier answers to the next re-check. */
let verdict = { supported: true, quote: 'q', presentsFictionAsReal: false };
const verifier: ChatModel = async function* () {
  yield { type: 'text', text: JSON.stringify(verdict) };
};

beforeEach(async () => {
  kb = await KnowledgeBase.open({ embedder: fakeEmbedder(), reviewMonths: 6, rejectedTtlMonths: 3, guard: museumGuard(museum) });
  verdict = { supported: true, quote: 'q', presentsFictionAsReal: false };
});

const deps = (): ExpertDeps => ({
  museum,
  kb,
  expert: verifier,
  verifier,
  models: { expert: 'e', verifier: 'v' },
  fetchSource: async () => 'Miyasaka publie en 2009.',
});

const servers: ReturnType<ReturnType<typeof createApp>['listen']>[] = [];
afterAll(() => {
  visits.closeAll();
  for (const s of servers) {
    s.closeAllConnections();
    s.close();
  }
});

function serve(withAdmin = true) {
  const server = createApp(ctx, {
    trustProxy: 0,
    maxStreamsPerIp: 10,
    rateLimits: limits,
    bodyLimit: '32kb',
    ...(withAdmin ? { admin: { kb: () => kb, expert: () => deps(), token: TOKEN } } : {}),
  }).listen(0);
  servers.push(server);
  return `http://localhost:${(server.address() as AddressInfo).port}/api/admin/knowledge`;
}
const base = serve();
const noAdmin = serve(false);

const call = (url: string, init: RequestInit = {}, token: string | null = TOKEN) =>
  fetch(url, {
    ...init,
    headers: { 'Content-Type': 'application/json', ...(token ? { Authorization: `Bearer ${token}` } : {}), ...init.headers },
  });
const post = (url: string, body: unknown, token: string | null = TOKEN) => call(url, { method: 'POST', body: JSON.stringify(body) }, token);

const input: ProposeInput = {
  question: 'Qui a inventé la pérovskite ?',
  answer: 'Miyasaka, en 2009.',
  sources: [{ kind: 'url', url: 'https://public.test/p' }],
  quote: 'Miyasaka publie en 2009.',
  tags: { exhibit: 'perovskite', room: 'energie' },
  scope: 'general',
  asOf: '2026-12-07',
  models: { expert: 'e', verifier: 'v' },
};

test('401 without or with a wrong token', async () => {
  assert.equal((await call(`${base}?status=pending`, {}, null)).status, 401);
  assert.equal((await call(`${base}?status=pending`, {}, 'wrong-token-0123456789')).status, 401);
  assert.equal((await call(`${base}?status=pending`, {}, 'short')).status, 401);
});

test('404 when no ADMIN_TOKEN is configured', async () => {
  assert.equal((await call(`${noAdmin}?status=pending`)).status, 404);
});

test('lists entries by status', async () => {
  const entry = await kb.propose(input);
  const res = await call(`${base}?status=pending`);
  assert.equal(res.status, 200);
  assert.deepEqual(((await res.json()) as { entries: { id: string }[] }).entries.map((e) => e.id), [entry.id]);
  assert.equal((await call(`${base}?status=nope`)).status, 400);
});

test('validate records reviewer and decidedAt', async () => {
  const entry = await kb.propose(input);
  const res = await post(`${base}/${entry.id}/validate`, { reviewer: 'Alice' });
  assert.equal(res.status, 200);
  const saved = kb.get(entry.id)!;
  assert.equal(saved.status, 'validated');
  assert.equal(saved.reviewer, 'Alice');
  assert.ok(saved.decidedAt);
});

test('validate with an edited answer re-checks the sources and refuses unsupported edits with 422', async () => {
  const entry = await kb.propose(input);
  verdict = { supported: false, quote: '', presentsFictionAsReal: false };
  const refused = await post(`${base}/${entry.id}/validate`, { reviewer: 'Alice', answer: 'Albert Einstein.' });
  assert.equal(refused.status, 422);
  assert.equal(((await refused.json()) as { error: string }).error, 'unsupported');
  assert.equal(kb.get(entry.id)!.status, 'pending');

  verdict = { supported: true, quote: 'Miyasaka publie en 2009.', presentsFictionAsReal: false };
  const ok = await post(`${base}/${entry.id}/validate`, { reviewer: 'Alice', answer: 'Tsutomu Miyasaka, en 2009.' });
  assert.equal(ok.status, 200);
  assert.equal(kb.get(entry.id)!.answer, 'Tsutomu Miyasaka, en 2009.');
});

test('reject records the reason; a validated entry can be withdrawn', async () => {
  const entry = await kb.propose(input);
  await post(`${base}/${entry.id}/validate`, { reviewer: 'Alice' });
  const res = await post(`${base}/${entry.id}/reject`, { reviewer: 'Bob', reason: 'source morte' });
  assert.equal(res.status, 200);
  assert.equal(kb.get(entry.id)!.status, 'rejected');
  assert.equal(kb.get(entry.id)!.rejectReason, 'source morte');
});

test('400 on a missing reviewer or reason; 404 on an unknown entry', async () => {
  const entry = await kb.propose(input);
  assert.equal((await post(`${base}/${entry.id}/validate`, {})).status, 400);
  assert.equal((await post(`${base}/${entry.id}/validate`, { reviewer: 'x'.repeat(61) })).status, 400);
  assert.equal((await post(`${base}/${entry.id}/reject`, { reviewer: 'Bob' })).status, 400);
  assert.equal((await post(`${base}/inconnu/validate`, { reviewer: 'Alice' })).status, 404);
});
