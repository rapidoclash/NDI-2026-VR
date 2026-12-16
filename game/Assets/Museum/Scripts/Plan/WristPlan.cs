using Museum.Player;
using Museum.Sheets;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace Museum.Plan
{
    /// <summary>
    /// The plan in XR: a small panel on the inner side of the left wrist, shown while the player looks at
    /// it like a watch (<see cref="WristGesture"/>). The right hand's ray points a position, the trigger
    /// travels there. While it is shown the exhibits get no input, and an open sheet (held on the same
    /// hand) is put away.
    /// </summary>
    public class WristPlan : MonoBehaviour
    {
        public const float WidthMetres = 0.2f;
        // From the left controller: on the inner (palm) side, a little back towards the wrist.
        static readonly Vector3 Offset = new Vector3(0.06f, 0.02f, -0.06f);

        public SheetFonts Fonts;
        public NodeTravel Travel;
        public ExhibitInteractor Exhibits;
        public Transform Head;
        public Transform LeftHand;

        readonly WristGesture gesture = new WristGesture();
        bool wanted;

        public PlanPanel Panel { get; private set; }
        public bool Shown { get; private set; }

        // Start, not Awake: PlayerMode picks the mode in its own Awake.
        void Start()
        {
            var xr = PlayerMode.Current == PlayerMode.Mode.Xr;
            var events = FindAnyObjectByType<EventSystem>();
            if (events != null)
            {
                var pointer = events.GetComponent<InputSystemUIInputModule>();
                var ray = events.GetComponent<XRUIInputModule>();
                if (pointer != null) pointer.enabled = !xr;
                if (ray != null) ray.enabled = xr;
            }
            if (!xr)
            {
                enabled = false;
                return;
            }
            Build();
        }

        /// <summary>Builds the wrist canvas and the panel from the data (once).</summary>
        public void Build()
        {
            if (Panel != null) return;
            Travel.EnsureReady();
            Panel = PlanPanel.Create(PlanModel.From(Travel.Content), Fonts, withTitle: false);

            var go = new GameObject("WristPlan", typeof(RectTransform), typeof(Canvas), typeof(TrackedDeviceGraphicRaycaster));
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            if (Head != null) canvas.worldCamera = Head.GetComponent<Camera>();
            var rt = (RectTransform)go.transform;
            rt.SetParent(LeftHand, false);
            rt.sizeDelta = Panel.Root.sizeDelta;
            rt.localPosition = Offset;
            // Its readable side (-forward) looks along the controller's +X, the palm side of the left hand.
            rt.localRotation = Quaternion.Euler(0, -90, 0);
            rt.localScale = Vector3.one * (WidthMetres / Panel.Root.sizeDelta.x);

            Panel.transform.SetParent(rt, false);
            Panel.Root.anchorMin = Panel.Root.anchorMax = Panel.Root.pivot = new Vector2(0.5f, 0.5f);
            Panel.Root.anchoredPosition = Vector2.zero;
            Panel.Bind(PlanFit.FromAnchors(Travel.Content, Travel.Nodes), Travel.Visited);
            Panel.Chosen += id => Travel.GoTo(id);
            Panel.gameObject.SetActive(false);
        }

        void Update()
        {
            var face = Panel.transform;
            wanted = gesture.Update(-face.forward, face.position, Head.position, Time.deltaTime) && !Travel.Busy;
            if (Shown) Panel.SetPlayer(Head.position, Head.forward, Travel.CurrentNode);
        }

        // After every Update: the trigger press that chose a position must not reach the exhibits.
        void LateUpdate()
        {
            if (wanted != Shown) SetShown(wanted);
        }

        public void SetShown(bool show)
        {
            Build();
            Shown = show;
            Panel.gameObject.SetActive(show);
            if (show) Panel.SetPlayer(Head.position, Head.forward, Travel.CurrentNode);
            else Panel.Hover(null);
            if (Exhibits == null) return;
            if (show) Exhibits.Panel.Hide();
            Exhibits.Suspend(this, show);
        }
    }
}
