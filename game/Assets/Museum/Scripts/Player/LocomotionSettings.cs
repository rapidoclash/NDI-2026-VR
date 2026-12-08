using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Samples.StarterAssets;

namespace Museum.Player
{
    /// <summary>
    /// XR locomotion choice: teleport (default) or smooth movement with the thumbsticks, kept in
    /// <see cref="PlayerPrefs"/>. The menu button of the left controller switches it. Turning is
    /// always by 45° snaps (set on the rig).
    /// </summary>
    public class LocomotionSettings : MonoBehaviour
    {
        public const string SmoothKey = "museum.smoothLocomotion";

        /// <summary>The controllers of the rig, whose stick moves (smooth) or teleports.</summary>
        public ControllerInputActionManager[] Controllers;

        InputAction toggle;

        public static bool Smooth
        {
            get => PlayerPrefs.GetInt(SmoothKey, 0) == 1;
            set { PlayerPrefs.SetInt(SmoothKey, value ? 1 : 0); PlayerPrefs.Save(); }
        }

        void OnEnable()
        {
            toggle = new InputAction("ToggleSmooth", InputActionType.Button);
            toggle.AddBinding("<XRController>{LeftHand}/menu");
            toggle.AddBinding("<XRController>{LeftHand}/menuButton");
            toggle.performed += _ => { Smooth = !Smooth; Apply(); };
            toggle.Enable();
            Apply();
        }

        void OnDisable()
        {
            toggle?.Dispose();
            toggle = null;
        }

        public void Apply()
        {
            foreach (var c in Controllers)
            {
                c.smoothMotionEnabled = Smooth;
                c.smoothTurnEnabled = false;
            }
        }
    }
}
