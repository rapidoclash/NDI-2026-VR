// One voice conversation between a headset (or the test page) and the guide, for one visit.
// Light tier: push-to-talk (start / stop around each utterance). Boost tier: continuous listening, and the visitor
// can cut the guide off (barge-in): the model, the expert and the voice stop at once.
// The conversation is kept in memory for the session only; nothing is written to disk.

import { GUIDE_LIMITS, trimHistory, type BusyVisits, type Emit, type HistoryMessage } from '../guide.ts';
import { SAMPLE_RATE } from './audio.ts';
import type { SpeechToText, SttStream, TextToSpeech } from './engines.ts';
import { SentenceSplitter } from './sentences.ts';

export type ClientMessage = { type: 'start' } | { type: 'stop' } | { type: 'mute'; muted: boolean };

export type ServerMessage =
  | { type: 'ready'; tier: 'light' | 'boost'; sampleRate: typeof SAMPLE_RATE }
  | { type: 'transcript'; final: boolean; text: string }
  | { type: 'guide_text'; text: string }
  | { type: 'action'; tool: string }
  | { type: 'thinking'; phrase: string }
  | { type: 'speaking'; speaking: boolean }
  /** The visitor cut the guide off: drop the audio already received and not played yet. */
  | { type: 'interrupted' }
  | { type: 'done' }
  | { type: 'error'; message: string };

export type VoiceSessionDeps = {
  tier: 'light' | 'boost';
  stt: SpeechToText;
  tts: TextToSpeech;
  /** One guide turn: answer() with the knowledge extras and the voice prompt. */
  runTurn(history: HistoryMessage[], emit: Emit, signal: AbortSignal): Promise<void>;
  busy: BusyVisits;
  visitCode: string;
  /** Counts one turn against the chat's rate limits (per IP and per visit); false when over them. */
  allowTurn?: () => boolean;
  /** Longest turn, speech included (default: the chat's 90 s). */
  turnTimeoutMs?: number;
  /** Closes the connection (the speech-to-text engine was lost). */
  hangUp?: () => void;
};

const BUSY_MESSAGE = 'Le guide est déjà en train de te répondre.';
const FAILURE_MESSAGE = "Oups, je n'arrive pas à répondre pour le moment. Réessaie dans un instant.";
const RATE_MESSAGE = 'Tu poses beaucoup de questions ! Attends une minute avant la suivante.';
const LOST_MESSAGE = "Oups, je ne t'entends plus. Reconnecte-toi pour reprendre la visite.";
const TURN_TIMEOUT_MS = 90_000;

type Turn = {
  controller: AbortController;
  /** Sentences waiting to be spoken. */
  queue: string[];
  /** Sentences whose speaking started, for the history after a barge-in. */
  spoken: string[];
  speaking: boolean;
  /** Resolves when the queue is empty and nothing is being spoken. */
  drained: Promise<void>;
  wake: () => void;
};

export class VoiceSession {
  private readonly deps: VoiceSessionDeps;
  private readonly out: (message: ServerMessage | Int16Array) => void;
  private readonly lifetime = new AbortController();
  private history: HistoryMessage[] = [];
  private stream: SttStream | null = null;
  private turn: Turn | null = null;
  private muted = false;
  private closed = false;

  constructor(deps: VoiceSessionDeps, send: (message: ServerMessage | Int16Array) => void) {
    this.deps = deps;
    this.out = send;
    this.send({ type: 'ready', tier: deps.tier, sampleRate: SAMPLE_RATE });
    if (deps.tier === 'boost') this.listen();
  }

  private send(message: ServerMessage | Int16Array): void {
    if (!this.closed) this.out(message);
  }

  onMessage(message: ClientMessage): void {
    if (this.closed) return;
    if (message.type === 'mute') this.muted = message.muted;
    else if (this.deps.tier === 'light') {
      if (message.type === 'start' && !this.stream) this.listen();
      else if (message.type === 'stop' && this.stream) {
        this.stream.end();
        this.stream = null;
      }
    }
  }

  onAudio(pcm: Int16Array): void {
    if (!this.closed && !this.muted) this.stream?.push(pcm);
  }

  close(): void {
    if (this.closed) return;
    this.closed = true;
    this.turn?.controller.abort(new Error('session closed'));
    this.stream?.close();
    this.lifetime.abort();
  }

  /** Opens an STT stream (one utterance in Light, the whole session in Boost) and handles its events. */
  private listen(): void {
    const stream = this.deps.stt.open(this.lifetime.signal);
    this.stream = stream;
    void (async () => {
      for await (const event of stream.events) {
        if (this.closed) return;
        if (event.type === 'speech_start') {
          if (this.deps.tier === 'boost') this.bargeIn();
        } else if (event.type === 'partial') this.send({ type: 'transcript', final: false, text: event.text });
        else {
          this.send({ type: 'transcript', final: true, text: event.text });
          void this.runTurn(event.text);
        }
      }
      // In Boost the stream lasts the whole session: if it ends, the engine is gone and the guide is deaf.
      if (this.deps.tier === 'boost' && !this.closed) this.lost();
    })().catch((error: unknown) => {
      if (this.closed) return;
      console.error('voice stt:', error);
      if (this.deps.tier === 'boost') this.lost();
    });
  }

