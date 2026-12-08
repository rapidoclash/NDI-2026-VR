// Engines chosen by the tier, and the turn of the voice guide (guide prompt + knowledge + voice prompt).

import assert from 'node:assert/strict';
import { test } from 'vitest';
import { voiceEngines, voiceExtras } from './setup.ts';

const base = { enabled: true, sttUrl: 'http://stt.test', ttsUrl: 'http://tts.test', ttsVoice: 'fr', maxSessionMs: 1, idleMs: 1 };

test('light uses the push-to-talk engines, boost the streaming ones', () => {
  assert.equal(voiceEngines({ ...base, tier: 'light' }).stt.streaming, false);
  assert.equal(voiceEngines({ ...base, tier: 'boost' }).stt.streaming, true);
});

test('the voice prompt is appended after the knowledge prompt, and the knowledge tools are kept', () => {
  const tool = { spec: { type: 'function' as const, function: { name: 't', description: '', parameters: {} } }, run: async () => ({ text: '', isError: false }) };
  const extras = voiceExtras({ prompt: 'CONNAISSANCES', tools: [tool] });
  assert.match(extras.prompt!, /^CONNAISSANCES\n\n# Tu parles à voix haute/);
  assert.deepEqual(extras.tools, [tool]);
  assert.match(voiceExtras(undefined).prompt!, /^# Tu parles à voix haute/);
});
