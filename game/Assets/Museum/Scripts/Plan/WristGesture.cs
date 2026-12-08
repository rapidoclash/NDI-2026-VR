using UnityEngine;

namespace Museum.Plan
{
    /// <summary>
    /// "Looking at the watch": shown once the panel faces the head (normal within <see cref="ShowAngle"/>
    /// of the direction to it) for <see cref="HoldSeconds"/>; hidden as soon as it turns past
    /// <see cref="HideAngle"/>. The gap between the two angles keeps it from flickering.
    /// </summary>
    public class WristGesture
    {
        public const float ShowAngle = 40f, HideAngle = 55f, HoldSeconds = 0.2f;

        float held;
        public bool Shown { get; private set; }

        public bool Update(Vector3 panelNormal, Vector3 panelPosition, Vector3 head, float deltaTime)
        {
            var angle = Vector3.Angle(panelNormal, head - panelPosition);
            if (Shown)
            {
                if (angle > HideAngle) { Shown = false; held = 0; }
            }
            else if (angle < ShowAngle)
            {
                held += deltaTime;
                if (held >= HoldSeconds - 1e-4f) Shown = true;
            }
            else held = 0;
            return Shown;
        }
    }
}
