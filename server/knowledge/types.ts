// Types of the knowledge base. The module knows nothing of the museum: tags are free key/value pairs.

export type Status = 'pending' | 'validated' | 'rejected';

/** Where an answer comes from: a web page, or a document indexed in the base. */
export type Source = { kind: 'url'; url: string } | { kind: 'document'; id: string };

/** An answer learned from an expert model, checked against its sources, then validated by a person. */
export type AnswerEntry = {
  kind: 'answer';
  id: string;
  /** General question, without any personal detail. */
  question: string;
  answer: string;
  sources: Source[];
  /** Sentence of a source that supports the answer. */
  quote: string;
  tags: Record<string, string>;
  /** `present`: true as of `asOf` on a subject that is still moving; reviewed again at `reviewAt`. */
  scope: 'general' | 'present';
  /** YYYY-MM-DD. */
  asOf: string;
  /** YYYY-MM-DD, set on validation for `present` answers. Not served after this date. */
  reviewAt: string | null;
  status: Status;
  models: { expert: string; verifier: string };
  createdAt: string;
  decidedAt: string | null;
  reviewer: string | null;
  rejectReason: string | null;
};

/** A reference text indexed from a data source (read only, re-indexed as a whole). */
export type DocumentEntry = { kind: 'document'; id: string; source: string; text: string; tags: Record<string, string> };

export type Entry = AnswerEntry | DocumentEntry;

export type Hit = { entry: Entry; score: number };

export type ProposeInput = Pick<AnswerEntry, 'question' | 'answer' | 'sources' | 'quote' | 'tags' | 'scope' | 'asOf' | 'models'>;

/** Reason to refuse an entry, or null to accept it. Lets the user of the module add its own rules. */
export type Guard = (input: ProposeInput) => string | null;

export class KnowledgeRefused extends Error {
  override name = 'KnowledgeRefused';
  readonly reason: string;
  constructor(reason: string) {
    super(`knowledge entry refused: ${reason}`);
    this.reason = reason;
  }
}