  private lost(): void {
    this.send({ type: 'error', message: LOST_MESSAGE });
    this.close();
    this.deps.hangUp?.();
  }

  /** The visitor speaks while the guide is answering: stop everything, keep what was said. */
  private bargeIn(): void {
    const turn = this.turn;
    if (!turn) return;
    this.turn = null;
    turn.controller.abort(new Error('barge-in'));
    turn.queue.length = 0;
    this.send({ type: 'interrupted' });
    this.remember({ role: 'assistant', content: [...turn.spoken, '…'].join(' ') });
  }

  private remember(message: HistoryMessage): void {
    this.history = trimHistory([...this.history, message].slice(-GUIDE_LIMITS.history * 2));
  }

  private async runTurn(text: string): Promise<void> {
    const { busy, visitCode } = this.deps;
    if (this.deps.allowTurn && !this.deps.allowTurn()) {
      this.send({ type: 'error', message: RATE_MESSAGE });
      return;
    }
    if (!busy.tryAcquire(visitCode)) {
      this.send({ type: 'error', message: BUSY_MESSAGE });
      return;
    }
    this.remember({ role: 'user', content: text.slice(0, GUIDE_LIMITS.userChars) });
    const turn = this.newTurn();
    this.turn = turn;
    const { signal } = turn.controller;
    const splitter = new SentenceSplitter();
    let answer = '';
    let timedOut = false;
    const timer = setTimeout(() => {
      timedOut = true;
      turn.controller.abort(new Error('turn timeout'));
    }, this.deps.turnTimeoutMs ?? TURN_TIMEOUT_MS);

    const emit: Emit = (event, data) => {
      if (signal.aborted) return;
      const d = data as { text?: string; phrase?: string; tool?: string };
      if (event === 'text' && d.text) {
        answer += d.text;
        this.send({ type: 'guide_text', text: d.text });
        this.say(turn, splitter.push(d.text));
      } else if (event === 'thinking' && d.phrase) {
        this.send({ type: 'thinking', phrase: d.phrase });
        this.say(turn, [d.phrase], true);
      } else if (event === 'action' && d.tool) this.send({ type: 'action', tool: d.tool });
    };

    try {
      await this.deps.runTurn(this.history, emit, signal);
      this.say(turn, splitter.flush());
      await turn.drained;
      if (signal.aborted) {
        if (timedOut) this.send({ type: 'error', message: FAILURE_MESSAGE });
        return;
      }
      this.remember({ role: 'assistant', content: answer.slice(0, GUIDE_LIMITS.assistantChars) });
      this.send({ type: 'done' });
    } catch (error) {
      if (signal.aborted && !timedOut) return;
      console.error('voice turn:', timedOut ? 'over the time limit' : error);
      this.send({ type: 'error', message: FAILURE_MESSAGE });
    } finally {
      clearTimeout(timer);
      if (this.turn === turn) this.turn = null;
      busy.release(visitCode);
    }
  }

  private newTurn(): Turn {
    // Nothing to say yet: already drained. speak() replaces the promise while it has something to say.
    const turn: Turn = { controller: new AbortController(), queue: [], spoken: [], speaking: false, drained: Promise.resolve(), wake: () => {} };
    turn.controller.signal.addEventListener('abort', () => turn.wake(), { once: true });
    return turn;
  }

  /** Queues sentences (`first`: before the ones waiting) and starts speaking if idle. */
  private say(turn: Turn, sentences: string[], first = false): void {
    if (sentences.length === 0 || turn.controller.signal.aborted) return;
    if (first) turn.queue.unshift(...sentences);
    else turn.queue.push(...sentences);
    if (!turn.speaking) void this.speak(turn);
  }

  private async speak(turn: Turn): Promise<void> {
    const { signal } = turn.controller;
    turn.speaking = true;
    // A new "drained" promise while there is something to say.
    turn.drained = new Promise<void>((resolve) => (turn.wake = resolve));
    this.send({ type: 'speaking', speaking: true });
    try {
      while (turn.queue.length > 0 && !signal.aborted) {
        const sentence = turn.queue.shift()!;
        turn.spoken.push(sentence);
        for await (const chunk of this.deps.tts.speak(sentence, signal)) {
          if (signal.aborted) break;
          this.send(chunk);
        }
      }
    } catch (error) {
      if (!signal.aborted) console.error('voice tts:', error);
    } finally {
      turn.speaking = false;
      if (!signal.aborted) this.send({ type: 'speaking', speaking: false });
      turn.wake();
    }
  }
}
