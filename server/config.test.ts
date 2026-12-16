import assert from 'node:assert/strict';
import { test } from 'vitest';
import { loadConfig } from './config.ts';

test('defaults apply when no variable is set', () => {
  const config = loadConfig({});
  assert.equal(config.port, 3000);
  assert.equal(config.publicUrl, undefined);
  assert.equal(config.trustProxy, 0);
});

test('an empty variable counts as not set', () => {
  const config = loadConfig({ PUBLIC_URL: '', PORT: '', TRUST_PROXY: '1' });
  assert.equal(config.publicUrl, undefined);
  assert.equal(config.port, 3000);
  assert.equal(config.trustProxy, 1);
});

test('an invalid variable is rejected', () => {
  assert.throws(() => loadConfig({ PUBLIC_URL: 'not a url' }), /PUBLIC_URL/);
});

test('the guide is disabled without an OpenRouter key', () => {
  assert.equal(loadConfig({}).guide.apiKey, undefined);
  assert.equal(loadConfig({ OPENROUTER_API_KEY: '' }).guide.apiKey, undefined);
  const config = loadConfig({ OPENROUTER_API_KEY: 'test-key', OPENROUTER_MODEL: 'some/model' });
  assert.deepEqual(config.guide, { apiKey: 'test-key', model: 'some/model', maxTokens: 1000 });
});

test('voice and knowledge are off by default; the guide endpoint comes from OPENROUTER_*', () => {
  const config = loadConfig({ OPENROUTER_API_KEY: 'k', OPENROUTER_MODEL: 'some/model' });
  assert.equal(config.knowledge.enabled, false);
  assert.equal(config.voice.enabled, false);
  assert.equal(config.adminToken, undefined);
  assert.equal(config.models.guide?.baseUrl, 'https://openrouter.ai/api/v1');
  assert.equal(config.models.guide?.apiKey, 'k');
  assert.equal(config.models.guide?.model, 'some/model');
  assert.deepEqual(config.models.guide?.extraBody, { provider: { data_collection: 'deny' } });
  assert.equal(loadConfig({}).models.guide, undefined);
});

test('GUIDE_* take precedence over OPENROUTER_*', () => {
  const config = loadConfig({ OPENROUTER_API_KEY: 'k', GUIDE_BASE_URL: 'http://localhost:11434/v1', GUIDE_MODEL: 'qwen3' });
  assert.equal(config.models.guide?.baseUrl, 'http://localhost:11434/v1');
  assert.equal(config.models.guide?.model, 'qwen3');
  assert.equal(config.models.guide?.apiKey, undefined);
  assert.equal(config.models.guide?.extraBody, undefined);
});

const KNOWLEDGE = {
  KNOWLEDGE_ENABLED: 'true',
  OPENROUTER_API_KEY: 'k',
  EXPERT_BASE_URL: 'https://integrate.api.nvidia.com/v1',
  EXPERT_API_KEY: 'e',
  EXPERT_MODEL: 'big',
  VERIFIER_BASE_URL: 'https://v.test/v1',
  VERIFIER_MODEL: 'small',
  EMBEDDINGS_BASE_URL: 'https://emb.test/v1',
  EMBEDDINGS_MODEL: 'emb',
};

test('KNOWLEDGE_ENABLED needs the expert, verifier and embeddings endpoints', () => {
  assert.throws(() => loadConfig({ KNOWLEDGE_ENABLED: 'true', OPENROUTER_API_KEY: 'k' }), /EXPERT_MODEL[\s\S]*VERIFIER_MODEL[\s\S]*EMBEDDINGS_MODEL/);
  const config = loadConfig(KNOWLEDGE);
  assert.equal(config.knowledge.enabled, true);
  assert.deepEqual(config.models.expert, { baseUrl: 'https://integrate.api.nvidia.com/v1', apiKey: 'e', model: 'big' });
  assert.equal(config.models.embeddings?.model, 'emb');
  assert.equal(config.knowledge.reviewMonths, 6);
  assert.equal(config.knowledge.rejectedTtlMonths, 3);
});

test('KNOWLEDGE_ENABLED needs a guide model', () => {
  const { OPENROUTER_API_KEY: _k, ...rest } = KNOWLEDGE;
  assert.throws(() => loadConfig(rest), /GUIDE_MODEL/);
});

test('VOICE_ENABLED needs the STT and TTS URLs; tier is light or boost', () => {
  assert.throws(() => loadConfig({ VOICE_ENABLED: 'true', OPENROUTER_API_KEY: 'k' }), /VOICE_STT_URL[\s\S]*VOICE_TTS_URL/);
  assert.throws(() => loadConfig({ VOICE_TIER: 'turbo' }), /VOICE_TIER/);
  assert.throws(
    () => loadConfig({ VOICE_ENABLED: 'true', OPENROUTER_API_KEY: 'k', VOICE_STT_URL: 'ws://gpu:8080', VOICE_TTS_URL: 'ws://gpu:8080' }),
    /VOICE_TTS_VOICE/,
  );
  const config = loadConfig({
    VOICE_ENABLED: 'true',
    OPENROUTER_API_KEY: 'k',
    VOICE_TIER: 'boost',
    VOICE_STT_URL: 'ws://gpu:8080',
    VOICE_TTS_URL: 'ws://gpu:8080',
    VOICE_TTS_VOICE: 'fr-voice',
    VOICE_TTS_MODEL: 'piper',
  });
  assert.equal(config.voice.ttsVoice, 'fr-voice');
  assert.equal(config.voice.ttsModel, 'piper');
  assert.equal(config.voice.enabled, true);
  assert.equal(config.voice.tier, 'boost');
  assert.equal(config.voice.maxSessionMs, 15 * 60_000);
  assert.equal(config.voice.idleMs, 120_000);
  assert.equal(loadConfig({}).voice.tier, 'light');
});
