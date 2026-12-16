using System.Collections.Generic;

namespace Museum.Guide
{
    /// <summary>The guide's voice waiting to be played: written by the socket, read by the audio thread.</summary>
    public class PcmQueue
    {
        readonly Queue<float> samples = new Queue<float>();

        public int Count
        {
            get { lock (samples) return samples.Count; }
        }

        public void Write(float[] s)
        {
            lock (samples)
                foreach (var v in s) samples.Enqueue(v);
        }

        /// <summary>Fills <paramref name="into"/>, with silence after the queued samples; returns how many were queued.</summary>
        public int Read(float[] into)
        {
            lock (samples)
            {
                var n = 0;
                for (; n < into.Length && samples.Count > 0; n++) into[n] = samples.Dequeue();
                for (var i = n; i < into.Length; i++) into[i] = 0f;
                return n;
            }
        }

        public void Clear()
        {
            lock (samples) samples.Clear();
        }
    }
}
