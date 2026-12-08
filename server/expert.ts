// Expert flow of the guide (docs/voice.md): when neither the exhibit sheet nor the validated knowledge answers a
// factual question about a real subject, a bigger model answers with sources, a verifier checks that the sources
// support the answer, and the answer is stored as pending for a person to validate.
// What the museum imagines is never researched nor stored; the real, present-day side of its subject may be.

import { readFileSync } from 'node:fs';
import { z } from 'zod';
import type { Museum } from '../src/data/museum.ts';
import { KnowledgeRefused, type KnowledgeBase, type Source } from './knowledge/index.ts';
import { documentItem, sheetText } from './knowledge-museum.ts';
import { completeText, type ChatModel } from './llm.ts';

const EXPERT_PROMPT = readFileSync(new URL('./expert-prompt.txt', import.meta.url), 'utf8');
const VERIFIER_PROMPT = readFileSync(new URL('./verifier-prompt.txt', import.meta.url), 'utf8');
const EXPERT_MAX_TOKENS = 800;
const VERIFIER_MAX_TOKENS = 400;
/** Sources read per answer: each one is a fetch and up to 20k characters for the verifier. */
const MAX_SOURCES = 3;

export type ExpertDeps = {
  museum: Museum;
  kb: KnowledgeBase;
  expert: ChatModel;
  verifier: ChatModel;
  models: { expert: string; verifier: string };
  /** Text of a cited web page; throws when it cannot or must not be fetched (server/fetch-source.ts). */
  fetchSource: (url: string, signal?: AbortSignal) => Promise<string>;
  now?: () => Date;
};

export type ExpertOutcome =
  | { status: 'answered'; answer: string; scope: 'general' | 'present'; entryId: string }
  | { status: 'fiction_only' }
  | { status: 'unverified' };

const ExpertReply = z.object({
  answer: z.string(),
  generalQuestion: z.string().optional(),
  sources: z.array(z.union([z.object({ url: z.url({ protocol: /^https?$/ }) }), z.object({ exhibit: z.string() })])).default([]),
  fictionOnly: z.boolean().default(false),
});
const VerifierReply = z.object({ supported: z.boolean(), quote: z.string().default(''), presentsFictionAsReal: z.boolean().default(false) });

/** The JSON object in a model reply, possibly wrapped in a code fence or in text. */
function parseJson<T>(raw: string, schema: z.ZodType<T>): T | null {
  const start = raw.indexOf('{');
  const end = raw.lastIndexOf('}');
  if (start < 0 || end <= start) return null;
  try {
    const parsed = schema.safeParse(JSON.parse(raw.slice(start, end + 1)));
    return parsed.success ? parsed.data : null;
  } catch {
    return null;
  }
}

const today = (deps: ExpertDeps) => (deps.now?.() ?? new Date()).toISOString().slice(0, 10);

/** The sheet as given to a model: a fiction sheet is labelled as imagined. */
function sheetBlock(museum: Museum, exhibitId: string | null): string {
  const item = exhibitId ? museum.getItem(exhibitId) : undefined;
  if (!item) return '';
  return item.source === 'fiction'
    ? `Fiche imaginée par le musée (pas un fait réel) — « fiche imaginée » :\n${sheetText(museum, item)}\n\n`
    : `Fiche réelle du musée (identifiant ${item.id}) :\n${sheetText(museum, item)}\n\n`;
}

export async function checkWithExpert(deps: ExpertDeps, input: { question: string; exhibitId: string | null }, signal: AbortSignal): Promise<ExpertOutcome> {
  signal.throwIfAborted();
  const item = input.exhibitId ? deps.museum.getItem(input.exhibitId) : undefined;
  const fiction = item?.source === 'fiction';
  const date = today(deps);

  const raw = await completeText(
    deps.expert,
    [
      { role: 'system', content: EXPERT_PROMPT },
      { role: 'user', content: `Date du jour : ${date}\n\n${sheetBlock(deps.museum, item?.id ?? null)}Question du visiteur : ${input.question}` },
    ],
    EXPERT_MAX_TOKENS,
    signal,
  );
  const reply = parseJson(raw, ExpertReply);
  if (!reply) return { status: 'unverified' };
  if (reply.fictionOnly) return fiction ? { status: 'fiction_only' } : { status: 'unverified' };

  const answer = reply.answer.trim();
  const generalQuestion = reply.generalQuestion?.trim();
  if (!answer || !generalQuestion || reply.sources.length === 0) return { status: 'unverified' };
  const sources: Source[] = reply.sources.slice(0, MAX_SOURCES).map((s) => ('url' in s ? { kind: 'url', url: s.url } : { kind: 'document', id: `exhibit:${s.exhibit}` }));

  const check = await verifyAnswer(deps, { answer, sources, exhibitId: item?.id ?? null }, signal);
  if (!check.supported) return { status: 'unverified' };

  signal.throwIfAborted();
  const room = item ? deps.museum.locate(item.id)?.room.id : undefined;
  const scope = fiction ? 'present' : 'general';
  try {
    const entry = await deps.kb.propose({
      question: generalQuestion,
      answer,
      sources: check.sources, // only the ones actually read
      quote: check.quote,
      tags: item ? { exhibit: item.id, ...(room ? { room } : {}) } : {},
      scope,
      asOf: date,
      models: deps.models,
    }, signal);
    return { status: 'answered', answer, scope, entryId: entry.id };
  } catch (error) {
    if (error instanceof KnowledgeRefused) return { status: 'unverified' };
    throw error;
  }
}

/** Whether the sources support the answer, and nothing imagined by the museum is presented as real. */
export async function verifyAnswer(
  deps: ExpertDeps,
  input: { answer: string; sources: Source[]; exhibitId: string | null },
  signal: AbortSignal,
): Promise<{ supported: boolean; quote: string; sources: Source[] }> {
  const unsupported = { supported: false, quote: '', sources: [] };
  const texts: string[] = [];
  const read: Source[] = [];
  for (const source of input.sources) {
    if (source.kind === 'document') {
      const item = documentItem(deps.museum, source.id);
      if (!item || item.source !== 'reel') return unsupported; // a fiction sheet is never a source
      texts.push(`[fiche ${item.id}] ${sheetText(deps.museum, item)}`);
      read.push(source);
      continue;
    }
    try {
      texts.push(`[${source.url}] ${await deps.fetchSource(source.url, signal)}`);
      read.push(source);
    } catch (error) {
      if (signal.aborted) throw signal.reason;
      void error; // unreachable or refused source: it supports nothing
    }
  }
  if (texts.length === 0) return unsupported;

  const item = input.exhibitId ? deps.museum.getItem(input.exhibitId) : undefined;
  const fictionSheet = item?.source === 'fiction' ? `\n\nFiche imaginée par le musée (à ne jamais présenter comme réelle) :\n${sheetText(deps.museum, item)}` : '';
  const raw = await completeText(
    deps.verifier,
    [
      { role: 'system', content: VERIFIER_PROMPT },
      { role: 'user', content: `Réponse à vérifier :\n${input.answer}\n\nTexte des sources :\n${texts.join('\n\n')}${fictionSheet}` },
    ],
    VERIFIER_MAX_TOKENS,
    signal,
  );
  const verdict = parseJson(raw, VerifierReply);
  if (!verdict || !verdict.supported || verdict.presentsFictionAsReal) return unsupported;
  return { supported: true, quote: verdict.quote, sources: read };
}
