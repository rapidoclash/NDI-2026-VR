using System.Collections.Generic;
using System.Linq;
using Museum.Player;
using TMPro;
using UnityEngine;

namespace Museum.Guide
{
    /// <summary>
    /// XR: a label above the right controller, turned towards the head. At start it tells « Maintenir B : parler au
    /// guide »; while the visitor talks and the guide answers it shows the last exchange, then hides
    /// <see cref="HoldSeconds"/> after the answer.
    /// </summary>
    public class XrGuidePanel : MonoBehaviour
    {
        public const string HintText = "Maintenir B : parler au guide";
        public const float StartHintSeconds = 8f, HoldSeconds = 6f;
        /// <summary>Longest guide text shown (the rest is heard).</summary>
        public const int MaxChars = 280;
        public static readonly Vector3 Offset = new Vector3(0f, 0.12f, -0.02f);

        public VoiceLink Voice;
        public Transform Head;
        public TextMeshPro Label;

        float hideAt;

        public static string Format(IReadOnlyList<GuideLine> lines)
        {
            var last = lines.Skip(System.Math.Max(0, lines.Count - 2)).Select(l =>
            {
                var text = l.Text.Length > MaxChars ? l.Text.Substring(0, MaxChars) + "…" : l.Text;
                return l.FromUser ? $"<color=#9FD3FF><noparse>{text}</noparse></color>" : $"<noparse>{text}</noparse>";
            });
            return string.Join("\n", last);
        }

        void Start()
        {
            if (PlayerMode.Current != PlayerMode.Mode.Xr) return;
            Show(HintText, StartHintSeconds);
            Voice.Conversation.Changed += () => { if (Voice.Current != VoiceLink.State.Idle) Show(Format(Voice.Conversation.Lines), HoldSeconds); };
            Voice.StateChanged += s =>
            {
                if (s == VoiceLink.State.Listening) Show(VoiceLink.Listening, VoiceLink.MaxPressSeconds);
                else if (s == VoiceLink.State.Answering) Show(VoiceLink.Answering, VoiceTurn.AnswerSeconds + VoiceTurn.TranscriptSeconds);
                else Show(Voice.StatusText.Length > 0 ? Voice.StatusText : Format(Voice.Conversation.Lines), HoldSeconds);
            };
        }

        void Show(string text, float seconds)
        {
            Label.text = text;
            Label.gameObject.SetActive(true);
            hideAt = Time.time + seconds;
        }

        void LateUpdate()
        {
            if (!Label.gameObject.activeSelf) return;
            if (Time.time >= hideAt)
            {
                Label.gameObject.SetActive(false);
                return;
            }
            if (Head != null) Label.transform.rotation = Quaternion.LookRotation(Label.transform.position - Head.position, Vector3.up);
        }

        /// <summary>The label, child of the right controller at <see cref="Offset"/> (inactive).</summary>
        public static TextMeshPro CreateLabel(TMP_FontAsset font, Transform hand)
        {
            var label = new GameObject("GuideLabel", typeof(RectTransform)).AddComponent<TextMeshPro>();
            label.transform.SetParent(hand, false);
            label.transform.localPosition = Offset;
            label.rectTransform.sizeDelta = new Vector2(0.32f, 0.16f);
            label.font = font;
            label.color = Color.white;
            label.outlineWidth = 0.2f;
            label.outlineColor = new Color32(0, 0, 0, 220);
            label.alignment = TextAlignmentOptions.Bottom;
            label.textWrappingMode = TextWrappingModes.Normal;
            label.enableAutoSizing = true;
            label.fontSizeMin = 0.06f;
            label.fontSizeMax = 0.2f;
            label.text = HintText;
            label.gameObject.SetActive(false);
            return label;
        }
    }
}
