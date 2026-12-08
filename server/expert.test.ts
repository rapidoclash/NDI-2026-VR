// Expert flow: expert call, source check, storage as pending (cases in test-cases/fiction.ts).

import assert from 'node:assert/strict';
import { describe, test } from 'vitest';
import { checkWithExpert, verifyAnswer, type ExpertDeps } from './expert.ts';
import { SourceRefused } from './fetch-source.ts';
import { KnowledgeBase } from './knowledge/index.ts';
import { museumGuard } from './knowledge-museum.ts';
import type { ChatModel, ChatRequest } from './openrouter.ts';
import { fakeEmbedder } from './test-cases/fake-embedder.ts';
import { EXPERT_CASES, type ExpertCase } from './test-cases/fiction.ts';
import { testMuseum } from './test-fixture.ts';

const museum = testMuseum();
const NOW = new Date('2026-12-07T10:00:00Z');

/** A model answering with fixed replies, recording what it was asked. `null` reply: must not be called. */
function scripted(replies: (string | null)[]) {
  const requests: ChatRequest[] = [];
  const model: ChatModel = async function* (request) {
    requests.push(structuredClone(request));
    const reply = replies.shift();
    if (reply === null || reply === undefined) throw new Error('model called when it should not be');
    yield { type: 'text', text: reply };
  };
  return { model, requests };
}

async function setup(c: Pick<ExpertCase, 'expertReply' | 'verifierReply' | 'pages'>) {
  const kb = await KnowledgeBase.open({ embedder: fakeEmbedder(), reviewMonths: 6, rejectedTtlMonths: 3, guard: museumGuard(museum), now: () => NOW });
  const expert = scripted([c.expertReply]);
  const verifier = scripted(c.verifierReply === null ? [] : [c.verifierReply]);
  const fetched: string[] = [];
  const deps: ExpertDeps = {
    museum,
    kb,
    expert: expert.model,
    verifier: verifier.model,
    models: { expert: 'expert-model', verifier: 'verifier-model' },
    fetchSource: async (url) => {
      fetched.push(url);
      const page = c.pages?.[url];
      if (page === undefined) throw new SourceRefused('not reachable in this test');
      return page;
    },
    now: () => NOW,
  };
  return { deps, kb, expert, verifier, fetched };
}

const promptText = (request: ChatRequest) => request.messages.map((m) => ('content' in m && m.content) || '').join('\n');

describe('expert cases', () => {
  for (const c of EXPERT_CASES) {
    test(c.name, async () => {
      const { deps, kb, expert, verifier } = await setup(c);
      const outcome = await checkWithExpert(deps, { question: c.question, exhibitId: c.exhibitId }, AbortSignal.timeout(5_000));

      assert.equal(outcome.status, c.expect.status);
      if (c.verifierReply === null) assert.equal(verifier.requests.length, 0, 'the verifier was called');

      const stored = kb.list('pending');
      if (c.expect.storedQuestion === undefined) {
        assert.equal(stored.length, 0, 'an entry was stored');
      } else {
        assert.equal(stored.length, 1);
        const entry = stored[0]!;
        assert.equal(outcome.status === 'answered' && outcome.entryId, entry.id);
        assert.equal(entry.question, c.expect.storedQuestion);
        assert.equal(entry.scope, c.expect.scope);
        assert.equal(entry.asOf, '2026-12-07');
        assert.deepEqual(entry.models, { expert: 'expert-model', verifier: 'verifier-model' });
        if (c.exhibitId) {
          assert.equal(entry.tags.exhibit, c.exhibitId);
          assert.equal(entry.tags.room, museum.locate(c.exhibitId)!.room.id);
        }
        // The visitor's own wording is never stored.
        const all = JSON.stringify(entry);
        if (c.question !== c.expect.storedQuestion) assert.ok(!all.includes(c.question), 'visitor wording stored');
        assert.ok(!/Paul|Lyon/.test(all), 'personal details stored');
      }
      if (outcome.status === 'answered') assert.equal(outcome.scope, c.expect.scope);

      const prompt = promptText(expert.requests[0]!);
      for (const text of c.expect.expertPromptIncludes ?? []) assert.ok(prompt.includes(text), `expert prompt lacks "${text}"`);
      for (const text of c.expect.expertPromptExcludes ?? []) assert.ok(!prompt.includes(text), `expert prompt has "${text}"`);
      assert.ok(prompt.includes('2026-12-07'), "the expert is not given today's date");
    });
  }
});

