using System.Collections.Generic;
using Museum.Data;
using UnityEngine;

namespace Museum.Slot
{
    /// <summary>
    /// Describes one drum's spin: start angle, end angle, duration, and easing (back.out(0.8)).
    /// Angles in degrees, growing as the drum turns forward (top towards the back).
    /// </summary>
    public readonly struct ReelSpin
    {
        /// <summary>Start angle in degrees.</summary>
        public readonly float Start;

        /// <summary>End angle in degrees (smallest angle ≥ Start + 720 that matches the target face).</summary>
        public readonly float End;

        /// <summary>Spin duration in seconds.</summary>
        public readonly float Duration;

        ReelSpin(float start, float end, float duration)
        {
            Start = start;
            End = end;
            Duration = duration;
        }

        /// <summary>
        /// Plans a spin from <paramref name="startAngle"/> that stops on a face of <paramref name="roomId"/>.
        /// The end angle is the smallest angle ≥ startAngle + 720 that equals (mod 360) the face angle
        /// of any face showing <paramref name="roomId"/>.
        /// </summary>
        /// <exception cref="System.ArgumentException">Thrown when <paramref name="roomId"/> is not in <paramref name="faces"/>.</exception>
        public static ReelSpin Plan(float startAngle, IReadOnlyList<Room> faces, string roomId, float duration)
        {
            var faceCount = faces.Count;
            var targetFaceIndices = new List<int>();
            for (int i = 0; i < faceCount; i++)
            {
                if (faces[i].Id == roomId)
                    targetFaceIndices.Add(i);
            }
            if (targetFaceIndices.Count == 0)
                throw new System.ArgumentException($"Room \"{roomId}\" not found on reel faces");

            float minEnd = float.MaxValue;
            foreach (var idx in targetFaceIndices)
            {
                float faceAngle = FaceAngle(idx, faceCount);
                // Find smallest end >= startAngle + 720 with end ≡ faceAngle (mod 360)
                float baseEnd = startAngle + 720f;
                float end = baseEnd + Mathf.Repeat(faceAngle - baseEnd, 360f);
                if (end < minEnd) minEnd = end;
            }

            return new ReelSpin(startAngle, minEnd, duration);
        }

        /// <summary>Angle at time <paramref name="t"/> (seconds) using back.out(0.8) easing.</summary>
        public float AngleAt(float t)
        {
            if (t >= Duration) return End;
            float u = Mathf.Clamp01(t / Duration);
            // back.out(0.8): 1 + 1.8 * (u - 1)^3 + 0.8 * (u - 1)^2
            float v = u - 1f;
            float eased = 1f + 1.8f * v * v * v + 0.8f * v * v;
            return Start + (End - Start) * eased;
        }

        /// <summary>True when the spin is done (t >= Duration).</summary>
        public bool Done(float t) => t >= Duration;

        /// <summary>Angle of face <paramref name="face"/> (0-based) on a drum with <paramref name="faceCount"/> faces.</summary>
        public static float FaceAngle(int face, int faceCount)
        {
            return face * 360f / faceCount;
        }

        /// <summary>Index of the face nearest to <paramref name="angle"/> on a drum with <paramref name="faceCount"/> faces.</summary>
        public static int FaceAt(float angle, int faceCount)
        {
            float a = Mathf.Repeat(angle, 360f);
            int idx = Mathf.RoundToInt(a * faceCount / 360f) % faceCount;
            if (idx < 0) idx += faceCount;
            return idx;
        }
    }
}
