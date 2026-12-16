// Deterministic embedder for tests: a bag of words hashed into 64 dimensions, normalised.
// Texts sharing words get close vectors, so search results are predictable without a real model.

import type { Embedder } from '../llm.ts';

const DIMENSIONS = 64;

function hash(word: string): number {
  let h = 2166136261;
  for (const char of word) h = Math.imul(h ^ char.charCodeAt(0), 16777619);
  return Math.abs(h) % DIMENSIONS;
}

export function embedText(text: string): number[] {
  const vector = new Array<number>(DIMENSIONS).fill(0);
  const words = text
    .toLowerCase()
    .normalize('NFD')
    .replace(/[̀-ͯ]/g, '')
    .split(/[^a-z0-9]+/)
    .filter((w) => w.length > 2);
  for (const word of words) vector[hash(word)] += 1;
  const norm = Math.hypot(...vector) || 1;
  return vector.map((v) => v / norm);
}

/** `fail`: every call throws; `delayMs`: every call waits (to test timeouts). */
export function fakeEmbedder(model = 'fake-1', behaviour: { fail?: boolean; delayMs?: number } = {}): Embedder & { calls: number } {
  const embedder = {
    model,
    calls: 0,
    async embed(texts: string[], signal?: AbortSignal): Promise<number[][]> {
      embedder.calls++;
      if (behaviour.delayMs) await new Promise((r) => setTimeout(r, behaviour.delayMs));
      signal?.throwIfAborted();
      if (behaviour.fail) throw new Error('embeddings provider unavailable');
      return texts.map(embedText);
    },
  };
  return embedder;
}
