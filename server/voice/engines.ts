// Speech engines behind the voice guide. Light tier: speaches (faster-whisper + Piper, CPU), openai-audio.ts.
// Boost tier: Kyutai STT and TTS on a GPU, kyutai.ts. Audio in and out is PCM16 at 24 kHz (audio.ts).

export type SttEvent = { type: 'speech_start' } | { type: 'partial'; text: string } | { type: 'final'; text: string };

/** One utterance (Light) or the whole session (Boost). */
export type SttStream = {
  push(pcm: Int16Array): void;
  /** No more audio: Light transcribes what it got. */
  end(): void;
  events: AsyncIterable<SttEvent>;
  close(): void;
};

export type SpeechToText = {
  /** true: continuous, with voice activity (speech_start, partials). false: one final per utterance. */
  streaming: boolean;
  open(signal: AbortSignal): SttStream;
};

export type TextToSpeech = {
  /** Audio of `text` in 24 kHz chunks; stops when `signal` aborts. */
  speak(text: string, signal: AbortSignal): AsyncIterable<Int16Array>;
};
