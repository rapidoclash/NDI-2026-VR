// Knowledge base: learned answers (pending → validated / rejected), reference documents, review and retention.

import assert from 'node:assert/strict';
import { mkdtempSync, readFileSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test } from 'vitest';
import { fakeEmbedder } from '../test-cases/fake-embedder.ts';
import { KnowledgeBase, KnowledgeRefused, type ProposeInput } from './index.ts';

let now = new Date('2026-12-07T10:00:00Z');
const clock = () => now;
const day = 86_400_000;

const input = (over: Partial<ProposeInput> = {}): ProposeInput => ({
  question: 'Qui a inventé la cellule solaire pérovskite ?',
  answer: 'Tsutomu Miyasaka, en 2009.',
  sources: [{ kind: 'url', url: 'https://public.test/p' }],
  quote: 'Miyasaka publie en 2009.',
  tags: { exhibit: 'perovskite', room: 'energie' },
  scope: 'general',
  asOf: '2026-12-07',
  models: { expert: 'e', verifier: 'v' },
  ...over,
});

const open = (over: Partial<Parameters<typeof KnowledgeBase.open>[0]> = {}) =>
  KnowledgeBase.open({ embedder: fakeEmbedder(), reviewMonths: 6, rejectedTtlMonths: 3, now: clock, ...over });

test('search returns documents and validated answers, never pending or rejected ones', async () => {
  now = new Date('2026-12-07T10:00:00Z');
  const kb = await open();
  await kb.indexDocuments('museum', [{ id: 'exhibit:perovskite', text: 'Cellule solaire pérovskite, Miyasaka, 2009', tags: { room: 'energie' } }]);
  const pending = await kb.propose(input());
  const rejected = await kb.propose(input({ answer: 'Miyasaka, cellule pérovskite rejetée.' }));
  await kb.reject(rejected.id, 'Alice', 'faux');
  let ids = (await kb.search('cellule solaire pérovskite Miyasaka')).map((h) => h.entry.id);
  assert.deepEqual(ids, ['exhibit:perovskite']);

  await kb.validate(pending.id, 'Alice');
  ids = (await kb.search('cellule solaire pérovskite Miyasaka')).map((h) => h.entry.id);
  assert.deepEqual(ids.sort(), ['exhibit:perovskite', pending.id].sort());
});

test('search filters by tags and orders by score', async () => {
  const kb = await open();
  await kb.indexDocuments('museum', [
    { id: 'a', text: 'fusion tokamak ITER', tags: { room: 'energie' } },
    { id: 'b', text: 'fusion tokamak', tags: { room: 'espace' } },
    { id: 'c', text: 'fusion', tags: { room: 'energie' } },
  ]);
  const hits = await kb.search('fusion tokamak ITER', { tags: { room: 'energie' } });
  assert.deepEqual(hits.map((h) => h.entry.id), ['a', 'c']);
  assert.ok(hits[0]!.score > hits[1]!.score);
  assert.deepEqual((await kb.search('fusion tokamak ITER', { limit: 1 })).map((h) => h.entry.id), ['a']);
  assert.deepEqual((await kb.search('fusion tokamak ITER', { minScore: 0.99 })).map((h) => h.entry.id), ['a']);
});

test('a present-scope answer gets reviewAt = validation + reviewMonths, and is not served once reviewAt has passed', async () => {
  now = new Date('2026-12-07T10:00:00Z');
  const kb = await open();
  const entry = await kb.propose(input({ scope: 'present', question: 'Où en sont les batteries sodium aujourd’hui ?', answer: 'Produites en série.' }));
  assert.equal(entry.reviewAt, null);
  const validated = await kb.validate(entry.id, 'Alice');
  assert.equal(validated.reviewAt, '2027-06-07');
  assert.equal((await kb.search('batteries sodium série')).length, 1);
  now = new Date('2027-06-08T10:00:00Z');
  assert.equal((await kb.search('batteries sodium série')).length, 0);
  now = new Date('2026-12-07T10:00:00Z');
});

test('a general-scope answer has no review date', async () => {
  const kb = await open();
  const entry = await kb.propose(input());
  assert.equal((await kb.validate(entry.id, 'Alice')).reviewAt, null);
});

test('sweep sends validated entries past reviewAt back to pending', async () => {
  now = new Date('2026-12-07T10:00:00Z');
  const kb = await open();
  const entry = await kb.propose(input({ scope: 'present' }));
  await kb.validate(entry.id, 'Alice');
  now = new Date('2027-06-08T10:00:00Z');
  await kb.sweep();
  assert.equal(kb.get(entry.id)!.status, 'pending');
  assert.deepEqual(kb.list('pending').map((e) => e.id), [entry.id]);
  now = new Date('2026-12-07T10:00:00Z');
});

