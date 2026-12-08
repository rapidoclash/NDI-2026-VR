using System.Collections.Generic;
using Museum.World;
using UnityEngine;

namespace Museum.Plan
{
    /// <summary>Which way a player faces on arriving at a position: into the room, towards its exhibits.</summary>
    public static class ArrivalFacing
    {
        /// <summary>
        /// Horizontal direction from the node to the centroid of the room's exhibits; yaw 0 of the data
        /// (as at the start) when the room has none or they surround the node.
        /// </summary>
        public static Vector3 For(NodeAnchor node, IEnumerable<ExhibitAnchor> roomExhibits)
        {
            var sum = Vector3.zero;
            var count = 0;
            foreach (var e in roomExhibits) { sum += e.transform.position; count++; }
            if (count > 0)
            {
                var d = sum / count - node.transform.position;
                d.y = 0;
                if (d.sqrMagnitude > 0.01f) return d.normalized;
            }
            return Coordinates.YawDirection(0);
        }
    }
}
