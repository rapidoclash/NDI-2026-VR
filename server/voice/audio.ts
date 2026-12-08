// PCM helpers. On the wire of the voice channel, audio is 16-bit little-endian PCM, mono, 24 kHz, both ways.

export const SAMPLE_RATE = 24_000;

export function pcm16ToFloat32(pcm: Int16Array): Float32Array {
  const out = new Float32Array(pcm.length);
  for (let i = 0; i < pcm.length; i++) out[i] = pcm[i]! / 32768;
  return out;
}

export function float32ToPcm16(samples: Float32Array | number[]): Int16Array {
  const out = new Int16Array(samples.length);
  for (let i = 0; i < samples.length; i++) out[i] = Math.max(-32768, Math.min(32767, Math.round(samples[i]! * 32768)));
  return out;
}

/** Linear resampling, good enough for speech. Returns the input itself when the rates are equal. */
export function resampleLinear(pcm: Int16Array, from: number, to: number): Int16Array {
  if (from === to) return pcm;
  const length = Math.round((pcm.length * to) / from);
  const out = new Int16Array(length);
  const step = from / to;
  for (let i = 0; i < length; i++) {
    const position = i * step;
    const left = Math.floor(position);
    const right = Math.min(left + 1, pcm.length - 1);
    const t = position - left;
    out[i] = Math.round((pcm[left] ?? 0) * (1 - t) + (pcm[right] ?? 0) * t);
  }
  return out;
}

export function wavFromPcm16(pcm: Int16Array, rate: number): Uint8Array {
  const data = pcm.length * 2;
  const wav = new Uint8Array(44 + data);
  const view = new DataView(wav.buffer);
  const ascii = (offset: number, text: string) => [...text].forEach((c, i) => view.setUint8(offset + i, c.charCodeAt(0)));
  ascii(0, 'RIFF');
  view.setUint32(4, 36 + data, true);
  ascii(8, 'WAVE');
  ascii(12, 'fmt ');
  view.setUint32(16, 16, true);
  view.setUint16(20, 1, true); // PCM
  view.setUint16(22, 1, true); // mono
  view.setUint32(24, rate, true);
  view.setUint32(28, rate * 2, true);
  view.setUint16(32, 2, true);
  view.setUint16(34, 16, true);
  ascii(36, 'data');
  view.setUint32(40, data, true);
  for (let i = 0; i < pcm.length; i++) view.setInt16(44 + i * 2, pcm[i]!, true);
  return wav;
}

/** Little-endian bytes → samples. An odd trailing byte is kept in `carry` for the next chunk. */
export function pcmFromBytes(bytes: Uint8Array, carry: { rest: Uint8Array }): Int16Array {
  const all = new Uint8Array(carry.rest.length + bytes.length);
  all.set(carry.rest);
  all.set(bytes, carry.rest.length);
  const whole = all.length - (all.length % 2);
  carry.rest = all.slice(whole);
  const view = new DataView(all.buffer, 0, whole);
  const out = new Int16Array(whole / 2);
  for (let i = 0; i < out.length; i++) out[i] = view.getInt16(i * 2, true);
  return out;
}
