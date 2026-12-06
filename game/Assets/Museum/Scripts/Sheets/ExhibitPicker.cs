using System.Collections.Generic;
using UnityEngine;

namespace Museum.Sheets
{
    /// <summary>Which exhibit the player is looking at.</summary>
    public static class ExhibitPicker
    {
        /// <returns>The exhibit within <paramref name="maxDistance"/> with the smallest angle to
        /// <paramref name="forward"/> under <paramref name="maxAngle"/>, the nearer on a tie; null if none.</returns>
        public static string Pick(Vector3 eye, Vector3 forward, IEnumerable<(string id, Vector3 position)> exhibits,
                                  float maxDistance = 2.5f, float maxAngle = 25f)
        {
            string best = null;
            float bestAngle = float.MaxValue, bestDistance = float.MaxValue;
            foreach (var (id, position) in exhibits)
            {
                var to = position - eye;
                var distance = to.magnitude;
                if (distance > maxDistance || distance < 1e-4f) continue;
                var angle = Vector3.Angle(forward, to);
                if (angle > maxAngle) continue;
                var better = angle < bestAngle - 0.01f ||
                             (Mathf.Abs(angle - bestAngle) <= 0.01f && distance < bestDistance);
                if (!better) continue;
                best = id;
                bestAngle = angle;
                bestDistance = distance;
            }
            return best;
        }
    }
}
