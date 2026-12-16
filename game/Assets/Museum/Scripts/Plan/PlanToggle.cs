using Museum.Player;
using Museum.Sheets;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Museum.Plan
{
    /// <summary>
    /// The plan on PC: the M key (the key printed M, whatever the layout) shows it centred over a dimmed
    /// view and frees the mouse; a click on a position travels there. M or Escape closes it. Exhibits and
    /// the player get no input while it is open, including the frame of the click that closes it.
    /// </summary>
    public class PlanToggle : MonoBehaviour
    {
        public const string HintText = "M : plan";
        /// <summary>Share of the screen height the plan takes, and the most of its width.</summary>
        public const float HeightShare = 0.6f, MaxWidthShare = 0.9f;
        static readonly Vector2 Reference = new Vector2(1920, 1080);

        public SheetFonts Fonts;
        public NodeTravel Travel;
        public PcPlayer Pc;
        public ExhibitInteractor Exhibits;
        public InputActionReference PlanAction;
        public GameObject Hint;

        Canvas canvas;
        bool closeAtEndOfFrame;
        Vector2 laidOutFor;

        public PlanPanel Panel { get; private set; }
        public bool IsOpen { get; private set; }

        /// <summary>Size of the overlay canvas for a screen (scaled to the reference height).</summary>
        public static Vector2 CanvasSize(Vector2 screen) => new Vector2(Reference.y * screen.x / screen.y, Reference.y);

        /// <summary>Scale of a panel of <paramref name="panel"/> canvas units to fill its share of the canvas.</summary>
        public static float ScaleFor(Vector2 canvasSize, Vector2 panel) =>
            Mathf.Min(canvasSize.y * HeightShare / panel.y, canvasSize.x * MaxWidthShare / panel.x);

        // Start, not Awake: PlayerMode picks the mode in its own Awake.
        void Start()
        {
            if (PlayerMode.Current == PlayerMode.Mode.Xr)
            {
                if (Hint != null) Hint.SetActive(false);
                enabled = false;
                return;
            }
            Build();
        }

        /// <summary>Builds the overlay and the panel from the data (once; Start calls it).</summary>
        public void Build()
        {
            if (Panel != null) return;
            Travel.EnsureReady();

            var go = new GameObject("PlanOverlay", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.transform.SetParent(transform, false);
            canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = Reference;
            scaler.matchWidthOrHeight = 1;

            var backdrop = new GameObject("Backdrop", typeof(RectTransform)).AddComponent<Image>();
            backdrop.transform.SetParent(go.transform, false);
            backdrop.rectTransform.anchorMin = Vector2.zero;
            backdrop.rectTransform.anchorMax = Vector2.one;
            backdrop.rectTransform.offsetMin = backdrop.rectTransform.offsetMax = Vector2.zero;
            backdrop.color = new Color(0, 0, 0, 0.4f);

            Panel = PlanPanel.Create(PlanModel.From(Travel.Content), Fonts, withTitle: true);
            Panel.transform.SetParent(go.transform, false);
            Panel.Root.anchorMin = Panel.Root.anchorMax = Panel.Root.pivot = new Vector2(0.5f, 0.5f);
            Panel.Root.anchoredPosition = Vector2.zero;
            Panel.Bind(PlanFit.FromAnchors(Travel.Content, Travel.Nodes), Travel.Visited);
            Panel.Chosen += OnChosen;
            go.SetActive(false);
            Panel.gameObject.SetActive(false);
        }

        public void Open()
        {
            Build();
            if (IsOpen) return;
            IsOpen = true;
            if (Exhibits != null)
            {
                Exhibits.Panel.Hide();
                Exhibits.Suspend(this, true);
            }
            if (Pc != null) Pc.Frozen = true;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            canvas.gameObject.SetActive(true);
            Panel.gameObject.SetActive(true);
            Layout();
            ShowPlayer();
            if (Hint != null) Hint.SetActive(false);
        }

        public void Close()
        {
            closeAtEndOfFrame = false;
            if (!IsOpen) return;
            IsOpen = false;
            Panel.Hover(null);
            Panel.gameObject.SetActive(false);
            canvas.gameObject.SetActive(false);
            if (Exhibits != null) Exhibits.Suspend(this, false);
            if (Pc != null) Pc.Frozen = false;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            if (Hint != null) Hint.SetActive(true);
        }

        // A choice closes the plan only at the end of the frame, so the click does not reach the exhibits.
        void OnChosen(string nodeId)
        {
            Travel.GoTo(nodeId);
            closeAtEndOfFrame = true;
        }

        void Update()
        {
            if (!IsOpen) return;
            ShowPlayer();
            Layout();
        }

        void LateUpdate() => EndOfFrame();

        /// <summary>Key handling and deferred closing, after every Update of the frame (LateUpdate calls it).</summary>
        public void EndOfFrame()
        {
            if (closeAtEndOfFrame)
            {
                Close();
                return;
            }
            var key = PlanAction != null && PlanAction.action != null && PlanAction.action.WasPressedThisFrame();
            var escape = Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
            if (IsOpen && (key || escape)) Close();
            else if (!IsOpen && key && !Travel.Busy && !(Pc != null && Pc.Frozen)) Open();   // not while the chat has the keyboard
        }

        void ShowPlayer()
        {
            if (Travel.Pc == null && Travel.Xr == null) return;
            var head = Travel.Head;
            Panel.SetPlayer(head.position, head.forward, Travel.CurrentNode);
        }

        void Layout()
        {
            var screen = new Vector2(Screen.width, Screen.height);
            if (screen == laidOutFor || screen.y <= 0) return;
            laidOutFor = screen;
            Panel.Root.localScale = Vector3.one * ScaleFor(CanvasSize(screen), Panel.Root.sizeDelta);
        }

        /// <summary>Screen overlay with <see cref="HintText"/> in the bottom left corner.</summary>
        public static GameObject CreateHint(TMP_FontAsset font)
        {
            var go = new GameObject("PlanHint", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            go.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = Reference;
            scaler.matchWidthOrHeight = 1;
            var label = new GameObject("Label", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            label.transform.SetParent(go.transform, false);
            var rt = label.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = Vector2.zero;
            rt.anchoredPosition = new Vector2(32, 24);
            rt.sizeDelta = new Vector2(400, 50);
            label.font = font;
            label.fontSize = 26;
            label.alignment = TextAlignmentOptions.BottomLeft;
            label.color = Color.white;
            label.outlineWidth = 0.2f;
            label.outlineColor = new Color32(0, 0, 0, 200);
            label.text = HintText;
            label.raycastTarget = false;
            return go;
        }
    }
}
