// Light tier: speech engines behind the OpenAI audio API (/v1/audio/transcriptions and /v1/audio/speech), as served
// by speaches (faster-whisper for STT, Piper for TTS) on a CPU. Push-to-talk: one request per utterance.

import { pcmFromBytes, resampleLinear, SAMPLE_RATE, wavFromPcm16 } from './audio.ts';
import type { SpeechToText, SttEvent, TextToSpeech } from './engines.ts';
import { queue } from './queue.ts';

const base = (url: string) => url.replace(/\/+$/, '');
/** Longest utterance kept (30 s, 1.44 MB): the rest of a held button is dropped. */
export const MAX_UTTERANCE_SAMPLES = 30 * SAMPLE_RATE;

export function openAiStt(options: { url: string; model: string; fetch?: typeof fetch }): SpeechToText {
  const fetchImpl = options.fetch ?? fetch;
  return {
    streaming: false,
    open(signal) {
      const events = queue<SttEvent>();
      const chunks: Int16Array[] = [];
      let kept = 0;
      const controller = new AbortController();
      const abort = AbortSignal.any([signal, controller.signal]);

      async function transcribe(): Promise<void> {
        const length = chunks.reduce((n, c) => n + c.length, 0);
        if (length === 0) return;
        const pcm = new Int16Array(length);
        let offset = 0;
        for (const c of chunks) pcm.set(c, (offset += c.length) - c.length);
        const form = new FormData();
        form.append('file', new Blob([wavFromPcm16(pcm, SAMPLE_RATE)], { type: 'audio/wav' }), 'speech.wav');
        form.append('model', options.model);
        form.append('language', 'fr');
        form.append('response_format', 'json');
        const response = await fetchImpl(`${base(options.url)}/v1/audio/transcriptions`, { method: 'POST', body: form, signal: abort });
        if (!response.ok) throw new Error(`speech-to-text answered ${response.status}`);
        const text = ((await response.json()) as { text?: string }).text?.trim();
        if (text) events.push({ type: 'final', text });
      }

      return {
        push: (pcm) => {
          const room = MAX_UTTERANCE_SAMPLES - kept;
          if (room <= 0) return;
          const part = pcm.length > room ? pcm.subarray(0, room) : pcm;
          chunks.push(part);
          kept += part.length;
        },
        end: () => {
          transcribe()
            .catch((error: unknown) => {
              if (!abort.aborted) console.error('speech-to-text:', error);
            })
            .finally(() => events.end());
        },
        events: events.iterable,
        close: () => {
          controller.abort();
          events.end();
        },
      };
    },
  };
}

export function openAiTts(options: { url: string; voice: string; model?: string; rate: number; fetch?: typeof fetch }): TextToSpeech {
  const fetchImpl = options.fetch ?? fetch;
  return {
    async *speak(text, signal) {
      const response = await fetchImpl(`${base(options.url)}/v1/audio/speech`, {
        method: 'POST',
        signal,
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ ...(options.model ? { model: options.model } : {}), voice: options.voice, input: text, response_format: 'pcm' }),
      });
      if (signal.aborted) return;
      if (!response.ok || !response.body) throw new Error(`text-to-speech answered ${response.status}`);
      const carry = { rest: new Uint8Array(0) };
      for await (const bytes of response.body) {
        if (signal.aborted) return;
        const pcm = pcmFromBytes(bytes, carry);
        if (pcm.length) yield resampleLinear(pcm, options.rate, SAMPLE_RATE);
      }
    },
  };
}