test('sweep deletes rejected entries older than rejectedTtlMonths and keeps younger ones', async () => {
  now = new Date('2026-09-06T10:00:00Z');
  const kb = await open();
  const old = await kb.propose(input());
  await kb.reject(old.id, 'Alice', 'faux');
  now = new Date('2026-10-07T10:00:00Z');
  const young = await kb.propose(input({ answer: 'Autre.' }));
  await kb.reject(young.id, 'Alice', 'faux');
  now = new Date(new Date('2026-12-06T10:00:00Z').getTime() + day); // 3 months + 1 day after the old rejection
  await kb.sweep();
  assert.equal(kb.get(old.id), undefined);
  assert.equal(kb.get(young.id)!.status, 'rejected');
  now = new Date('2026-12-07T10:00:00Z');
});

test('propose calls the guard and throws KnowledgeRefused with its reason', async () => {
  const kb = await open({ guard: (i) => (i.tags.exhibit === 'batterie' ? 'fiction' : null) });
  await assert.rejects(kb.propose(input({ tags: { exhibit: 'batterie' } })), (e: unknown) => e instanceof KnowledgeRefused && e.reason === 'fiction');
  assert.equal(kb.list('pending').length, 0);
  await kb.propose(input());
  assert.equal(kb.list('pending').length, 1);
});

test('propose stores the entry as pending with dates and no reviewer', async () => {
  const kb = await open();
  const entry = await kb.propose(input());
  assert.equal(entry.kind, 'answer');
  assert.equal(entry.status, 'pending');
  assert.equal(entry.createdAt, '2026-12-07T10:00:00.000Z');
  assert.equal(entry.reviewer, null);
  assert.equal(entry.decidedAt, null);
});

test('validate and reject record reviewer, date and reason', async () => {
  const kb = await open();
  const a = await kb.validate((await kb.propose(input())).id, 'Alice');
  assert.equal(a.reviewer, 'Alice');
  assert.equal(a.decidedAt, '2026-12-07T10:00:00.000Z');
  const b = await kb.reject((await kb.propose(input())).id, 'Bob', 'source morte');
  assert.equal(b.status, 'rejected');
  assert.equal(b.rejectReason, 'source morte');
  await assert.rejects(kb.validate('inconnu', 'Alice'), /inconnu/);
});

test('validate with edits re-embeds the entry', async () => {
  const kb = await open();
  const entry = await kb.propose(input());
  await kb.validate(entry.id, 'Alice', { answer: 'Une équipe japonaise de Yokohama.' });
  assert.equal(kb.get(entry.id)!.answer, 'Une équipe japonaise de Yokohama.');
  const hits = await kb.search('équipe japonaise Yokohama', { minScore: 0.3 });
  assert.deepEqual(hits.map((h) => h.entry.id), [entry.id]);
});

test('indexDocuments replaces all documents of the same source and leaves other sources', async () => {
  const kb = await open();
  await kb.indexDocuments('museum', [{ id: 'm1', text: 'fusion', tags: {} }, { id: 'm2', text: 'fusion tokamak', tags: {} }]);
  await kb.indexDocuments('other', [{ id: 'o1', text: 'fusion', tags: {} }]);
  await kb.indexDocuments('museum', [{ id: 'm3', text: 'fusion', tags: {} }]);
  assert.deepEqual((await kb.search('fusion')).map((h) => h.entry.id).sort(), ['m3', 'o1']);
});

test('the file survives a reopen', async () => {
  const file = join(mkdtempSync(join(tmpdir(), 'kb-')), 'knowledge.json');
  const kb = await open({ file });
  const entry = await kb.propose(input());
  await kb.validate(entry.id, 'Alice');
  await kb.indexDocuments('museum', [{ id: 'm1', text: 'pérovskite Miyasaka', tags: {} }]);
  const before = (await kb.search('pérovskite Miyasaka')).map((h) => h.entry.id);
  const again = await open({ file });
  assert.deepEqual((await again.search('pérovskite Miyasaka')).map((h) => h.entry.id), before);
  assert.equal(JSON.parse(readFileSync(file, 'utf8')).embeddingModel, 'fake-1');
});

test('open re-embeds every record when the stored embedding model differs', async () => {
  const file = join(mkdtempSync(join(tmpdir(), 'kb-')), 'knowledge.json');
  const first = await open({ file, embedder: fakeEmbedder('fake-0') });
  await first.indexDocuments('museum', [{ id: 'm1', text: 'pérovskite', tags: {} }]);
  // Corrupt the stored vectors: only a re-embedding makes the search work again.
  const data = JSON.parse(readFileSync(file, 'utf8'));
  for (const r of data.records) r.vector = r.vector.map(() => 0);
  writeFileSync(file, JSON.stringify(data));
  const embedder = fakeEmbedder('fake-1');
  const kb = await open({ file, embedder });
  assert.ok(embedder.calls > 0);
  assert.deepEqual((await kb.search('pérovskite')).map((h) => h.entry.id), ['m1']);
  assert.equal(JSON.parse(readFileSync(file, 'utf8')).embeddingModel, 'fake-1');
});

test('search propagates an embedder error', async () => {
  const kb = await open({ embedder: fakeEmbedder('fake-1', { fail: true }) });
  await assert.rejects(kb.search('fusion'), /unavailable/);
});
