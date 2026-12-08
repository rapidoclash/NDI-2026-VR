using System.Collections.Generic;
using Museum.World;
using UnityEngine;

namespace Museum.Plan
{
    /// <summary>The position the player stands on: the nearest node anchor on the floor, if close enough.</summary>
    public static class NodeLocator
    {
        public const float Radius = 3f;

        /// <summary>Nearest anchor within <paramref name="radius"/> horizontally (height ignored), else null.</summary>
        public static string Current(Vector3 position, IEnumerable<NodeAnchor> anchors, float radius = Radius)
        {
            string best = null;
            var bestSq = radius * radius;
            foreach (var anchor in anchors)
            {
                var d = anchor.transform.position - position;
                var sq = d.x * d.x + d.z * d.z;
                if (sq <= bestSq) { bestSq = sq; best = anchor.NodeId; }
            }
            return best;
        }
    }
}