describe('checkWithExpert', () => {
  test('an aborted signal rejects and stores nothing', async () => {
    const c = EXPERT_CASES[0]!;
    const { deps, kb } = await setup(c);
    const controller = new AbortController();
    controller.abort();
    await assert.rejects(checkWithExpert(deps, { question: c.question, exhibitId: c.exhibitId }, controller.signal));
    assert.equal(kb.list('pending').length, 0);
  });

  test('aborting during the source fetch stores nothing', async () => {
    const c = EXPERT_CASES[0]!;
    const { deps, kb } = await setup(c);
    const controller = new AbortController();
    deps.fetchSource = async () => {
      controller.abort();
      throw new DOMException('aborted', 'AbortError');
    };
    await assert.rejects(checkWithExpert(deps, { question: c.question, exhibitId: c.exhibitId }, controller.signal));
    assert.equal(kb.list('pending').length, 0);
  });
});

describe('verifyAnswer', () => {
  test('a fiction sheet as source is never supported, without calling the verifier', async () => {
    const { deps, verifier } = await setup({ expertReply: '', verifierReply: null });
    const result = await verifyAnswer(deps, { answer: 'x', sources: [{ kind: 'document', id: 'exhibit:batterie' }], exhibitId: 'batterie' }, AbortSignal.timeout(5_000));
    assert.equal(result.supported, false);
    assert.equal(verifier.requests.length, 0);
  });

  test('the verifier sees the fiction sheet to detect it being presented as real', async () => {
    const reply = JSON.stringify({ supported: true, quote: 'q', presentsFictionAsReal: false });
    const { deps, verifier } = await setup({ expertReply: '', verifierReply: reply, pages: { 'https://public.test/s': 'texte' } });
    await verifyAnswer(deps, { answer: 'x', sources: [{ kind: 'url', url: 'https://public.test/s' }], exhibitId: 'batterie' }, AbortSignal.timeout(5_000));
    assert.ok(promptText(verifier.requests[0]!).includes('Batterie de quartier au sodium'));
  });
});

describe('sources', () => {
  const reply = (sources: unknown[]) =>
    JSON.stringify({ answer: 'Miyasaka, en 2009.', generalQuestion: 'Qui a inventé la pérovskite ?', sources, fictionOnly: false });
  const verdict = JSON.stringify({ supported: true, quote: 'Miyasaka publie en 2009.', presentsFictionAsReal: false });

  test('only the sources actually read are stored with the answer', async () => {
    const { deps, kb } = await setup({
      expertReply: reply([{ url: 'https://ok.test/a' }, { url: 'https://dead.test/b' }]),
      verifierReply: verdict,
      pages: { 'https://ok.test/a': 'Miyasaka publie en 2009.' },
    });
    const outcome = await checkWithExpert(deps, { question: 'Qui ?', exhibitId: 'perovskite' }, AbortSignal.timeout(5_000));
    assert.equal(outcome.status, 'answered');
    assert.deepEqual(kb.list('pending')[0]!.sources, [{ kind: 'url', url: 'https://ok.test/a' }]);
  });

  test('a non-http source is refused', async () => {
    const { deps, kb, fetched } = await setup({ expertReply: reply([{ url: 'javascript:alert(1)' }]), verifierReply: null, pages: {} });
    const outcome = await checkWithExpert(deps, { question: 'Qui ?', exhibitId: 'perovskite' }, AbortSignal.timeout(5_000));
    assert.equal(outcome.status, 'unverified');
    assert.equal(fetched.length, 0);
    assert.equal(kb.list('pending').length, 0);
  });

  test('at most 3 sources are fetched', async () => {
    const urls = [1, 2, 3, 4, 5, 6].map((i) => ({ url: `https://s${i}.test/` }));
    const { deps, fetched } = await setup({ expertReply: reply(urls), verifierReply: verdict, pages: { 'https://s1.test/': 'Miyasaka publie en 2009.' } });
    await checkWithExpert(deps, { question: 'Qui ?', exhibitId: 'perovskite' }, AbortSignal.timeout(5_000));
    assert.equal(fetched.length, 3);
  });

  test('aborted while the answer is being embedded → nothing stored', async () => {
    const { deps, kb } = await setup({ expertReply: reply([{ url: 'https://ok.test/a' }]), verifierReply: verdict, pages: { 'https://ok.test/a': 'Miyasaka publie en 2009.' } });
    const controller = new AbortController();
    (kb as unknown as { options: { embedder: unknown } }).options.embedder = {
      model: 'fake-1',
      embed: async (texts: string[]) => {
        controller.abort(new Error('barge-in'));
        return texts.map(() => new Array(64).fill(0.1));
      },
    };
    await checkWithExpert(deps, { question: 'Qui ?', exhibitId: 'perovskite' }, controller.signal).catch(() => undefined);
    assert.equal(kb.list('pending').length, 0);
  });
});
