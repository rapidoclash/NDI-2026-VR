using System.Collections.Generic;
using UnityEngine;

namespace Museum.Live
{
    /// <summary>
    /// Where the hall's visit code panel stands: a sign on a post at <see cref="Distance"/> from the start pose, at least
    /// <see cref="Clearance"/> from every point to avoid (exits, exhibits, the slot machine) and from the way to each of
    /// them from the start, with nothing between the start and the sign. Of the spots that fit, the one closest to where
    /// the player first looks wins, so the sign is seen on arrival.
    /// </summary>
    public static class PanelSpot
    {
        public const float EyeHeight = 1.5f, Distance = 2.5f, MinDistance = 2f, MaxDistance = 8f, Clearance = 1.2f;
        const int Steps = 24;   // every 15°

        /// <returns>The sign's pose (forward away from the start, so its text reads from the start), or null.</returns>
        public static Pose? Choose(Pose start, IList<Vector3> avoid)
        {
            var forward = Vector3.ProjectOnPlane(start.rotation * Vector3.forward, Vector3.up).normalized;
            var eye = start.position + Vector3.up * EyeHeight;
            // 0, +15, -15, +30, -30, ... : nearest to the first look first.
            for (var i = 0; i <= Steps / 2; i++)
            foreach (var sign in i == 0 || i == Steps / 2 ? new[] { 1 } : new[] { 1, -1 })
            {
                var dir = Quaternion.AngleAxis(sign * i * 360f / Steps, Vector3.up) * forward;
                var at = eye + dir * Distance;
                if (Physics.Raycast(eye, dir, Distance + 0.3f) || !Clear(start.position, at, avoid)) continue;
                return new Pose(at, Quaternion.LookRotation(dir, Vector3.up));
            }
            return null;
        }

        /// <summary>Far enough from each avoided point and from the way to it from <paramref name="from"/> (on the floor).</summary>
        static bool Clear(Vector3 from, Vector3 point, IList<Vector3> avoid)
        {
            var p = new Vector2(point.x, point.z);
            var s0 = new Vector2(from.x, from.z);
            foreach (var a in avoid)
            {
                var s1 = new Vector2(a.x, a.z);
                var way = s1 - s0;
                if (way.sqrMagnitude < 0.01f) continue;   // the start node itself
                var t = Mathf.Clamp01(Vector2.Dot(p - s0, way) / way.sqrMagnitude);
                if (Vector2.Distance(p, s0 + t * way) < Clearance) return false;
            }
            return true;
        }
    }
}
