using UnityEngine;

namespace Museum.Slot
{
    /// <summary>Where the player stands to play: in front of the machine, on the lever's side, clear of the stool.</summary>
    public static class SlotLayout
    {
        /// <summary>From the slot anchor (at the machine's front, on the floor): into the room, and towards the lever.</summary>
        public const float PlayForward = 0.35f, PlaySide = 0.55f;

        /// <summary>
        /// Floor pose facing the middle reel. <paramref name="facing"/> is the machine's facing (into the room),
        /// <paramref name="slot"/> the slot anchor, <paramref name="lever"/> the lever hinge.
        /// </summary>
        public static Pose PlaySpot(Vector3 slot, Vector3 facing, Vector3 lever, Vector3 middleReel)
        {
            facing.y = 0f;
            facing.Normalize();
            var right = Vector3.Cross(Vector3.up, facing);
            var side = Vector3.Dot(lever - slot, right) >= 0f ? right : -right;
            var position = slot + facing * PlayForward + side * PlaySide;
            var look = middleReel - position;
            look.y = 0f;
            return new Pose(position, Quaternion.LookRotation(look.normalized, Vector3.up));
        }
    }
}
