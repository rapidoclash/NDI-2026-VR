// Museum adapter of the knowledge base: what gets indexed, and the fiction guard (cases in test-cases/fiction.ts).

import assert from 'node:assert/strict';
import { describe, test } from 'vitest';
import { museumDocuments, museumGuard } from './knowledge-museum.ts';
import { GUARD_CASES } from './test-cases/fiction.ts';
import { testMuseum } from './test-fixture.ts';

const museum = testMuseum();

test('museumDocuments indexes reel exhibits only, tagged with exhibit and room', () => {
  const docs = museumDocuments(museum);
  assert.deepEqual(docs.map((d) => d.id).sort(), ['exhibit:fusion', 'exhibit:ingenuity', 'exhibit:perovskite']);
  const perovskite = docs.find((d) => d.id === 'exhibit:perovskite')!;
  assert.deepEqual(perovskite.tags, { exhibit: 'perovskite', room: 'energie' });
  for (const part of ['Cellule solaire pérovskite', '2009', 'Tsutomu Miyasaka', 'Énergie']) assert.ok(perovskite.text.includes(part), part);
  assert.ok(!docs.some((d) => d.text.includes('Batterie de quartier')), 'a fiction sheet was indexed');
});

describe('museumGuard', () => {
  const guard = museumGuard(museum);
  for (const c of GUARD_CASES) {
    test(c.name, () => {
      const reason = guard(c.input);
      if (c.accepted) assert.equal(reason, null);
      else assert.equal(typeof reason, 'string');
    });
  }
});
