// Starts the learning knowledge base without holding up the server: the museum is indexed in the background, and a
// provider that is down only means fewer knowledge hits (logged), never a server that does not start.

import type { Config } from './config.ts';
import type { ExpertDeps } from './expert.ts';
import { fetchSourceText } from './fetch-source.ts';
import type { GuideExtras } from './guide.ts';
import { knowledgeExtras } from './guide-knowledge.ts';
import { KnowledgeBase } from './knowledge/index.ts';
import { indexMuseum, museumGuard } from './knowledge-museum.ts';
import type { ChatModel, Embedder } from './llm.ts';
import type { Context } from './tour.ts';

const DAY_MS = 24 * 3_600_000;

export type Knowledge = { kb: KnowledgeBase; extras: GuideExtras; expert: ExpertDeps; indexed: Promise<void> };

export async function startKnowledge(options: {
  ctx: Context;
  embedder: Embedder;
  expert: ChatModel;
  verifier: ChatModel;
  models: ExpertDeps['models'];
  knowledge: Pick<Config['knowledge'], 'file' | 'reviewMonths' | 'rejectedTtlMonths'>;
}): Promise<Knowledge | undefined> {
  const { ctx, knowledge } = options;
  let kb: KnowledgeBase;
  try {
    kb = await KnowledgeBase.open({
      file: knowledge.file,
      embedder: options.embedder,
      reviewMonths: knowledge.reviewMonths,
      rejectedTtlMonths: knowledge.rejectedTtlMonths,
      guard: museumGuard(ctx.museum),
    });
  } catch (error) {
    console.error('Knowledge base disabled, it could not be opened:', error);
    return undefined;
  }
  const indexed = indexMuseum(kb, ctx.museum)
    .then(() => kb.sweep())
    .catch((error: unknown) => console.error('knowledge indexing (retried at the next start):', error));
  setInterval(() => void kb.sweep().catch((e: unknown) => console.error('knowledge sweep:', e)), DAY_MS).unref();
  const expert: ExpertDeps = {
    museum: ctx.museum,
    kb,
    expert: options.expert,
    verifier: options.verifier,
    models: options.models,
    fetchSource: (url, signal) => fetchSourceText(url, { signal }),
  };
  return { kb, expert, indexed, extras: knowledgeExtras({ ctx, kb, expert }) };
}
