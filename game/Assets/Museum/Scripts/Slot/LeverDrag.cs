using UnityEngine;

namespace Museum.Slot
{
    /// <summary>
    /// Pure math for the lever: travel from hand position, play threshold, and pose from travel.
    /// </summary>
    public static class LeverDrag
    {
        /// <summary>Total angular travel of the lever from rest to fully down, in degrees.</summary>
        public const float TravelDegrees = 100f;

        /// <summary>Fraction of travel at which releasing the lever plays (0.6 = 60%).</summary>
        public const float PullThreshold = 0.6f;

        /// <summary>
        /// Computes the travel fraction [0, 1] from the hand position relative to the hinge.
        /// <paramref name="hinge"/>: world position of the lever hinge.
        /// <paramref name="axis"/>: world direction of the hinge axis (unit vector).
        /// <paramref name="restDirection"/>: world direction from hinge to the lever ball at rest (unit vector).
        /// <paramref name="hand"/>: world position of the hand (or ball attachment point).
        /// The angle is measured in the plane normal to <paramref name="axis"/>.
        /// Positive travel moves the ball down towards the room.
        /// </summary>
        public static float Travel(Vector3 hinge, Vector3 axis, Vector3 restDirection, Vector3 hand)
        {
            Vector3 toHand = hand - hinge;

            // Project both directions onto the plane normal to the hinge axis
            Vector3 restProj = Vector3.ProjectOnPlane(restDirection, axis).normalized;
            Vector3 handProj = Vector3.ProjectOnPlane(toHand, axis).normalized;

            // Signed angle from rest to hand, around the axis
            float angle = Vector3.SignedAngle(restProj, handProj, axis);

            // Travel fraction: angle / total travel, clamped to [0, 1]
            float travel = angle / TravelDegrees;
            return Mathf.Clamp01(travel);
        }

        /// <summary>Returns true if <paramref name="travel"/> is at or past the pull threshold.</summary>
        public static bool Plays(float travel) => travel >= PullThreshold;

        /// <summary>
        /// Returns the lever's local rotation for a given travel fraction.
        /// <paramref name="rest"/>: local rotation at rest.
        /// <paramref name="localAxis"/>: hinge axis in the lever's local space (unit vector).
        /// <paramref name="travel"/>: fraction [0, 1].
        /// <paramref name="sign"/>: +1 or -1, the direction that moves the ball down towards the room.
        /// </summary>
        public static Quaternion Pose(Quaternion rest, Vector3 localAxis, float travel, float sign)
        {
            float angle = travel * TravelDegrees * sign;
            return rest * Quaternion.AngleAxis(angle, localAxis);
        }
    }
}
