// Boost tier: Kyutai STT and TTS served by moshi-server, msgpack messages over WebSocket.
// Protocol as recorded in docs/voice.md (to confirm by the spike on a rented GPU):
//   STT  /api/asr-streaming          → {type:"Audio", pcm:float[1920]} at 24 kHz
//                                    ← Ready, Word{text}, EndWord, Step{prs}; prs[2] = probability the turn ended
//   TTS  /api/tts_streaming?voice=…&format=PcmMessagePack
//                                    → {type:"Text", text}, then {type:"Eos"}
//                                    ← Audio{pcm:float[]} at 24 kHz, then the server closes
// Both take the API key in the `kyutai-api-key` header.

import { decode, encode } from '@msgpack/msgpack';
import WebSocket from 'ws';
import { float32ToPcm16, pcm16ToFloat32 } from './audio.ts';
import type { SpeechToText, SttEvent, TextToSpeech } from './engines.ts';
import { queue } from './queue.ts';

/** Samples per STT frame (80 ms at 24 kHz). */
export const KYUTAI_FRAME = 1920;
/** Index of the end-of-turn probability in Step.prs, and the probability above which the turn is over. */
export const END_OF_TURN_INDEX = 2;
export const END_OF_TURN_THRESHOLD = 0.6;
const DEFAULT_KEY = 'public_token';

type Message = { type?: string; text?: string; prs?: number[]; pcm?: number[] };

const wsBase = (url: string) => url.replace(/^http/, 'ws').replace(/\/+$/, '');

/** Decodes a message from moshi-server; null (logged) when it is not the msgpack expected (protocol unverified). */
function decodeMessage(data: unknown, engine: string): Message | null {
  try {
    const message = decode(data as Buffer);
    return message && typeof message === 'object' ? (message as Message) : null;
  } catch (error) {
    console.error(`kyutai ${engine}: unexpected message:`, (error as Error).message);
    return null;
  }
}

export function kyutaiStt(options: { url: string; apiKey?: string }): SpeechToText {
  return {
    streaming: true,
    open(signal) {
      const events = queue<SttEvent>();
      const socket = new WebSocket(`${wsBase(options.url)}/api/asr-streaming`, { headers: { 'kyutai-api-key': options.apiKey ?? DEFAULT_KEY } });
      const outbox: Uint8Array[] = [];
      let rest = new Float32Array(0);
      let words: string[] = [];
      let speaking = false;

      // Frames wait while connecting; once the socket is closing or closed, they are dropped.
      const send = (frame: Uint8Array) => {
        if (socket.readyState === WebSocket.OPEN) socket.send(frame);
        else if (socket.readyState === WebSocket.CONNECTING && outbox.length < 100) outbox.push(frame);
      };
      socket.on('open', () => outbox.splice(0).forEach((frame) => socket.send(frame)));
      socket.on('message', (data) => {
        const message = decodeMessage(data, 'stt');
        if (!message) return;
        if (message.type === 'Word' && message.text) {
          if (!speaking) events.push({ type: 'speech_start' });
          speaking = true;
          words.push(message.text);
          events.push({ type: 'partial', text: words.join(' ') });
        } else if (message.type === 'Step' && words.length > 0 && (message.prs?.[END_OF_TURN_INDEX] ?? 0) > END_OF_TURN_THRESHOLD) {
          events.push({ type: 'final', text: words.join(' ') });
          words = [];
          speaking = false;
        }
      });
      socket.on('error', (error) => {
        if (!signal.aborted) console.error('kyutai stt:', error.message);
      });
      socket.on('close', () => events.end());
      const close = () => {
        socket.close();
        events.end();
      };
      signal.addEventListener('abort', close, { once: true });

      return {
        push(pcm) {
          const samples = new Float32Array(rest.length + pcm.length);
          samples.set(rest);
          samples.set(pcm16ToFloat32(pcm), rest.length);
          let offset = 0;
          for (; offset + KYUTAI_FRAME <= samples.length; offset += KYUTAI_FRAME)
            send(encode({ type: 'Audio', pcm: Array.from(samples.subarray(offset, offset + KYUTAI_FRAME)) }));
          rest = samples.slice(offset);
        },
        end: () => undefined, // continuous: the stream ends with the session
        events: events.iterable,
        close,
      };
    },
  };
}

export function kyutaiTts(options: { url: string; voice: string; apiKey?: string }): TextToSpeech {
  return {
    async *speak(text, signal) {
      if (signal.aborted) return;
      const query = new URLSearchParams({ voice: options.voice, format: 'PcmMessagePack' });
      const socket = new WebSocket(`${wsBase(options.url)}/api/tts_streaming?${query}`, { headers: { 'kyutai-api-key': options.apiKey ?? DEFAULT_KEY } });
      const audio = queue<Int16Array>();
      socket.on('open', () => {
        socket.send(encode({ type: 'Text', text }));
        socket.send(encode({ type: 'Eos' }));
      });
      socket.on('message', (data) => {
        const message = decodeMessage(data, 'tts');
        if (message?.type === 'Audio' && message.pcm) audio.push(float32ToPcm16(message.pcm));
      });
      socket.on('error', (error) => {
        if (!signal.aborted) console.error('kyutai tts:', error.message);
        audio.end();
      });
      socket.on('close', () => audio.end());
      const stop = () => {
        socket.close();
        audio.end();
      };
      signal.addEventListener('abort', stop, { once: true });
      try {
        for await (const chunk of audio.iterable) {
          if (signal.aborted) return;
          yield chunk;
        }
      } finally {
        signal.removeEventListener('abort', stop);
        if (socket.readyState === WebSocket.OPEN || socket.readyState === WebSocket.CONNECTING) socket.close();
      }
    },
  };
}
