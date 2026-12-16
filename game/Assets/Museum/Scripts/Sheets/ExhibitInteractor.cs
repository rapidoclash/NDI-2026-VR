using System.Collections.Generic;
using System.Linq;
using Museum.Data;
using Museum.World;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Museum.Sheets
{
    /// <summary>
    /// Opens the sheet of the exhibit the player looks at. On PC: click or E opens (or switches),
    /// Escape closes; the sheet also closes when the player walks away from its exhibit.
    /// In XR (<see cref="Pointer"/> set): the hand points at the exhibit, its trigger opens the
    /// sheet on the other hand (<see cref="SheetHand"/>), or closes it when pointing at nothing.
    /// </summary>
    public class ExhibitInteractor : MonoBehaviour
    {
        public const string HintText = "E ou clic : voir la fiche";
        const float LookHeight = 0.25f;     // above the plinth top, where the eye aims
        const float WalkAwayDistance = 4f;
        /// <summary>How far an exhibit can be picked: from the eye on PC, from the hand in XR (after a teleport).</summary>
        public const float PcPickDistance = 2.5f, XrPickDistance = 4f;

        public SheetPanel Panel;
        /// <summary>Shown while an exhibit is picked and its sheet is not open (<see cref="HintText"/>).</summary>
        public GameObject Hint;
        public Camera Eye;
        /// <summary>XR only: the hand that points at exhibits; null on PC (the eye aims).</summary>
        public Transform Pointer;
        /// <summary>XR only: the trigger of <see cref="Pointer"/>.</summary>
        public InputActionReference XrActivate;
        /// <summary>XR only: the other hand, which holds the open sheet; null on PC (sheet beside the exhibit).</summary>
        public Transform SheetHand;

        MuseumContent content;
        readonly Dictionary<string, ExhibitAnchor> exhibits = new Dictionary<string, ExhibitAnchor>();

        readonly HashSet<object> suspenders = new HashSet<object>();

        /// <summary>No pick, no sheet opened or closed, no hint: something else (plan, slot machine) has the input.</summary>
        public bool Suspended => suspenders.Count > 0;

        /// <summary>Suspends the exhibits while any owner (plan, wrist plan, slot machine) holds them.</summary>
        public void Suspend(object owner, bool on)
        {
            if (on) suspenders.Add(owner);
            else suspenders.Remove(owner);
        }

        /// <summary>The exhibit looked at this frame, or null.</summary>
        public string Picked { get; private set; }

        void Awake() => Build();

        /// <summary>Loads the content and finds the exhibits (once; Awake calls it).</summary>
        public void Build()
        {
            if (content != null) return;
            content = MuseumLoader.LoadFromResources();
            foreach (var a in FindObjectsByType<ExhibitAnchor>())
                exhibits[a.ItemId] = a;
            Panel.Hide();
        }

        void Update()
        {
            if (Suspended)
            {
                Picked = null;
                if (Hint != null) Hint.SetActive(false);
                return;
            }
            var eye = Eye != null ? Eye : Camera.main;
            if (eye == null) return;
            var origin = eye.transform.position;
            var aim = Pointer != null ? Pointer : eye.transform;
            Picked = ExhibitPicker.Pick(aim.position, aim.forward,
                exhibits.Values.Select(a => (a.ItemId, a.transform.position + Vector3.up * LookHeight)),
                Pointer != null ? XrPickDistance : PcPickDistance);

            bool activate, close;
            if (Pointer != null)
            {
                var trigger = XrActivate != null && XrActivate.action.WasPressedThisFrame();
                activate = trigger;
                close = trigger && Picked == null;
            }
            else
            {
                var keyboard = Keyboard.current;
                var mouse = Mouse.current;
                activate = (keyboard != null && keyboard.eKey.wasPressedThisFrame) ||
                           (mouse != null && mouse.leftButton.wasPressedThisFrame);
                close = keyboard != null && keyboard.escapeKey.wasPressedThisFrame;
            }

            if (activate && Picked != null && Picked != Panel.ShownItemId)
                Open(Picked, origin);
            else if (close && Panel.ShownItemId != null)
                Panel.Hide();
            else if (Panel.ShownItemId != null && SheetHand == null &&
                     Vector3.Distance(origin, exhibits[Panel.ShownItemId].transform.position) > WalkAwayDistance)
                Panel.Hide();

            // The hint is a screen overlay, not seen in a headset.
            if (Hint != null) Hint.SetActive(Pointer == null && Picked != null && Picked != Panel.ShownItemId);
        }

        /// <summary>Opens (or switches to) the sheet of an exhibit, beside it, facing <paramref name="eye"/>.</summary>
        public void Open(string itemId, Vector3 eye)
        {
            var item = content.GetItem(itemId);
            if (item == null || !exhibits.TryGetValue(itemId, out var anchor)) return;
            if (SheetHand != null) Panel.AttachTo(SheetHand);
            else Panel.PlaceBeside(anchor, eye);
            Panel.Show(SheetModel.From(item, content.GetRoom(item.RoomId)));
        }
    
        /// <summary>Screen overlay with <see cref="HintText"/>, low in the middle of the view (hidden).</summary>
        public static GameObject CreateHint(TMP_FontAsset font) => CreateHint(font, HintText, "ExhibitHint");

        /// <summary>Screen overlay with <paramref name="text"/>, low in the middle of the view (hidden).</summary>
        public static GameObject CreateHint(TMP_FontAsset font, string text, string name = "Hint")
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            go.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            var label = new GameObject("Label", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            label.transform.SetParent(go.transform, false);
            var rt = label.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.22f);
            rt.sizeDelta = new Vector2(800, 60);
            label.font = font;
            label.fontSize = 30;
            label.alignment = TextAlignmentOptions.Center;
            label.color = Color.white;
            label.outlineWidth = 0.2f;
            label.outlineColor = new Color32(0, 0, 0, 200);
            label.text = text;
            label.raycastTarget = false;
            go.SetActive(false);
            return go;
        }
    }
}
