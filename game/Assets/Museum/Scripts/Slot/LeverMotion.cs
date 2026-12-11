using UnityEngine;

namespace Museum.Slot
{
    /// <summary>
    /// Pure math for the lever animation: ease-in down, elastic out back.
    /// </summary>
    public static class LeverMotion
    {
        /// <summary>Time for the lever to go down, in seconds.</summary>
        public const float DownSeconds = 0.22f;

        /// <summary>Time for the lever to spring back, in seconds.</summary>
        public const float BackSeconds = 0.6f;

        /// <summary>
        /// Normalized progress [0, 1] of the down animation at time <paramref name="t"/>.
        /// Uses ease-in (t^2).
        /// </summary>
        public static float Down(float t)
        {
            float u = Mathf.Clamp01(t / DownSeconds);
            return u * u;
        }

        /// <summary>
        /// Normalized progress [1, 0] of the back animation at time <paramref name="t"/>.
        /// Uses elastic.out(1, 0.45): 2^(-10u) * sin((u - p/4) * 2π / p) + 1, p = 0.45.
        /// Returns 0 for t >= BackSeconds.
        /// </summary>
        public static float Back(float t)
        {
            if (t >= BackSeconds) return 0f;
            float u = t / BackSeconds;
            const float p = 0.45f;
            // elastic.out: 2^(-10u) * sin((u - p/4) * 2π / p) + 1
            float elastic = Mathf.Pow(2f, -10f * u) * Mathf.Sin((u - p / 4f) * 2f * Mathf.PI / p) + 1f;
            return 1f - elastic;
        }
    }
}
