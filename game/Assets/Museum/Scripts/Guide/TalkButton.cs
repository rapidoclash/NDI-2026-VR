using Museum.Player;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Museum.Guide
{
    /// <summary>
    /// Push-to-talk: hold V on PC (not while the chat field has the keyboard), hold B (right controller) in XR.
    /// </summary>
    public class TalkButton : MonoBehaviour
    {
        public const string XrBinding = "<XRController>{RightHand}/secondaryButton";

        public VoiceLink Voice;
        public InputActionReference PcTalk;

        InputAction xrTalk;
        bool held;

        void OnEnable()
        {
            xrTalk = new InputAction("XrTalk", InputActionType.Button, XrBinding);
            xrTalk.Enable();
            PcTalk?.action.Enable();
        }

        void OnDisable()
        {
            xrTalk?.Dispose();
            xrTalk = null;
            if (held) Voice.ReleaseTalk();
            held = false;
        }

        void Update()
        {
            var pressed = PlayerMode.Current == PlayerMode.Mode.Xr
                ? xrTalk != null && xrTalk.IsPressed()
                : PcTalk != null && PcTalk.action.IsPressed() && !ChatPanel.Typing;
            if (pressed && !held) Voice.PressTalk();
            if (!pressed && held) Voice.ReleaseTalk();
            held = pressed;
        }
    }
}
