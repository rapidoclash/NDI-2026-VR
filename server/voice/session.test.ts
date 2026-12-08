// Voice session with fake engines and a scripted turn: push-to-talk, barge-in, speech queue, history.

import assert from 'node:assert/strict';
import { test } from 'vitest';
import { BusyVisits, type Emit, type HistoryMessage } from '../guide.ts';
import type { SpeechToText, SttEvent, TextToSpeech } from './engines.ts';
import { queue } from './queue.ts';
import { VoiceSession, type ServerMessage } from './session.ts';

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
  return { stt, pushed, hear: (t: string) => (final = t), emit: (e: SttEvent) => events.push(e) };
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

function session(tier: 'light' | 'boost', runTurn: Turn, ttsDelay = 0) {
  const stt = fakeStt(tier === 'boost');
  const tts = fakeTts(ttsDelay);
  const sent: (ServerMessage | Int16Array)[] = [];
  const histories: HistoryMessage[][] = [];
  const busy = new BusyVisits();
  const s = new VoiceSession(
    { tier, stt: stt.stt, tts: tts.tts, busy, visitCode: 'MUSE-TEST', runTurn: (h, e, sig) => (histories.push(structuredClone(h)), runTurn(h, e, sig)) },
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
  await until(() => x.messages().some((m) => m.type === 'speaking' && !m.speaking), 'speaking false');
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
