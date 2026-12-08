// Turn limits of the voice guide: same numbers as the chat (per IP and per visit, per minute).

import assert from 'node:assert/strict';
import { test } from 'vitest';
import { TurnLimiter } from './limits.ts';

test('allows `limit` turns per key and window, then refuses until the window passes', () => {
  let now = 0;
  const limiter = new TurnLimiter(2, 60_000, () => now);
  assert.equal(limiter.take('a'), true);
  assert.equal(limiter.take('a'), true);
  assert.equal(limiter.take('a'), false);
  assert.equal(limiter.take('b'), true);
  now = 60_001;
  assert.equal(limiter.take('a'), true);
});
