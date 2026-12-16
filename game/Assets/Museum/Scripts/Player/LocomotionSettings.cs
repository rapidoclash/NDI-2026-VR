using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Samples.StarterAssets;

namespace Museum.Player
{
    /// <summary>
    /// XR locomotion choice: teleport (default) or smooth movement with the thumbsticks, kept in
    /// <see cref="PlayerPrefs"/>. The menu button of the left controller switches it. Turning is
    /// always by 45° snaps (set on the rig). A label above the left controller tells the current
    /// mode and the button, for a few seconds at start and after each switch.
    /// </summary>
    public class LocomotionSettings : MonoBehaviour
    {
        public const string SmoothKey = "museum.smoothLocomotion";
        /// <summary>How long the hint stays at start, and after a switch.</summary>
        public const float StartHintSeconds = 8f, SwitchHintSeconds = 4f;

        /// <summary>The controllers of the rig, whose stick moves (smooth) or teleports.</summary>
        public ControllerInputActionManager[] Controllers;
        /// <summary>The label above the left controller (saved inactive), turned towards <see cref="Head"/>.</summary>
        public TextMeshPro Hint;
        public Transform Head;

        InputAction toggle;
        float hideAt;

        public static bool Smooth
        {
            get => PlayerPrefs.GetInt(SmoothKey, 0) == 1;
            set { PlayerPrefs.SetInt(SmoothKey, value ? 1 : 0); PlayerPrefs.Save(); }
        }

        /// <summary>The hint for a mode: what it is, and what the menu button switches to.</summary>
        public static string HintText(bool smooth) => smooth
            ? "Déplacement continu (joystick gauche)\nBouton menu : passer à la téléportation"
            : "Déplacement par téléportation\nBouton menu : passer au déplacement continu";

        void OnEnable()
        {
            toggle = new InputAction("ToggleSmooth", InputActionType.Button);
            toggle.AddBinding("<XRController>{LeftHand}/menu");
            toggle.AddBinding("<XRController>{LeftHand}/menuButton");
            toggle.performed += _ => { Smooth = !Smooth; Apply(); ShowHint(SwitchHintSeconds); };
            toggle.Enable();
            Apply();
            ShowHint(StartHintSeconds);
        }

        void OnDisable()
        {
            toggle?.Dispose();
            toggle = null;
            if (Hint != null) Hint.gameObject.SetActive(false);
        }

        public void Apply()
        {
            foreach (var c in Controllers)
            {
                c.smoothMotionEnabled = Smooth;
                c.smoothTurnEnabled = false;
            }
        }

        void ShowHint(float seconds)
        {
            if (Hint == null) return;
            Hint.text = HintText(Smooth);
            Hint.gameObject.SetActive(true);
            hideAt = Time.time + seconds;
        }

        void LateUpdate()
        {
            if (Hint == null || !Hint.gameObject.activeSelf) return;
            if (Time.time >= hideAt)
            {
                Hint.gameObject.SetActive(false);
                return;
            }
            if (Head != null)
                Hint.transform.rotation = Quaternion.LookRotation(Hint.transform.position - Head.position, Vector3.up);
        }

        /// <summary>Above the controller, a little towards the player.</summary>
        public static readonly Vector3 HintOffset = new Vector3(0f, 0.09f, -0.02f);

        /// <summary>The hint label, child of <paramref name="hand"/> at <see cref="HintOffset"/> (inactive).</summary>
        public static TextMeshPro CreateHint(TMP_FontAsset font, Transform hand)
        {
            var label = new GameObject("LocomotionHint", typeof(RectTransform)).AddComponent<TextMeshPro>();
            label.transform.SetParent(hand, false);
            label.transform.localPosition = HintOffset;
            label.rectTransform.sizeDelta = new Vector2(0.28f, 0.07f);
            label.font = font;
            label.color = Color.white;
            label.outlineWidth = 0.2f;
            label.outlineColor = new Color32(0, 0, 0, 220);
            label.alignment = TextAlignmentOptions.Center;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.enableAutoSizing = true;
            label.fontSizeMin = 0.05f;
            label.fontSizeMax = 0.25f;
            label.text = HintText(false);
            label.gameObject.SetActive(false);
            return label;
        }
    }
}
