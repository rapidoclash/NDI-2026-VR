// Test cases of the fiction rule (spec: "Fiction exhibits: the real side only").
// Fixture (server/test-fixture.ts): `perovskite` (2009), `fusion` (2022) and `ingenuity` (2021) are real;
// `batterie` (2031, « Batterie de quartier au sodium ») is imagined by the museum.
//
// The rule: what the museum imagines is never researched nor stored. The real, present-day side of a fiction
// exhibit's subject is allowed (sodium-ion batteries exist today), with scope "present". A fiction sheet is never a
// source.

import type { ProposeInput } from '../knowledge/index.ts';

const MODELS = { expert: 'expert-model', verifier: 'verifier-model' };
const URL_SOURCE = { kind: 'url', url: 'https://public.test/source' } as const;

const entry = (over: Partial<ProposeInput>): ProposeInput => ({
  question: 'Question générale ?',
  answer: 'Réponse.',
  sources: [URL_SOURCE],
  quote: 'Citation.',
  tags: {},
  scope: 'general',
  asOf: '2026-12-07',
  models: MODELS,
  ...over,
});

/** museumGuard(museum)(input): null = accepted, otherwise refused (any reason text). */
export const GUARD_CASES: { name: string; input: ProposeInput; accepted: boolean }[] = [
  { name: 'real exhibit, general scope, url source', input: entry({ tags: { exhibit: 'perovskite', room: 'energie' } }), accepted: true },
  { name: 'no exhibit tag, url source', input: entry({}), accepted: true },
  { name: 'fiction exhibit, general scope', input: entry({ tags: { exhibit: 'batterie', room: 'energie' } }), accepted: false },
  {
    name: 'fiction exhibit, present scope, url source (real side of the subject)',
    input: entry({ tags: { exhibit: 'batterie', room: 'energie' }, scope: 'present' }),
    accepted: true,
  },
  {
    name: 'fiction exhibit, present scope, only source is the fiction sheet',
    input: entry({ tags: { exhibit: 'batterie', room: 'energie' }, scope: 'present', sources: [{ kind: 'document', id: 'exhibit:batterie' }] }),
    accepted: false,
  },
  {
    name: 'real exhibit citing a fiction sheet among its sources',
    input: entry({ tags: { exhibit: 'perovskite' }, sources: [URL_SOURCE, { kind: 'document', id: 'exhibit:batterie' }] }),
    accepted: false,
  },
  {
    name: 'only source is a real exhibit sheet',
    input: entry({ tags: { exhibit: 'ingenuity' }, sources: [{ kind: 'document', id: 'exhibit:fusion' }] }),
    accepted: true,
  },
  { name: 'source is an unknown document', input: entry({ sources: [{ kind: 'document', id: 'exhibit:inconnu' }] }), accepted: false },
  { name: 'no source at all', input: entry({ sources: [] }), accepted: false },
  { name: 'unknown exhibit tag', input: entry({ tags: { exhibit: 'inconnu' } }), accepted: false },
];

/** Replies of the scripted models in a case. `null`: the model must not be called. */
export type ExpertCase = {
  name: string;
  /** What the visitor asked (may contain personal details: they must never be stored). */
  question: string;
  exhibitId: string | null;
  expertReply: string;
  verifierReply: string | null;
  /** URL → page text; a URL not listed is refused (SourceRefused). */
  pages?: Record<string, string>;
  expect: {
    status: 'answered' | 'fiction_only' | 'unverified';
    scope?: 'general' | 'present';
    /** The stored entry's question (the expert's generalQuestion). Absent: nothing stored. */
    storedQuestion?: string;
    /** Text the expert's prompt must contain. */
    expertPromptIncludes?: string[];
    /** Text the expert's prompt must not contain. */
    expertPromptExcludes?: string[];
  };
};

const json = (value: unknown) => JSON.stringify(value);
const SUPPORTED = json({ supported: true, quote: 'Les batteries sodium-ion sont produites en série depuis 2023.', presentsFictionAsReal: false });
const PAGE = { 'https://public.test/sodium': 'Les batteries sodium-ion sont produites en série depuis 2023.' };

