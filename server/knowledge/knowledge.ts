// Knowledge base: learned answers and reference documents, searched by meaning (embeddings, cosine similarity).
// Brute-force search over records held in memory: fine for a few thousand records. Hidden behind this class so that
// another store (Qdrant…) can replace it when the module is reused elsewhere.

import { randomUUID } from 'node:crypto';
import type { Embedder } from '../llm.ts';
import { cosine, loadStore, saveStore, type StoredRecord } from './store.ts';
import { KnowledgeRefused, type AnswerEntry, type Entry, type Guard, type Hit, type ProposeInput, type Status } from './types.ts';

export type KnowledgeOptions = {
  /** JSON file; in memory when undefined. */
  file?: string;
  embedder: Embedder;
  /** Validated `present` answers come back for review after this many months. */
  reviewMonths: number;
  /** Rejected answers are deleted this many months after their rejection. */
  rejectedTtlMonths: number;
  guard?: Guard;
  now?: () => Date;
};

export type SearchOptions = { tags?: Record<string, string>; limit?: number; minScore?: number; signal?: AbortSignal };

const day = (date: Date) => date.toISOString().slice(0, 10);

function addMonths(date: Date, months: number): Date {
  const result = new Date(date);
  result.setUTCMonth(result.getUTCMonth() + months);
  return result;
}

const textOf = (entry: Entry) => (entry.kind === 'answer' ? `${entry.question}\n${entry.answer}` : entry.text);

export class KnowledgeBase {
  private readonly options: KnowledgeOptions;
  private records: StoredRecord[];

  private constructor(options: KnowledgeOptions, records: StoredRecord[]) {
    this.options = options;
    this.records = records;
  }

  static async open(options: KnowledgeOptions): Promise<KnowledgeBase> {
    const stored = loadStore(options.file);
    const kb = new KnowledgeBase(options, stored?.records ?? []);
    if (stored && stored.embeddingModel !== options.embedder.model && kb.records.length > 0) {
      const vectors = await options.embedder.embed(kb.records.map((r) => textOf(r.entry)));
      kb.records = kb.records.map((r, i) => ({ entry: r.entry, vector: vectors[i]! }));
      kb.save();
    }
    return kb;
  }

  private now(): Date {
    return this.options.now?.() ?? new Date();
  }

  private save(): void {
    saveStore(this.options.file, { embeddingModel: this.options.embedder.model, records: this.records });
  }

  private servable(entry: Entry, today: string): boolean {
    if (entry.kind === 'document') return true;
    return entry.status === 'validated' && (entry.reviewAt === null || today <= entry.reviewAt);
  }

  async search(text: string, options: SearchOptions = {}): Promise<Hit[]> {
    const { tags = {}, limit = 5, minScore = 0, signal } = options;
    const [query] = await this.options.embedder.embed([text], signal);
    const today = day(this.now());
    return this.records
      .filter((r) => this.servable(r.entry, today))
      .filter((r) => Object.entries(tags).every(([key, value]) => r.entry.tags[key] === value))
      .map((r) => ({ entry: r.entry, score: cosine(query!, r.vector) }))
      .filter((h) => h.score > 0 && h.score >= minScore)
      .sort((a, b) => b.score - a.score)
      .slice(0, limit);
  }

  /** `signal`: the visitor left or cut the guide off; nothing is stored once it is aborted. */
  async propose(input: ProposeInput, signal?: AbortSignal): Promise<AnswerEntry> {
    const reason = this.options.guard?.(input);
    if (reason) throw new KnowledgeRefused(reason);
    const entry: AnswerEntry = {
      kind: 'answer',
      id: randomUUID(),
      ...structuredClone(input),
      reviewAt: null,
      status: 'pending',
      createdAt: this.now().toISOString(),
      decidedAt: null,
      reviewer: null,
      rejectReason: null,
    };
    const [vector] = await this.options.embedder.embed([textOf(entry)], signal);
    signal?.throwIfAborted();
    this.records.push({ entry, vector: vector! });
    this.save();
    return entry;
  }

  private record(id: string): StoredRecord & { entry: AnswerEntry } {
    const record = this.records.find((r) => r.entry.id === id && r.entry.kind === 'answer');
    if (!record) throw new Error(`unknown knowledge entry: ${id}`);
    return record as StoredRecord & { entry: AnswerEntry };
  }

  async validate(id: string, reviewer: string, edits: { question?: string; answer?: string } = {}): Promise<AnswerEntry> {
    const record = this.record(id);
    const now = this.now();
    const entry: AnswerEntry = {
      ...record.entry,
      ...(edits.question !== undefined ? { question: edits.question } : {}),
      ...(edits.answer !== undefined ? { answer: edits.answer } : {}),
      status: 'validated',
      reviewer,
      decidedAt: now.toISOString(),
      rejectReason: null,
      reviewAt: record.entry.scope === 'present' ? day(addMonths(now, this.options.reviewMonths)) : null,
    };
    record.entry = entry;
    if (edits.question !== undefined || edits.answer !== undefined) {
      const [vector] = await this.options.embedder.embed([textOf(entry)]);
      record.vector = vector!;
    }
    this.save();
    return entry;
  }

  async reject(id: string, reviewer: string, reason: string): Promise<AnswerEntry> {
    const record = this.record(id);
    record.entry = { ...record.entry, status: 'rejected', reviewer, rejectReason: reason, decidedAt: this.now().toISOString() };
    this.save();
    return record.entry;
  }

  list(status: Status): AnswerEntry[] {
    return this.records.map((r) => r.entry).filter((e): e is AnswerEntry => e.kind === 'answer' && e.status === status);
  }

  get(id: string): AnswerEntry | undefined {
    const entry = this.records.find((r) => r.entry.id === id)?.entry;
    return entry?.kind === 'answer' ? entry : undefined;
  }

  async indexDocuments(source: string, docs: { id: string; text: string; tags: Record<string, string> }[]): Promise<void> {
    const vectors = docs.length ? await this.options.embedder.embed(docs.map((d) => d.text)) : [];
    this.records = [
      ...this.records.filter((r) => !(r.entry.kind === 'document' && r.entry.source === source)),
      ...docs.map((d, i) => ({ entry: { kind: 'document' as const, source, ...d }, vector: vectors[i]! })),
    ];
    this.save();
  }

  /** Sends answers past their review date back to pending, deletes old rejected answers. */
  async sweep(): Promise<void> {
    const now = this.now();
    const today = day(now);
    const cutoff = addMonths(now, -this.options.rejectedTtlMonths).toISOString();
    this.records = this.records.filter((r) => !(r.entry.kind === 'answer' && r.entry.status === 'rejected' && (r.entry.decidedAt ?? '') < cutoff));
    for (const r of this.records) {
      if (r.entry.kind === 'answer' && r.entry.status === 'validated' && r.entry.reviewAt !== null && today > r.entry.reviewAt)
        r.entry = { ...r.entry, status: 'pending' };
    }
    this.save();
  }
}
