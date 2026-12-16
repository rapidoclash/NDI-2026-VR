using System;

namespace Museum.Guide
{
    /// <summary>The voice protocol's audio: PCM, 16-bit little-endian, mono, <see cref="Rate"/> Hz.</summary>
    public static class Pcm
    {
        public const int Rate = 24000;

        /// <summary>The first <paramref name="count"/> samples at <paramref name="fromRate"/>, linearly resampled to <see cref="Rate"/>, clamped to [-1, 1].</summary>
        public static byte[] Encode(float[] samples, int count, int fromRate)
        {
            var outCount = (int)((long)count * Rate / fromRate);
            var bytes = new byte[outCount * 2];
            for (var i = 0; i < outCount; i++)
            {
                var pos = (double)i * fromRate / Rate;
                var i0 = (int)pos;
                var a = samples[i0];
                var b = i0 + 1 < count ? samples[i0 + 1] : a;
                var s = Math.Max(-1f, Math.Min(1f, a + (b - a) * (float)(pos - i0)));
                var v = (short)Math.Round(s * 32767f);
                bytes[2 * i] = (byte)v;
                bytes[2 * i + 1] = (byte)(v >> 8);
            }
            return bytes;
        }

        /// <summary>Samples of the first <paramref name="count"/> bytes (an odd last byte is ignored).</summary>
        public static float[] Decode(byte[] data, int count)
        {
            var samples = new float[count / 2];
            for (var i = 0; i < samples.Length; i++)
                samples[i] = (short)(data[2 * i] | (data[2 * i + 1] << 8)) / 32768f;
            return samples;
        }
    }
}
