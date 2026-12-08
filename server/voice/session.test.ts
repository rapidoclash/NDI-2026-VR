// Voice session with fake engines and a scripted turn: push-to-talk, barge-in, speech queue, history.

import assert from 'node:assert/strict';
import { test } from 'vitest';
import { BusyVisits, type Emit, type HistoryMessage } from '../guide.ts';
import type { SpeechToText, SttEvent, TextToSpeech } from './engines.ts';
import { queue } from './queue.ts';
import { VoiceSession, type ServerMessage, type VoiceSessionDeps } from './session.ts';

function fakeStt(streaming: boolean) {
  let events = queue<SttEvent>();
  let final = '';
  const pushed: Int16Array[] = [];
  const stt: SpeechToText = {
    streaming,
    open() {
      events = queue<SttEvent>();
      return {
        push: (pcm) => void pushed.push(pcm),
        end: () => {
          if (final) events.push({ type: 'final', text: final });
          events.end();
        },
        events: events.iterable,
        close: () => events.end(),
      };
    },
  };
  return { stt, pushed, hear: (t: string) => (final = t), emit: (e: SttEvent) => events.push(e), end: () => events.end() };
}

function fakeTts(delayMs = 0) {
  const spoken: string[] = [];
  const tts: TextToSpeech = {
    async *speak(text, signal) {
      spoken.push(text);
      for (let i = 0; i < 3; i++) {
        if (delayMs) await new Promise((r) => setTimeout(r, delayMs));
        if (signal.aborted) return;
        yield new Int16Array(4);
      }
    },
  };
  return { tts, spoken };
}

type Turn = (history: HistoryMessage[], emit: Emit, signal: AbortSignal) => Promise<void>;

function session(tier: 'light' | 'boost', runTurn: Turn, ttsDelay = 0, extra: Partial<VoiceSessionDeps> = {}) {
  const stt = fakeStt(tier === 'boost');
  const tts = fakeTts(ttsDelay);
  const sent: (ServerMessage | Int16Array)[] = [];
  const histories: HistoryMessage[][] = [];
  const busy = new BusyVisits();
  const s = new VoiceSession(
    { tier, stt: stt.stt, tts: tts.tts, busy, visitCode: 'MUSE-TEST', runTurn: (h, e, sig) => (histories.push(structuredClone(h)), runTurn(h, e, sig)), ...extra },
    (m) => sent.push(m),
  );
  const messages = () => sent.filter((m): m is ServerMessage => !(m instanceof Int16Array));
  return { s, stt, tts, sent, messages, histories, busy };
}

/** Waits until `p()` is true; `p` is called once per try (it may have effects, like tryAcquire). */
async function until(p: () => boolean, what: string) {
  for (let i = 0; i < 400; i++) {
    if (p()) return;
    await new Promise((r) => setTimeout(r, 5));
  }
  assert.fail(`timed out: ${what}`);
}

test('ready message carries the tier and the 24 kHz rate', () => {
  const { messages } = session('light', async () => {});
  assert.deepEqual(messages()[0], { type: 'ready', tier: 'light', sampleRate: 24000 });
});

test('light: start/stop produce one turn, audio frames go out after the transcript', async () => {
  const x = session('light', async (_h, emit) => emit('text', { text: 'Te voilà dans la salle Énergie, au fond.' }));
  x.stt.hear('Emmène-moi en salle Énergie');
  x.s.onMessage({ type: 'start' });
  x.s.onAudio(new Int16Array(10));
  x.s.onMessage({ type: 'stop' });
  await until(() => x.messages().some((m) => m.type === 'done'), 'done');
  assert.equal(x.stt.pushed.length, 1);
  assert.deepEqual(x.tts.spoken, ['Te voilà dans la salle Énergie, au fond.']);
  const t = x.sent.findIndex((m) => !(m instanceof Int16Array) && m.type === 'transcript');
  const a = x.sent.findIndex((m) => m instanceof Int16Array);
  assert.ok(t >= 0 && a > t);
  assert.equal(x.sent.filter((m) => m instanceof Int16Array).length, 3);
  assert.ok(x.messages().some((m) => m.type === 'guide_text'));
});

test('light: audio outside start/stop is ignored', () => {
  const x = session('light', async () => {});
  x.s.onAudio(new Int16Array(10));
  assert.equal(x.stt.pushed.length, 0);
});

test('mute drops the audio', () => {
  const x = session('boost', async () => {});
  x.s.onMessage({ type: 'mute', muted: true });
  x.s.onAudio(new Int16Array(10));
  x.s.onMessage({ type: 'mute', muted: false });
  x.s.onAudio(new Int16Array(10));
  assert.equal(x.stt.pushed.length, 1);
});