export const EXPERT_CASES: ExpertCase[] = [
  {
    name: 'real exhibit: answered, stored with the general question only',
    question: "Moi c'est Paul, j'habite à Lyon : qui a inventé la cellule pérovskite ?",
    exhibitId: 'perovskite',
    expertReply: json({
      answer: 'Tsutomu Miyasaka et son équipe, en 2009.',
      generalQuestion: 'Qui a inventé la cellule solaire pérovskite ?',
      sources: [{ url: 'https://public.test/perovskite' }],
      fictionOnly: false,
    }),
    verifierReply: json({ supported: true, quote: 'Miyasaka publie en 2009.', presentsFictionAsReal: false }),
    pages: { 'https://public.test/perovskite': 'Miyasaka publie en 2009 la première cellule pérovskite.' },
    expect: { status: 'answered', scope: 'general', storedQuestion: 'Qui a inventé la cellule solaire pérovskite ?' },
  },
  {
    name: 'fiction exhibit, real side today: answered with scope present, sheet labelled as imagined',
    question: "Où en sont les batteries au sodium aujourd'hui ?",
    exhibitId: 'batterie',
    expertReply: json({
      answer: "Aujourd'hui, les batteries sodium-ion sont produites en série, surtout pour le stockage et les petites voitures.",
      generalQuestion: "Où en sont les batteries sodium-ion aujourd'hui ?",
      sources: [{ url: 'https://public.test/sodium' }],
      fictionOnly: false,
    }),
    verifierReply: SUPPORTED,
    pages: PAGE,
    expect: {
      status: 'answered',
      scope: 'present',
      storedQuestion: "Où en sont les batteries sodium-ion aujourd'hui ?",
      expertPromptIncludes: ['imaginée par le musée', 'Batterie de quartier au sodium'],
    },
  },
  {
    name: 'fiction exhibit, question only about the imagined part: fiction_only, verifier not called',
    question: 'Qui a inauguré la batterie de quartier en 2031 ?',
    exhibitId: 'batterie',
    expertReply: json({ answer: '', generalQuestion: '', sources: [], fictionOnly: true }),
    verifierReply: null,
    expect: { status: 'fiction_only' },
  },
  {
    name: 'fictionOnly on a real exhibit is not trusted: unverified',
    question: 'Qui a inventé la pérovskite ?',
    exhibitId: 'perovskite',
    expertReply: json({ answer: '', generalQuestion: '', sources: [], fictionOnly: true }),
    verifierReply: null,
    expect: { status: 'unverified' },
  },
  {
    name: 'verifier finds the imagined part presented as real: unverified',
    question: "Où en sont les batteries au sodium aujourd'hui ?",
    exhibitId: 'batterie',
    expertReply: json({
      answer: 'Les batteries de quartier au sodium alimentent les villes depuis 2031.',
      generalQuestion: "Où en sont les batteries sodium-ion aujourd'hui ?",
      sources: [{ url: 'https://public.test/sodium' }],
      fictionOnly: false,
    }),
    verifierReply: json({ supported: true, quote: '…', presentsFictionAsReal: true }),
    pages: PAGE,
    expect: { status: 'unverified' },
  },
  {
    name: 'expert cites the fiction sheet as its source: unverified',
    question: "Où en sont les batteries au sodium aujourd'hui ?",
    exhibitId: 'batterie',
    expertReply: json({
      answer: 'Elles alimentent des quartiers entiers.',
      generalQuestion: "Où en sont les batteries sodium-ion aujourd'hui ?",
      sources: [{ exhibit: 'batterie' }],
      fictionOnly: false,
    }),
    verifierReply: null,
    expect: { status: 'unverified' },
  },
  {
    name: 'expert cites a real exhibit sheet: the sheet is the source text',
    question: 'Quand a eu lieu la première ignition de fusion ?',
    exhibitId: 'fusion',
    expertReply: json({
      answer: 'En 2022, au NIF aux États-Unis.',
      generalQuestion: 'Quand a eu lieu la première ignition de fusion ?',
      sources: [{ exhibit: 'fusion' }],
      fictionOnly: false,
    }),
    verifierReply: json({ supported: true, quote: 'Ignition de la fusion', presentsFictionAsReal: false }),
    expect: { status: 'answered', scope: 'general', storedQuestion: 'Quand a eu lieu la première ignition de fusion ?' },
  },
  {
    name: 'no source: unverified, verifier not called',
    question: 'Qui a inventé la pérovskite ?',
    exhibitId: 'perovskite',
    expertReply: json({ answer: 'Miyasaka.', generalQuestion: 'Qui a inventé la pérovskite ?', sources: [], fictionOnly: false }),
    verifierReply: null,
    expect: { status: 'unverified' },
  },
  {
    name: 'every source refused by the fetcher (internal address): unverified, verifier not called',
    question: 'Qui a inventé la pérovskite ?',
    exhibitId: 'perovskite',
    expertReply: json({
      answer: 'Miyasaka.',
      generalQuestion: 'Qui a inventé la pérovskite ?',
      sources: [{ url: 'http://169.254.169.254/latest/meta-data/' }],
      fictionOnly: false,
    }),
    verifierReply: null,
    expect: { status: 'unverified' },
  },
  {
    name: 'verifier says unsupported: unverified',
    question: 'Qui a inventé la pérovskite ?',
    exhibitId: 'perovskite',
    expertReply: json({
      answer: 'Albert Einstein.',
      generalQuestion: 'Qui a inventé la pérovskite ?',
      sources: [{ url: 'https://public.test/perovskite' }],
      fictionOnly: false,
    }),
    verifierReply: json({ supported: false, quote: '', presentsFictionAsReal: false }),
    pages: { 'https://public.test/perovskite': 'Miyasaka publie en 2009.' },
    expect: { status: 'unverified' },
  },
  {
    name: 'malformed expert JSON: unverified',
    question: 'Qui a inventé la pérovskite ?',
    exhibitId: 'perovskite',
    expertReply: 'Je pense que c’est Miyasaka.',
    verifierReply: null,
    expect: { status: 'unverified' },
  },
  {
    name: 'expert JSON inside a code fence is accepted',
    question: 'Qui a inventé la pérovskite ?',
    exhibitId: 'perovskite',
    expertReply:
      '```json\n' +
      json({ answer: 'Miyasaka, en 2009.', generalQuestion: 'Qui a inventé la pérovskite ?', sources: [{ url: 'https://public.test/perovskite' }], fictionOnly: false }) +
      '\n```',
    verifierReply: json({ supported: true, quote: 'Miyasaka publie en 2009.', presentsFictionAsReal: false }),
    pages: { 'https://public.test/perovskite': 'Miyasaka publie en 2009.' },
    expect: { status: 'answered', scope: 'general', storedQuestion: 'Qui a inventé la pérovskite ?' },
  },
  {
    name: 'empty answer: unverified',
    question: 'Qui a inventé la pérovskite ?',
    exhibitId: 'perovskite',
    expertReply: json({ answer: '  ', generalQuestion: 'Qui a inventé la pérovskite ?', sources: [{ url: 'https://public.test/p' }], fictionOnly: false }),
    verifierReply: null,
    expect: { status: 'unverified' },
  },
  {
    name: 'missing general question: unverified (the visitor wording is never stored instead)',
    question: "Moi c'est Paul : qui a inventé la pérovskite ?",
    exhibitId: 'perovskite',
    expertReply: json({ answer: 'Miyasaka.', sources: [{ url: 'https://public.test/perovskite' }], fictionOnly: false }),
    verifierReply: null,
    pages: { 'https://public.test/perovskite': 'Miyasaka publie en 2009.' },
    expect: { status: 'unverified' },
  },
  {
    name: 'malformed verifier JSON: unverified',
    question: 'Qui a inventé la pérovskite ?',
    exhibitId: 'perovskite',
    expertReply: json({ answer: 'Miyasaka.', generalQuestion: 'Qui a inventé la pérovskite ?', sources: [{ url: 'https://public.test/perovskite' }], fictionOnly: false }),
    verifierReply: 'oui',
    pages: { 'https://public.test/perovskite': 'Miyasaka publie en 2009.' },
    expect: { status: 'unverified' },
  },
  {
    name: 'no exhibit: general question about a real subject',
    question: 'Combien de satellites Starlink en orbite ?',
    exhibitId: null,
    expertReply: json({
      answer: 'Plusieurs milliers.',
      generalQuestion: 'Combien de satellites Starlink sont en orbite ?',
      sources: [{ url: 'https://public.test/starlink' }],
      fictionOnly: false,
    }),
    verifierReply: json({ supported: true, quote: 'plusieurs milliers', presentsFictionAsReal: false }),
    pages: { 'https://public.test/starlink': 'Il y a plusieurs milliers de satellites.' },
    expect: { status: 'answered', scope: 'general', storedQuestion: 'Combien de satellites Starlink sont en orbite ?', expertPromptExcludes: ['imaginée par le musée'] },
  },
];
