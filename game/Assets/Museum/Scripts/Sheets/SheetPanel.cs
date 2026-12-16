using Museum.World;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Museum.Sheets
{
    /// <summary>
    /// Exhibit sheet on a world-space canvas, 0.9 x 1.2 m, set like a museum wall label: picture (or the year,
    /// large) full-bleed on top, the room colour as a bar along the left edge, then a small-capital line
    /// "ROOM — YEAR", the title, the authors in italics, the summary, a hairline rule and "LE SAVIEZ-VOUS ?".
    /// Type and space only: no pills, no tinted boxes (<see cref="MuseumStyle"/>).
    /// </summary>
    public class SheetPanel : MonoBehaviour
    {
        public const float WidthMetres = 0.9f, HeightMetres = 1.2f;
        /// <summary>Width of the sheet held on an XR controller, like a tablet.</summary>
        public const float HandWidthMetres = 0.27f;
        const float HandTilt = 25f;         // degrees, top leaning away to face the eyes
        const float HandLift = 0.05f;       // from the controller to the bottom of the sheet
        const float PixelsPerMetre = 1000f;
        const float Width = WidthMetres * PixelsPerMetre, Height = HeightMetres * PixelsPerMetre;
        const float Side = 0.85f;           // from the exhibit to the panel centre, sideways
        const float CentreHeight = 1.45f;   // above the floor

        /// <summary>Width of the room colour bar along the left edge.</summary>
        public const float AccentWidth = 12f;

        [SerializeField] RectTransform content;
        [SerializeField] Image visual;
        [SerializeField] RawImage picture;
        [SerializeField] TMP_Text bigYear, room, year, title, authors, summary, anecdoteTitle, anecdote;
        [SerializeField] Image accent;

        public string ShownItemId { get; private set; }
        public RectTransform ContentRect => content;
        public bool ShowsPicture => picture.gameObject.activeSelf && picture.texture != null;
        public string BigYear => bigYear.gameObject.activeSelf ? bigYear.text : null;

        public void Show(SheetModel model)
        {
            gameObject.SetActive(true);
            ShownItemId = model.ItemId;

            var roomInk = MuseumStyle.OnPaper(model.RoomColor);
            accent.color = model.RoomColor;
            room.text = model.RoomName;
            room.color = roomInk;
            year.text = "— " + model.Year;
            title.text = model.Title;
            authors.text = model.Authors;
            summary.text = model.Summary;
            anecdoteTitle.text = model.AnecdoteTitle;
            anecdote.text = model.Anecdote;

            visual.color = Color.Lerp(MuseumStyle.Paper, model.RoomColor, 0.1f);
            var texture = model.ImagePath == null ? null : Resources.Load<Texture2D>(model.ImagePath);
            picture.texture = texture;
            picture.gameObject.SetActive(texture != null);
            bigYear.gameObject.SetActive(texture == null);
            bigYear.text = model.Year;
            bigYear.color = roomInk;

            // Nested layouts (pill in row in body) need the texts measured first: two passes.
            foreach (var text in content.GetComponentsInChildren<TMP_Text>()) text.ForceMeshUpdate();
            LayoutRebuilder.ForceRebuildLayoutImmediate(content);
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(content);
            if (texture != null) Cover(picture, texture);
        }

        public void Hide()
        {
            ShownItemId = null;
            gameObject.SetActive(false);
        }

        /// <summary>
        /// On an XR controller, held like a tablet: above it, tilted towards the eyes, and
        /// following the hand until <see cref="PlaceBeside"/> or <see cref="Hide"/>.
        /// </summary>
        public void AttachTo(Transform hand)
        {
            var scale = HandWidthMetres / WidthMetres;
            var half = HeightMetres * scale / 2;
            var tilt = HandTilt * Mathf.Deg2Rad;
            transform.SetParent(hand, false);
            transform.localScale = Vector3.one * scale / PixelsPerMetre;
            // Canvas forward along the controller's: the player behind the hand reads its face.
            transform.localRotation = Quaternion.Euler(HandTilt, 0, 0);
            transform.localPosition = new Vector3(0, HandLift + half * Mathf.Cos(tilt), 0.03f + half * Mathf.Sin(tilt));
        }

        /// <summary>Beside the exhibit, on the player's side, turned towards the player.</summary>
        public void PlaceBeside(ExhibitAnchor exhibit, Vector3 eye)
        {
            transform.SetParent(null, false);
            transform.localScale = Vector3.one / PixelsPerMetre;
            var facing = exhibit.Facing;
            var side = Vector3.Cross(Vector3.up, facing).normalized;
            var toEye = eye - exhibit.transform.position;
            if (Vector3.Dot(toEye, side) < 0) side = -side;
            var position = exhibit.transform.position + side * Side;
            position.y = CentreHeight;
            var look = position - eye;
            look.y = 0;
            if (look.sqrMagnitude < 1e-4f) look = -facing;
            // A world-space canvas is read from behind its forward axis.
            transform.SetPositionAndRotation(position, Quaternion.LookRotation(look.normalized, Vector3.up));
        }

        /// <summary>Crops the picture to fill its frame, like CSS object-fit: cover.</summary>
        static void Cover(RawImage image, Texture texture)
        {
            var rect = image.rectTransform.rect;
            if (rect.width <= 0 || rect.height <= 0) return;
            var frame = rect.width / rect.height;
            var source = (float)texture.width / texture.height;
            image.uvRect = source > frame
                ? new Rect((1 - frame / source) / 2, 0, frame / source, 1)
                : new Rect(0, (1 - source / frame) / 2, 1, source / frame);
        }

        // ------------------------------------------------------------------ construction

        /// <summary>Builds the panel hierarchy (hidden). Used by the scene builder and the tests.</summary>
        public static SheetPanel Create(SheetFonts fonts)
        {
            var go = new GameObject("SheetPanel", typeof(RectTransform), typeof(Canvas), typeof(SheetPanel));
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = new Vector2(Width, Height);
            rt.localScale = Vector3.one / PixelsPerMetre;
            var panel = go.GetComponent<SheetPanel>();

            Stretch(Add<Image>("Background", rt)).GetComponent<Image>().color = MuseumStyle.Paper;

            panel.content = Stretch(New("Content", rt));
            var column = panel.content.gameObject.AddComponent<VerticalLayoutGroup>();
            Controls(column);

            var visualRt = New("Visual", panel.content);
            panel.visual = visualRt.gameObject.AddComponent<Image>();
            var visualSize = visualRt.gameObject.AddComponent<LayoutElement>();
            visualSize.minHeight = 240;
            visualSize.preferredHeight = 480;   // grows to fill: the longest texts need ~700 px of body
            visualSize.flexibleHeight = 1;
            panel.picture = Stretch(Add<RawImage>("Picture", visualRt)).GetComponent<RawImage>();
            panel.bigYear = Text(New("BigYear", visualRt), fonts.SerifBold, 150, MuseumStyle.Ink);
            Inset(panel.bigYear.rectTransform, 52, 28);
            panel.bigYear.alignment = TextAlignmentOptions.BottomLeft;
            panel.bigYear.characterSpacing = -3;

            var body = New("Body", panel.content);
            var bodyColumn = body.gameObject.AddComponent<VerticalLayoutGroup>();
            Controls(bodyColumn);
            bodyColumn.padding = new RectOffset(52, 48, 30, 40);
            bodyColumn.spacing = 10;

            var meta = New("Meta", body);
            var row = meta.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.childControlWidth = row.childControlHeight = true;
            row.childForceExpandWidth = row.childForceExpandHeight = false;
            row.childAlignment = TextAnchor.MiddleLeft;
            row.spacing = 10;
            panel.room = MuseumStyle.Caps(Text(New("Room", meta), fonts.SansBold, 17, MuseumStyle.Ink));
            panel.room.textWrappingMode = TextWrappingModes.NoWrap;
            panel.year = MuseumStyle.Caps(Text(New("Year", meta), fonts.Sans, 17, MuseumStyle.Quiet));
            panel.year.textWrappingMode = TextWrappingModes.NoWrap;

            panel.title = Text(New("Title", body), fonts.SerifBold, 38, MuseumStyle.Ink);
            panel.title.lineSpacing = -6;
            panel.authors = Text(New("Authors", body), fonts.SerifItalic, 20, MuseumStyle.Quiet);
            panel.summary = Text(New("Summary", body), fonts.Serif, 21, MuseumStyle.Ink);
            panel.summary.lineSpacing = 6;

            var box = New("Anecdote", body);
            var boxColumn = box.gameObject.AddComponent<VerticalLayoutGroup>();
            Controls(boxColumn);
            boxColumn.padding = new RectOffset(0, 0, 8, 0);
            boxColumn.spacing = 6;
            var rule = New("Rule", box);
            rule.gameObject.AddComponent<Image>().color = MuseumStyle.Rule;
            rule.gameObject.AddComponent<LayoutElement>().minHeight = 1.5f;
            panel.anecdoteTitle = MuseumStyle.Caps(Text(New("AnecdoteTitle", box), fonts.SansBold, 16, MuseumStyle.Ink));
            panel.anecdote = Text(New("AnecdoteText", box), fonts.Serif, 20, MuseumStyle.Ink);
            panel.anecdote.lineSpacing = 4;

            // The room colour, last so it draws over the picture's left edge.
            var accentRt = New("Accent", rt);
            accentRt.anchorMin = new Vector2(0, 0);
            accentRt.anchorMax = new Vector2(0, 1);
            accentRt.pivot = new Vector2(0, 0.5f);
            accentRt.offsetMin = Vector2.zero;
            accentRt.offsetMax = new Vector2(AccentWidth, 0);
            panel.accent = accentRt.gameObject.AddComponent<Image>();

            go.SetActive(false);
            return panel;
        }

        static RectTransform New(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        static RectTransform Add<T>(string name, Transform parent) where T : Component
        {
            var rt = New(name, parent);
            rt.gameObject.AddComponent<T>();
            return rt;
        }

        static RectTransform Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            return rt;
        }

        static void Controls(VerticalLayoutGroup group)
        {
            group.childControlWidth = group.childControlHeight = true;
            group.childForceExpandWidth = true;
            group.childForceExpandHeight = false;
        }

        static TMP_Text Text(RectTransform rt, TMP_FontAsset font, float size, Color color)
        {
            var text = rt.gameObject.AddComponent<TextMeshProUGUI>();
            text.font = font;
            text.fontSize = size;
            text.color = color;
            text.textWrappingMode = TextWrappingModes.Normal;
            text.overflowMode = TextOverflowModes.Overflow;
            text.raycastTarget = false;
            return text;
        }

        static void Inset(RectTransform rt, float x, float y)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(x, y);
            rt.offsetMax = new Vector2(-x, -y);
        }
    }
}
