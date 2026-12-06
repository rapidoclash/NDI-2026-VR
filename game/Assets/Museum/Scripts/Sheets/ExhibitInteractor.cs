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
    /// The XR ray opens sheets through <see cref="Open"/> (goal 1, task 9).
    /// </summary>
    public class ExhibitInteractor : MonoBehaviour
    {
        public const string HintText = "E ou clic : voir la fiche";
        const float LookHeight = 0.25f;     // above the plinth top, where the eye aims
        const float WalkAwayDistance = 4f;

        public SheetPanel Panel;
        /// <summary>Shown while an exhibit is picked and its sheet is not open (<see cref="HintText"/>).</summary>
        public GameObject Hint;
        public Camera Eye;

        MuseumContent content;
        readonly Dictionary<string, ExhibitAnchor> exhibits = new Dictionary<string, ExhibitAnchor>();

        /// <summary>The exhibit looked at this frame, or null.</summary>
        public string Picked { get; private set; }

        void Awake()
        {
            content = MuseumLoader.LoadFromResources();
            foreach (var a in FindObjectsByType<ExhibitAnchor>(FindObjectsSortMode.None))
                exhibits[a.ItemId] = a;
            Panel.Hide();
        }

        void Update()
        {
            var eye = Eye != null ? Eye : Camera.main;
            if (eye == null) return;
            var origin = eye.transform.position;
            Picked = ExhibitPicker.Pick(origin, eye.transform.forward,
                exhibits.Values.Select(a => (a.ItemId, a.transform.position + Vector3.up * LookHeight)));

            var keyboard = Keyboard.current;
            var mouse = Mouse.current;
            var activate = (keyboard != null && keyboard.eKey.wasPressedThisFrame) ||
                           (mouse != null && mouse.leftButton.wasPressedThisFrame);
            if (activate && Picked != null && Picked != Panel.ShownItemId)
                Open(Picked, origin);
            else if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame && Panel.ShownItemId != null)
                Panel.Hide();
            else if (Panel.ShownItemId != null &&
                     Vector3.Distance(origin, exhibits[Panel.ShownItemId].transform.position) > WalkAwayDistance)
                Panel.Hide();

            if (Hint != null) Hint.SetActive(Picked != null && Picked != Panel.ShownItemId);
        }

        /// <summary>Opens (or switches to) the sheet of an exhibit, beside it, facing <paramref name="eye"/>.</summary>
        public void Open(string itemId, Vector3 eye)
        {
            var item = content.GetItem(itemId);
            if (item == null || !exhibits.TryGetValue(itemId, out var anchor)) return;
            Panel.PlaceBeside(anchor, eye);
            Panel.Show(SheetModel.From(item, content.GetRoom(item.RoomId)));
        }
    
        /// <summary>Screen overlay with <see cref="HintText"/>, low in the middle of the view (hidden).</summary>
        public static GameObject CreateHint(TMP_FontAsset font)
        {
            var go = new GameObject("ExhibitHint", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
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
            label.text = HintText;
            label.raycastTarget = false;
            go.SetActive(false);
            return go;
        }
    }
}
