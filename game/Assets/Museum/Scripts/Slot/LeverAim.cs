using UnityEngine;

namespace Museum.Slot
{
    /// <summary>PC: whether the view aims at the lever, with a tolerance cone so the thin rod is easy to target.</summary>
    public static class LeverAim
    {
        /// <summary>Half-angle of the aiming cone, in degrees.</summary>
        public const float MaxAngle = 10f;
        const int Samples = 8;

        /// <returns>True if a point of the rod from <paramref name="hinge"/> to <paramref name="ball"/> lies within
        /// <paramref name="maxDistance"/> of <paramref name="eye"/> and <paramref name="maxAngle"/> of <paramref name="forward"/>.</returns>
        public static bool Aims(Vector3 eye, Vector3 forward, Vector3 hinge, Vector3 ball,
                                float maxDistance, float maxAngle = MaxAngle)
        {
            for (var i = 0; i <= Samples; i++)
            {
                var to = Vector3.Lerp(hinge, ball, i / (float)Samples) - eye;
                if (to.magnitude <= maxDistance && Vector3.Angle(forward, to) <= maxAngle) return true;
            }
            return false;
        }
    }
}
