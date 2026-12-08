using System;
using System.Collections.Generic;
using Museum.Data;
using Museum.World;
using UnityEngine;

namespace Museum.Plan
{
    /// <summary>
    /// Unity floor (x, z) to plan coordinates: the similarity (uniform scale, rotation, translation,
    /// mirrored or not) that best maps the node anchors onto their <c>plan</c> points, by least squares.
    /// Nothing is assumed about how the Blender rooms relate to the plan: it is measured.
    /// </summary>
    public readonly struct PlanFit
    {
        /// <summary>Above this, in plan units, the rooms no longer follow the plan and the player's dot would lie.</summary>
        public const float MaxHealthyResidual = 5f;

        // plan = c * w + t, with w = x + i z (or its conjugate when mirrored), c and t complex.
        readonly Vector2 c, t;
        public bool Mirrored { get; }
        public float MaxResidual { get; }
        public float Scale => c.magnitude;

        PlanFit(Vector2 c, Vector2 t, bool mirrored, float maxResidual) =>
            (this.c, this.t, Mirrored, MaxResidual) = (c, t, mirrored, maxResidual);

        public Vector2 ToPlan(Vector3 world) => Mul(c, Floor(world, Mirrored)) + t;

        public Vector2 DirectionToPlan(Vector3 worldDirection)
        {
            var d = Mul(c, Floor(worldDirection, Mirrored));
            return d.sqrMagnitude < 1e-12f ? Vector2.zero : d.normalized;
        }

        /// <summary>The fit of the node anchors of a scene onto the plan points of their nodes.</summary>
        public static PlanFit FromAnchors(MuseumContent content, IEnumerable<NodeAnchor> anchors)
        {
            var pairs = new List<(Vector3, Vector2)>();
            foreach (var a in anchors)
            {
                var node = content.GetNode(a.NodeId);
                if (node != null) pairs.Add((a.transform.position, new Vector2(node.Plan.X, node.Plan.Y)));
            }
            return Solve(pairs);
        }

        public static PlanFit Solve(IReadOnlyList<(Vector3 world, Vector2 plan)> pairs)
        {
            if (pairs == null || pairs.Count < 2)
                throw new MuseumDataException("plan fit: needs at least two node anchors");
            var straight = Solve(pairs, false);
            var mirrored = Solve(pairs, true);
            return mirrored.MaxResidual < straight.MaxResidual ? mirrored : straight;
        }

        static PlanFit Solve(IReadOnlyList<(Vector3 world, Vector2 plan)> pairs, bool mirror)
        {
            Vector2 mw = Vector2.zero, mp = Vector2.zero;
            foreach (var (w, p) in pairs) { mw += Floor(w, mirror); mp += p; }
            mw /= pairs.Count;
            mp /= pairs.Count;

            Vector2 num = Vector2.zero;
            float den = 0;
            foreach (var (w, p) in pairs)
            {
                var u = Floor(w, mirror) - mw;
                num += Mul(p - mp, Conj(u));
                den += u.sqrMagnitude;
            }
            if (den < 1e-9f) throw new MuseumDataException("plan fit: node anchors all at the same place");
            var c = num / den;
            var t = mp - Mul(c, mw);
            var fit = new PlanFit(c, t, mirror, 0);
            float max = 0;
            foreach (var (w, p) in pairs) max = Math.Max(max, Vector2.Distance(fit.ToPlan(w), p));
            return new PlanFit(c, t, mirror, max);
        }

        static Vector2 Floor(Vector3 w, bool mirror) => new Vector2(mirror ? -w.x : w.x, w.z);
        static Vector2 Mul(Vector2 a, Vector2 b) => new Vector2(a.x * b.x - a.y * b.y, a.x * b.y + a.y * b.x);
        static Vector2 Conj(Vector2 a) => new Vector2(a.x, -a.y);
    }
}
