// PCM helpers of the voice channel (24 kHz, 16-bit, mono on the wire).

import assert from 'node:assert/strict';
import { test } from 'vitest';
import { float32ToPcm16, pcm16ToFloat32, pcmFromBytes, resampleLinear, SAMPLE_RATE, wavFromPcm16 } from './audio.ts';

test('the wire rate is 24 kHz', () => assert.equal(SAMPLE_RATE, 24_000));

test('pcm16 → float32 → pcm16 round-trips', () => {
  const pcm = Int16Array.from([-32768, -1, 0, 1, 12345, 32767]);
  const float = pcm16ToFloat32(pcm);
  assert.ok(float.every((v) => v >= -1 && v <= 1));
  assert.deepEqual([...float32ToPcm16(float)], [...pcm]);
});

test('float32ToPcm16 clamps out-of-range samples', () => {
  assert.deepEqual([...float32ToPcm16(Float32Array.from([-2, 2]))], [-32768, 32767]);
});

test('resampleLinear 16k→24k gives 1.5× the samples, same rate is unchanged', () => {
  const pcm = new Int16Array(1600).map((_, i) => i);
  assert.equal(resampleLinear(pcm, 16_000, 24_000).length, 2400);
  assert.equal(resampleLinear(pcm, 24_000, 24_000), pcm);
  assert.equal(resampleLinear(pcm, 48_000, 24_000).length, 800);
});

test('wavFromPcm16 writes a 44-byte RIFF header with the given rate', () => {
  const wav = wavFromPcm16(new Int16Array(10), 24_000);
  const view = new DataView(wav.buffer, wav.byteOffset, wav.byteLength);
  assert.equal(wav.length, 44 + 20);
  assert.equal(new TextDecoder().decode(wav.subarray(0, 4)), 'RIFF');
  assert.equal(new TextDecoder().decode(wav.subarray(8, 12)), 'WAVE');
  assert.equal(view.getUint16(22, true), 1); // mono
  assert.equal(view.getUint32(24, true), 24_000);
  assert.equal(view.getUint16(34, true), 16);
  assert.equal(view.getUint32(40, true), 20);
});

test('pcmFromBytes keeps an odd trailing byte for the next chunk', () => {
  const carry = { rest: new Uint8Array(0) };
  const a = pcmFromBytes(Uint8Array.from([1, 0, 2]), carry);
  assert.deepEqual([...a], [1]);
  const b = pcmFromBytes(Uint8Array.from([0]), carry);
  assert.deepEqual([...b], [2]);
});
