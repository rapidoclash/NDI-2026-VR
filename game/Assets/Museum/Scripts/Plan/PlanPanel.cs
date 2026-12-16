using System;
using System.Collections.Generic;
using Museum.Sheets;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Museum.Plan
{
    /// <summary>
    /// The museum plan as a uGUI panel, built from a <see cref="PlanModel"/>: paper like the sheets, room
    /// areas and names in their colour, passages, one <see cref="PlanDotView"/> per position, the player's
    /// marker and a caption naming the position pointed at. It has no canvas of its own: the PC screen
    /// overlay or the XR wrist canvas holds it.
    /// </summary>
    public class PlanPanel : MonoBehaviour
    {
        public const string Title = "Plan du musée";
        /// <summary>Canvas units per plan unit.</summary>
        public const float UnitsPerPlanUnit = 10f;
        const float TitleHeight = 100f, CaptionHeight = 90f, Margin = 20f;
        const float PassageWidth = 0.7f, DoorWidth = 0.5f, LabelSize = 6.4f, MarkerRadius = 1.8f;

        // A gallery leaflet's plan (MuseumStyle): card stock, ink, rooms as quiet grey ground, the room colour
        // on the names, the paths and the stops only.
        static readonly Color Paper = MuseumStyle.Paper, Ink = MuseumStyle.Ink, Muted = MuseumStyle.Quiet;
        static readonly Color Ground = Color.Lerp(MuseumStyle.Paper, MuseumStyle.Ink, 0.06f);
        const float TextInset = 40f;

        PlanModel model;
        PlanFit fit;
        VisitedNodes visited;
        RectTransform map, marker, arrow;
        TMP_Text caption;
        readonly Dictionary<string, PlanDotView> dots = new Dictionary<string, PlanDotView>();

        public string Hovered { get; private set; }
        public string CaptionText => caption.text;
        public Vector2 PlayerPlanPosition { get; private set; }
        public RectTransform Root => (RectTransform)transform;
        public event Action<string> Chosen;

        public static PlanPanel Create(PlanModel model, SheetFonts fonts, bool withTitle)
        {
            var box = PlanModel.ViewBox;
            var mapSize = new Vector2(box.width, box.height) * UnitsPerPlanUnit;
            var top = withTitle ? TitleHeight : Margin;
            var size = new Vector2(mapSize.x + 2 * Margin, top + mapSize.y + CaptionHeight);

            var go = new GameObject("PlanPanel", typeof(RectTransform));
            var panel = go.AddComponent<PlanPanel>();
            panel.model = model;
            var root = panel.Root;
            root.sizeDelta = size;

            var background = Add<Image>("Background", root);
            Stretch(background.rectTransform);
            background.color = Paper;
            background.raycastTarget = true; // clicks on the paper do not fall through to the world

            if (withTitle)
            {
                var title = Text("Title", root, fonts.SerifBold, 50, Ink, TextAlignmentOptions.BottomLeft);
                Place(title.rectTransform, new Vector2(0, 1), new Vector2(size.x - 2 * TextInset, TitleHeight - 18),
                      new Vector2(size.x / 2, -(TitleHeight - 18) / 2));
                var rule = Add<Image>("Rule", root);
                rule.color = MuseumStyle.Rule;
                rule.raycastTarget = false;
                Place(rule.rectTransform, new Vector2(0, 1), new Vector2(size.x - 2 * TextInset, 2), new Vector2(size.x / 2, -TitleHeight + 4));
                title.text = Title;
            }

            panel.map = New("Map", root);
            Place(panel.map, new Vector2(0, 1), mapSize, new Vector2(Margin + mapSize.x / 2, -top - mapSize.y / 2));

            foreach (var area in model.Areas) panel.DrawArea(area);
            foreach (var line in model.Lines)
                panel.Segment("Passage", line.A, line.B, line.BetweenRooms ? DoorWidth : PassageWidth,
                    line.BetweenRooms ? PlanModel.DoorColor : Darker(line.Color));
            foreach (var label in model.Labels) panel.DrawLabel(label, fonts.SansBold);
            foreach (var dot in model.Dots) panel.DrawDot(dot);
            panel.DrawMarker();

            panel.caption = Text("Caption", root, fonts.SerifItalic, 36, Muted, TextAlignmentOptions.MidlineLeft);
            Place(panel.caption.rectTransform, new Vector2(0, 0), new Vector2(size.x - 2 * TextInset, CaptionHeight), new Vector2(size.x / 2, CaptionHeight / 2));
            panel.caption.text = "";
            return panel;
        }

        /// <summary>Connects the floor-to-plan fit and the visited positions (kept up to date).</summary>
        public void Bind(PlanFit planFit, VisitedNodes visitedNodes)
        {
            fit = planFit;
            if (visited != null) visited.Added -= OnVisited;
            visited = visitedNodes;
            visited.Added += OnVisited;
            foreach (var dot in dots.Values) dot.Visited = visited.Contains(dot.NodeId);
        }

        void OnDestroy()
        {
            if (visited != null) visited.Added -= OnVisited;
        }

        void OnVisited(string nodeId)
        {
            if (dots.TryGetValue(nodeId, out var dot)) dot.Visited = true;
        }

        /// <summary>Moves the player's marker; highlights <paramref name="currentNode"/> (none when null).</summary>
        public void SetPlayer(Vector3 worldPosition, Vector3 worldForward, string currentNode)
        {
            PlayerPlanPosition = fit.ToPlan(worldPosition);
            marker.anchoredPosition = ToMap(PlayerPlanPosition);
            var d = fit.DirectionToPlan(worldForward);
            arrow.gameObject.SetActive(d != Vector2.zero);
            if (d != Vector2.zero) marker.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(-d.x, -d.y) * Mathf.Rad2Deg);
            foreach (var dot in dots.Values)
            {
                var here = dot.NodeId == currentNode;
                if (dot.Current != here) dot.Current = here;
            }
        }

        public void Hover(string nodeId)
        {
            Hovered = nodeId;
            caption.text = model.Caption(nodeId);
        }

        public void Unhover(string nodeId)
        {
            if (Hovered == nodeId) Hover(null);
        }

        // Drawing, in plan units converted to the map's local space (origin top left, y up).

        static Vector2 ToMap(Vector2 plan) =>
            new Vector2((plan.x - PlanModel.ViewBox.x) * UnitsPerPlanUnit, -(plan.y - PlanModel.ViewBox.y) * UnitsPerPlanUnit);

        void DrawArea(PlanArea area)
        {
            // Opaque ground, so that overlapping discs and segments of one room do not darken each other.
            var tint = Ground;
            foreach (var p in area.Points) Disc("Area", p, area.Radius, tint);
            for (var i = 1; i < area.Points.Count; i++) Segment("Area", area.Points[i - 1], area.Points[i], area.Radius * 2, tint);
        }

        void DrawLabel(PlanLabel label, TMP_FontAsset font)
        {
            var alignment = label.Alignment == TextAnchor.MiddleLeft ? TextAlignmentOptions.MidlineLeft
                : label.Alignment == TextAnchor.MiddleRight ? TextAlignmentOptions.MidlineRight
                : TextAlignmentOptions.Midline;
            var text = Text("Label " + label.RoomId, map, font, LabelSize * UnitsPerPlanUnit * 0.82f, Darker(label.Color), alignment);
            MuseumStyle.Caps(text);
            var width = 400f;
            var pivotX = label.Alignment == TextAnchor.MiddleLeft ? 0 : label.Alignment == TextAnchor.MiddleRight ? 1 : 0.5f;
            var rt = text.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(pivotX, 0.5f);
            rt.sizeDelta = new Vector2(width, LabelSize * UnitsPerPlanUnit * 1.4f);
            rt.anchoredPosition = ToMap(label.Position);
            text.text = label.Text;
        }

        void DrawDot(PlanDot dot)
        {
            var colour = Darker(dot.Color);
            var hit = Disc("Dot " + dot.NodeId, dot.Position, PlanDotView.HitRadius, new Color(0, 0, 0, 0));
            hit.raycastTarget = true;
            var halo = Child(hit.rectTransform, PlanShapes.Ring, PlanDotView.HitRadius, new Color(colour.r, colour.g, colour.b, 0.45f));
            var fill = Child(hit.rectTransform, PlanShapes.Disc, PlanDotView.Radius, colour);
            var ring = Child(hit.rectTransform, PlanShapes.Ring, PlanDotView.Radius, colour);
            var button = hit.gameObject.AddComponent<Button>();
            button.targetGraphic = ring;
            button.transition = Selectable.Transition.None;
            var id = dot.NodeId;
            button.onClick.AddListener(() => Chosen?.Invoke(id));
            var view = hit.gameObject.AddComponent<PlanDotView>();
            view.Setup(id, this, ring, fill, halo);
            dots[id] = view;
        }

        void DrawMarker()
        {
            marker = New("Player", map);
            marker.anchorMin = marker.anchorMax = new Vector2(0, 1);
            var body = Child(marker, PlanShapes.Disc, MarkerRadius, Ink);
            Child(body.rectTransform, PlanShapes.Disc, MarkerRadius * 0.55f, Paper);
            var a = Child(marker, PlanShapes.Arrow, MarkerRadius * 1.4f, Ink);
            arrow = a.rectTransform;
            arrow.anchoredPosition = new Vector2(0, MarkerRadius * 2.1f * UnitsPerPlanUnit);
        }

        Image Disc(string name, Vector2 at, float radius, Color color)
        {
            var image = Add<Image>(name, map);
            image.sprite = PlanShapes.Disc;
            image.color = color;
            image.raycastTarget = false;
            var rt = image.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
            rt.sizeDelta = Vector2.one * radius * 2 * UnitsPerPlanUnit;
            rt.anchoredPosition = ToMap(at);
            return image;
        }

        void Segment(string name, Vector2 a, Vector2 b, float width, Color color)
        {
            var image = Add<Image>(name, map);
            image.color = color;
            image.raycastTarget = false;
            var rt = image.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
            var pa = ToMap(a);
            var pb = ToMap(b);
            rt.sizeDelta = new Vector2(Vector2.Distance(pa, pb), width * UnitsPerPlanUnit);
            rt.anchoredPosition = (pa + pb) / 2;
            rt.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(pb.y - pa.y, pb.x - pa.x) * Mathf.Rad2Deg);
        }

        static Image Child(RectTransform parent, Sprite sprite, float radius, Color color)
        {
            var image = Add<Image>(sprite.name, parent);
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = false;
            image.rectTransform.sizeDelta = Vector2.one * radius * 2 * UnitsPerPlanUnit;
            return image;
        }

        static TMP_Text Text(string name, RectTransform parent, TMP_FontAsset font, float size, Color color, TextAlignmentOptions alignment)
        {
            var text = Add<TextMeshProUGUI>(name, parent);
            text.font = font;
            text.fontSize = size;
            text.color = color;
            text.alignment = alignment;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Overflow;
            text.raycastTarget = false;
            return text;
        }

        static RectTransform New(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        static T Add<T>(string name, Transform parent) where T : Component => New(name, parent).gameObject.AddComponent<T>();

        static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }

        /// <summary>Positions a rect by its centre, measured from <paramref name="corner"/> of the parent.</summary>
        static void Place(RectTransform rt, Vector2 corner, Vector2 size, Vector2 centre)
        {
            rt.anchorMin = rt.anchorMax = corner;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = size;
            rt.anchoredPosition = centre;
        }

        /// <summary>The room colour darkened towards the ink, as the sheets do, to read on paper.</summary>
        static Color Darker(Color c) => Color.Lerp(c, Ink, 0.25f);

        static Color Hex(string hex) => ColorUtility.TryParseHtmlString(hex, out var c) ? c : Color.magenta;
    }
}
