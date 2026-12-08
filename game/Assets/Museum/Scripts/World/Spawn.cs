using UnityEngine;

namespace Museum.World
{
    /// <summary>Where a player starts: on a node, facing the top of the plan (yaw 0 of the data).</summary>
    public static class Spawn
    {
        public static Pose At(NodeAnchor node) =>
            new Pose(node.transform.position, Quaternion.LookRotation(Coordinates.YawDirection(0), Vector3.up));
    }
}