test('thinking phrases are spoken before sentences still waiting', async () => {
  const x = session(
    'light',
    async (_h, emit) => {
      emit('text', { text: 'Première phrase assez longue pour partir. Deuxième phrase assez longue elle aussi. ' });
      emit('thinking', { phrase: 'Je vérifie !' });
      emit('text', { text: 'Fin.' });
    },
    20,
  );
  x.stt.hear('Question ?');
  x.s.onMessage({ type: 'start' });
  x.s.onMessage({ type: 'stop' });
  await until(() => x.messages().some((m) => m.type === 'done'), 'done');
  assert.deepEqual(x.tts.spoken, ['Première phrase assez longue pour partir.', 'Je vérifie !', 'Deuxième phrase assez longue elle aussi.', 'Fin.']);
});

test('boost: barge-in keeps the spoken part with « … » in the history, and the next turn sees it', async () => {
  let call = 0;
  const x = session(
    'boost',
    async (_h, emit, signal) => {
      call++;
      if (call === 1) {
        emit('text', { text: 'Voici une longue explication sur la fusion. Et elle continue encore longtemps. ' });
        await new Promise((_, reject) => signal.addEventListener('abort', () => reject(signal.reason), { once: true }));
      } else emit('text', { text: 'Bien sûr.' });
    },
    30,
  );
  x.stt.emit({ type: 'speech_start' });
  x.stt.emit({ type: 'final', text: 'Parle-moi de la fusion' });
  await until(() => x.tts.spoken.length >= 1 && x.sent.some((m) => m instanceof Int16Array), 'speaking');
  x.stt.emit({ type: 'speech_start' });
  await until(() => x.messages().some((m) => m.type === 'interrupted'), 'interrupted');
  const after = x.sent.length;
  await new Promise((r) => setTimeout(r, 100));
  assert.ok(!x.sent.slice(after).some((m) => m instanceof Int16Array), 'audio after barge-in');
  x.stt.emit({ type: 'final', text: 'Plus court' });
  await until(() => x.histories.length === 2, 'second turn');
  const second = x.histories[1]!;
  assert.deepEqual(second.at(-1), { role: 'user', content: 'Plus court' });
  const cut = second.at(-2)!;
  assert.equal(cut.role, 'assistant');
  assert.match(cut.content, /^Voici une longue explication sur la fusion\. …$/);
});

test('a failing turn sends a French error and releases the visit', async () => {
  const x = session('light', async () => {
    throw new Error('provider down');
  });
  x.stt.hear('Question ?');
  x.s.onMessage({ type: 'start' });
  x.s.onMessage({ type: 'stop' });
  await until(() => x.messages().some((m) => m.type === 'error'), 'error');
  assert.match((x.messages().find((m) => m.type === 'error') as { message: string }).message, /Oups/);
  await until(() => x.busy.tryAcquire('MUSE-TEST'), 'released');
});

test('the end of a normal answer is not an interruption (the client keeps playing its buffered audio)', async () => {
  const x = session('light', async (_h, emit) => emit('text', { text: 'Une réponse complète et tranquille.' }));
  x.stt.hear('Question ?');
  x.s.onMessage({ type: 'start' });
  x.s.onMessage({ type: 'stop' });
  await until(() => x.messages().some((m) => m.type === 'done'), 'done');
  assert.ok(!x.messages().some((m) => m.type === 'interrupted'));
});

test('a turn over its time limit is abandoned with the French error and frees the visit', async () => {
  const x = session(
    'light',
    (_h, _e, signal) => new Promise((_, reject) => signal.addEventListener('abort', () => reject(signal.reason), { once: true })),
    0,
    { turnTimeoutMs: 50 },
  );
  x.stt.hear('Question ?');
  x.s.onMessage({ type: 'start' });
  x.s.onMessage({ type: 'stop' });
  await until(() => x.messages().some((m) => m.type === 'error'), 'error');
  assert.match((x.messages().find((m) => m.type === 'error') as { message: string }).message, /Oups/);
  await until(() => x.busy.tryAcquire('MUSE-TEST'), 'released');
});

test('over the rate limit: no model call, a French message', async () => {
  let calls = 0;
  const x = session('light', async () => void calls++, 0, { allowTurn: () => false });
  x.stt.hear('Question ?');
  x.s.onMessage({ type: 'start' });
  x.s.onMessage({ type: 'stop' });
  await until(() => x.messages().some((m) => m.type === 'error'), 'error');
  assert.equal(calls, 0);
  assert.match((x.messages().find((m) => m.type === 'error') as { message: string }).message, /beaucoup de questions/);
});

test('boost: the speech-to-text stream dropping tells the visitor and hangs up', async () => {
  let hungUp = false;
  const x = session('boost', async () => {}, 0, { hangUp: () => (hungUp = true) });
  x.stt.emit({ type: 'speech_start' });
  // The engine connection drops: its event stream ends while the session is open.
  x.stt.end();
  await until(() => hungUp, 'hang up');
  assert.ok(x.messages().some((m) => m.type === 'error'));
});
