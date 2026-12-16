using System.Collections.Generic;
using Museum.Data;
using Museum.World;
using UnityEngine;

namespace Museum.Live
{
    /// <summary>
    /// The data's yaw frame at one node. The site measures yaws (markers, links, <c>lookAt</c>) on each node's panorama,
    /// whose 0 need not match the game's world: the offset is the circular mean, over the node's markers whose exhibit is
    /// in the scene, of (marker yaw − game yaw towards the exhibit). No such marker: offset 0.
    /// </summary>
    public class YawFrame
    {
        public float Offset { get; }

        public YawFrame() { }

        YawFrame(float offset) => Offset = offset;

        public static YawFrame For(Node node, Vector3 nodePosition, IReadOnlyDictionary<string, Vector3> exhibitPositions)
        {
            var sum = Vector2.zero;
            foreach (var m in node.Markers)
            {
                if (m.Item == null || !exhibitPositions.TryGetValue(m.Item, out var position)) continue;
                var delta = (m.Yaw - GameYaw(position - nodePosition)) * Mathf.Deg2Rad;
                sum += new Vector2(Mathf.Cos(delta), Mathf.Sin(delta));
            }
            return sum.sqrMagnitude < 1e-8f ? new YawFrame() : new YawFrame(Mathf.Atan2(sum.y, sum.x) * Mathf.Rad2Deg);
        }

        /// <summary>The data's yaw of a world direction, in (-180, 180].</summary>
        public float ToData(Vector3 worldDirection) => Wrap(GameYaw(worldDirection) + Offset);

        /// <summary>The horizontal world direction of a data yaw.</summary>
        public Vector3 ToWorld(float dataYaw) => Coordinates.YawDirection(dataYaw - Offset);

        /// <summary>Inverse of <see cref="Coordinates.YawDirection"/>, in degrees.</summary>
        static float GameYaw(Vector3 direction) => Mathf.Atan2(-direction.x, -direction.z) * Mathf.Rad2Deg;

        static float Wrap(float degrees)
        {
            var d = Mathf.Repeat(degrees + 180f, 360f) - 180f;
            return d <= -180f ? 180f : d;
        }
    }
}
