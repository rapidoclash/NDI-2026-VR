using System.Collections.Generic;
using System.Linq;
using Museum.Player;
using Museum.Sheets;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Museum.Guide
{
    /// <summary>
    /// The guide's chat on PC: G opens a panel on the right of the screen (the conversation, a status line, a field),
    /// Enter sends, Escape closes. While it is open the player types: walking, looking, the sheets, the plan and the
    /// lever are held (<see cref="PcPlayer.Frozen"/>, <see cref="ExhibitInteractor.Suspend"/>), so ZQSD only type.
    /// </summary>
    public class ChatPanel : MonoBehaviour
    {
        public const string Placeholder = "Écris ta question…";
        public const string HintText = "G : guide · V : parler";
        public const string Ready = "Entrée : envoyer · Échap : fermer";
        public const string Answering = "Le guide répond…";
        /// <summary>Conversation lines shown (the last ones).</summary>
        public const int ShownLines = 10;

        public GuideChat Chat;
        /// <summary>The spoken guide: its state shows on the hint line (« À l'écoute… »).</summary>
        public VoiceLink Voice;
        public PcPlayer Pc;
        public ExhibitInteractor Exhibits;
        public InputActionReference ChatAction;
        /// <summary>The panel's canvas, inactive while closed.</summary>
        public GameObject Root;
        /// <summary>The "G : guide · V : parler" line, shown on PC while the guide is on.</summary>
        public GameObject Hint;
        public TMP_Text HintLabel;
        public TMP_Text Transcript;
        public TMP_Text Status;
        public TMP_InputField Field;

        /// <summary>A chat field has the keyboard: other keyboard controls (V to talk…) stand still.</summary>
        public static bool Typing { get; private set; }

        public bool IsOpen { get; private set; }

        bool focusNextFrame;

        void Awake()
        {
            Root.SetActive(false);
            if (Voice != null) Voice.Conversation = Chat.Conversation;   // one conversation for the chat and the voice
            Field.onSubmit.AddListener(_ => Submit());
            Chat.Conversation.Changed += Refresh;
        }

        void OnDestroy()
        {
            if (IsOpen) Close();
        }

        void Update()
        {
            if (Hint != null)
            {
                var voice = Voice != null ? Voice.StatusText : "";
                HintLabel.text = voice.Length > 0 ? voice : HintText;
                Hint.SetActive(PlayerMode.Current == PlayerMode.Mode.Pc && !IsOpen && (Chat.Available || voice.Length > 0));
            }
            if (!IsOpen)
            {
                if (ChatAction != null && ChatAction.action.WasPressedThisFrame()) Open();
                return;
            }
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                Close();
                return;
            }
            if (focusNextFrame)
            {
                focusNextFrame = false;
                Field.ActivateInputField();   // not the frame of G, or the field would get the "g"
            }
            Field.interactable = Chat.Available;
            Status.text = !Chat.Available ? GuideChat.Unavailable : Chat.Answering ? Answering : Ready;
        }

        /// <summary>Opens the panel and gives it the keyboard; refused while something else (the plan) holds the player.</summary>
        public void Open()
        {
            if (IsOpen || (Pc != null && Pc.Frozen)) return;
            IsOpen = true;
            Typing = true;
            Root.SetActive(true);
            if (Pc != null) Pc.Frozen = true;
            if (Exhibits != null) Exhibits.Suspend(this, true);
            focusNextFrame = true;
            Refresh();
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            Typing = false;
            Field.DeactivateInputField();
            Root.SetActive(false);
            if (Pc != null) Pc.Frozen = false;
            if (Exhibits != null) Exhibits.Suspend(this, false);
        }

        /// <summary>Sends the field's text (Enter) and keeps the keyboard in the field.</summary>
        public void Submit()
        {
            var text = Field.text;
            Field.text = "";
            if (!string.IsNullOrWhiteSpace(text)) Chat.Send(text);
            Refresh();
            focusNextFrame = IsOpen;
        }

        void Refresh() => Transcript.text = Format(Chat.Conversation.Lines);

        /// <summary>Speaker names, set like an interview transcript: small letterspaced capitals above the words.</summary>
        public const string You = "VOUS", Guide = "LE GUIDE";

        /// <summary>
        /// The last <see cref="ShownLines"/> lines as rich text, like a printed interview: the speaker in small
        /// capitals, then the words; the visitor's words in italics. The words themselves are never parsed as tags.
        /// </summary>
        public static string Format(IReadOnlyList<GuideLine> lines) =>
            string.Join("\n\n", lines.Skip(System.Math.Max(0, lines.Count - ShownLines)).Select(l =>
                l.Error ? $"<color=#E2A47A><noparse>{l.Text}</noparse></color>"
                : l.FromUser ? $"{Speaker(You)}<i><noparse>{l.Text}</noparse></i>"
                : $"{Speaker(Guide)}<noparse>{l.Text}</noparse>"));

        static string Speaker(string name) =>
            $"<alpha=#9E><size=62%><cspace=0.14em>{name}</cspace></size><alpha=#FF>\n";

        /// <summary>
        /// The panel and the hint as screen overlays, the panel hidden: built by the scene builder, then
        /// <see cref="Chat"/>, <see cref="Pc"/>, <see cref="Exhibits"/> and <see cref="ChatAction"/> are set.
        /// </summary>
        public static ChatPanel Create(GameObject host, SheetFonts fonts)
        {
            var panel = host.AddComponent<ChatPanel>();
            panel.Root = Overlay("ChatOverlay", host.transform, 11);

            var box = Add<Image>("Box", panel.Root.transform);
            box.color = new Color(MuseumStyle.Enamel.r, MuseumStyle.Enamel.g, MuseumStyle.Enamel.b, 0.94f);
            var rt = box.rectTransform;
            rt.anchorMin = new Vector2(1, 0);
            rt.anchorMax = new Vector2(1, 1);
            rt.pivot = new Vector2(1, 0.5f);
            rt.offsetMin = new Vector2(-560, 100);
            rt.offsetMax = new Vector2(-24, -100);

            var heading = MuseumStyle.Caps(Text("Heading", box.transform, fonts.SansBold, 15, MuseumStyle.CreamQuiet, TextAlignmentOptions.TopLeft));
            heading.text = "Le guide du musée";
            heading.rectTransform.anchorMin = new Vector2(0, 1);
            heading.rectTransform.anchorMax = new Vector2(1, 1);
            heading.rectTransform.pivot = new Vector2(0.5f, 1);
            heading.rectTransform.offsetMin = new Vector2(32, -56);
            heading.rectTransform.offsetMax = new Vector2(-32, -28);
            var topRule = Add<Image>("Rule", box.transform);
            topRule.color = MuseumStyle.RuleOnEnamel;
            topRule.rectTransform.anchorMin = new Vector2(0, 1);
            topRule.rectTransform.anchorMax = new Vector2(1, 1);
            topRule.rectTransform.offsetMin = new Vector2(32, -64);
            topRule.rectTransform.offsetMax = new Vector2(-32, -63);

            panel.Transcript = Text("Transcript", box.transform, fonts.Serif, 21, MuseumStyle.Cream, TextAlignmentOptions.BottomLeft);
            Stretch(panel.Transcript.rectTransform, new Vector2(32, 124), new Vector2(-32, -80));
            panel.Transcript.lineSpacing = 6;
            panel.Transcript.textWrappingMode = TextWrappingModes.Normal;
            panel.Transcript.overflowMode = TextOverflowModes.Truncate;

            panel.Status = Text("Status", box.transform, fonts.Sans, 15, MuseumStyle.CreamQuiet, TextAlignmentOptions.Left);
            Bottom(panel.Status.rectTransform, 80, 30);

            // The field is a line to write on: a hairline under the words, no grey box.
            var fieldBack = Add<Image>("Field", box.transform);
            fieldBack.color = new Color(0, 0, 0, 0);
            var underline = Add<Image>("Underline", fieldBack.transform);
            underline.color = MuseumStyle.CreamQuiet;
            underline.rectTransform.anchorMin = Vector2.zero;
            underline.rectTransform.anchorMax = new Vector2(1, 0);
            underline.rectTransform.offsetMin = Vector2.zero;
            underline.rectTransform.offsetMax = new Vector2(0, 1.5f);
            Bottom(fieldBack.rectTransform, 20, 52);
            var area = new GameObject("Text Area", typeof(RectTransform), typeof(RectMask2D)).GetComponent<RectTransform>();
            area.SetParent(fieldBack.transform, false);
            Stretch(area, new Vector2(14, 6), new Vector2(-14, -6));
            var placeholder = Text("Placeholder", area, fonts.SerifItalic, 21, MuseumStyle.CreamQuiet, TextAlignmentOptions.Left);
            placeholder.text = Placeholder;
            Stretch(placeholder.rectTransform, Vector2.zero, Vector2.zero);
            var input = Text("Text", area, fonts.Serif, 21, MuseumStyle.Cream, TextAlignmentOptions.Left);
            Stretch(input.rectTransform, Vector2.zero, Vector2.zero);
            var field = fieldBack.gameObject.AddComponent<TMP_InputField>();
            field.textViewport = area;
            field.textComponent = input;
            field.placeholder = placeholder;
            field.lineType = TMP_InputField.LineType.SingleLine;
            field.characterLimit = GuideConversation.MaxUserChars;
            field.fontAsset = fonts.Serif;
            field.pointSize = 21;
            field.richText = false;
            panel.Field = field;

            var hintRoot = Overlay("GuideHint", host.transform, 9);
            hintRoot.SetActive(true);
            var hint = MuseumStyle.OnScene(Text("Label", hintRoot.transform, fonts.SansBold, 24, MuseumStyle.Cream, TextAlignmentOptions.BottomLeft), fonts);
            hint.rectTransform.anchorMin = hint.rectTransform.anchorMax = hint.rectTransform.pivot = Vector2.zero;
            hint.rectTransform.anchoredPosition = new Vector2(32, 64);   // above the plan's "M" hint
            hint.rectTransform.sizeDelta = new Vector2(500, 40);
            hint.text = HintText;
            panel.Hint = hintRoot;
            panel.HintLabel = hint;
            hintRoot.SetActive(false);
            return panel;
        }

        static GameObject Overlay(string name, Transform parent, int order)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.transform.SetParent(parent, false);
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = order;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1;
            go.SetActive(false);
            return go;
        }

        static T Add<T>(string name, Transform parent) where T : Component
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go.AddComponent<T>();
        }

        static TMP_Text Text(string name, Transform parent, TMP_FontAsset font, float size, Color color, TextAlignmentOptions alignment)
        {
            var t = Add<TextMeshProUGUI>(name, parent);
            t.font = font;
            t.fontSize = size;
            t.color = color;
            t.alignment = alignment;
            t.raycastTarget = false;
            return t;
        }

        static void Stretch(RectTransform rt, Vector2 min, Vector2 max)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = min;
            rt.offsetMax = max;
        }

        static void Bottom(RectTransform rt, float y, float height)
        {
            rt.anchorMin = new Vector2(0, 0);
            rt.anchorMax = new Vector2(1, 0);
            rt.pivot = new Vector2(0.5f, 0);
            rt.offsetMin = new Vector2(32, y);
            rt.offsetMax = new Vector2(-32, y + height);
        }
    }
}
