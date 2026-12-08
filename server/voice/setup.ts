// Builds the voice guide from the configuration: engines by tier, and the extras of its guide turns.

import { readFileSync } from 'node:fs';
import type { Config } from '../config.ts';
import type { GuideExtras } from '../guide.ts';
import { SAMPLE_RATE } from './audio.ts';
import type { SpeechToText, TextToSpeech } from './engines.ts';
import { kyutaiStt, kyutaiTts } from './kyutai.ts';
import { openAiStt, openAiTts } from './openai-audio.ts';

const VOICE_PROMPT = readFileSync(new URL('./voice-prompt.txt', import.meta.url), 'utf8').trim();
const DEFAULT_STT_MODEL = 'Systran/faster-whisper-small';

type VoiceSettings = Pick<Config['voice'], 'tier' | 'sttUrl' | 'ttsUrl' | 'sttModel' | 'ttsVoice' | 'ttsModel' | 'kyutaiApiKey'>;

export function voiceEngines(voice: VoiceSettings): { stt: SpeechToText; tts: TextToSpeech } {
  const { sttUrl = '', ttsUrl = '', ttsVoice = '' } = voice;
  if (voice.tier === 'boost')
    return { stt: kyutaiStt({ url: sttUrl, apiKey: voice.kyutaiApiKey }), tts: kyutaiTts({ url: ttsUrl, voice: ttsVoice, apiKey: voice.kyutaiApiKey }) };
  return {
    stt: openAiStt({ url: sttUrl, model: voice.sttModel ?? DEFAULT_STT_MODEL }),
    // speaches answers `pcm` at 24 kHz like the OpenAI API (to confirm by the spike).
    tts: openAiTts({ url: ttsUrl, voice: ttsVoice, model: voice.ttsModel, rate: SAMPLE_RATE }),
  };
}

/** The guide's extras for a spoken answer: the knowledge extras (if any) plus the voice prompt. */
export function voiceExtras(knowledge: GuideExtras | undefined): GuideExtras {
  return { ...knowledge, prompt: [knowledge?.prompt?.trim(), VOICE_PROMPT].filter(Boolean).join('\n\n') };
}
