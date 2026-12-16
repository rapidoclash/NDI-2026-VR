using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Museum.Live
{
    /// <summary>
    /// A label that shows the visit code of <see cref="Session"/>: it follows the session (server down, then up; a new
    /// visit after a 404) and rewrites its text only when something changed.
    /// </summary>
    public class VisitCodeLabel : MonoBehaviour
    {
        public enum Style { Chip, Panel }

        public VisitSession Session;
        public TMP_Text Label;
        public Style Kind;
        /// <summary>Optional: the label turns to face it (a label on a controller, in XR).</summary>
        public Transform Head;

        bool shown, online;
        string code, url;

        void Update()
        {
            if (Session != null) Refresh(Session.Online, Session.Code, Session.Url);
        }

        void LateUpdate()
        {
            if (Head != null)
                transform.rotation = Quaternion.LookRotation(transform.position - Head.position, Vector3.up);
        }

        /// <summary>Shows the code for this state; returns whether the text was rewritten.</summary>
        public bool Refresh(bool isOnline, string visitCode, string serverUrl)
        {
            if (shown && isOnline == online && visitCode == code && serverUrl == url) return false;
            shown = true;
            online = isOnline;
            code = visitCode;
            url = serverUrl;
            Label.text = Kind == Style.Panel ? VisitCodeText.Panel(online, code, url) : VisitCodeText.Chip(online, code);
            return true;
        }
    
        /// <summary>Below the locomotion hint (<c>LocomotionSettings.HintOffset</c>), a little towards the player.</summary>
        public static readonly Vector3 ControllerOffset = new Vector3(0f, 0.03f, -0.02f);

        /// <summary>XR: a permanent code label on the controller <paramref name="hand"/>, turned towards <paramref name="head"/>.</summary>
        public static VisitCodeLabel CreateOnController(TMP_FontAsset font, Transform hand, Transform head)
        {
            var text = new GameObject("VisitCode", typeof(RectTransform)).AddComponent<TextMeshPro>();
            text.transform.SetParent(hand, false);
            text.transform.localPosition = ControllerOffset;
            text.rectTransform.sizeDelta = new Vector2(0.28f, 0.035f);
            text.font = font;
            text.color = Color.white;
            text.outlineWidth = 0.2f;
            text.outlineColor = new Color32(0, 0, 0, 220);
            text.alignment = TextAlignmentOptions.Center;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.enableAutoSizing = true;
            text.fontSizeMin = 0.04f;
            text.fontSizeMax = 0.15f;
            text.text = VisitCodeText.Offline;
            var label = text.gameObject.AddComponent<VisitCodeLabel>();
            label.Label = text;
            label.Kind = Style.Chip;
            label.Head = head;
            return label;
        }

        /// <summary>PC: the code at the top left of the screen, on its own overlay (shown even when the guide is not).</summary>
        public static VisitCodeLabel CreateOnScreen(TMP_FontAsset font, Transform parent)
        {
            var overlay = new GameObject("VisitCodeOverlay", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            overlay.transform.SetParent(parent, false);
            var canvas = overlay.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 9;
            var scaler = overlay.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1;
            var text = new GameObject("VisitCode", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            text.transform.SetParent(overlay.transform, false);
            text.rectTransform.anchorMin = text.rectTransform.anchorMax = text.rectTransform.pivot = new Vector2(0, 1);
            text.rectTransform.anchoredPosition = new Vector2(32, -32);
            text.rectTransform.sizeDelta = new Vector2(700, 40);
            text.font = font;
            text.fontSize = 22;
            text.color = Color.white;
            text.outlineWidth = 0.2f;
            text.outlineColor = new Color32(0, 0, 0, 200);
            text.alignment = TextAlignmentOptions.TopLeft;
            text.raycastTarget = false;
            text.text = VisitCodeText.Offline;
            var label = text.gameObject.AddComponent<VisitCodeLabel>();
            label.Label = text;
            label.Kind = Style.Chip;
            return label;
        }
    }
}
