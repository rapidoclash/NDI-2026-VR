using System.Linq;
using Museum.Data;
using Museum.Editor;
using Museum.Sheets;
using NUnit.Framework;
using TMPro;
using UnityEngine;

namespace Museum.Tests
{
    /// <summary>The panel built with the project fonts, filled with real and longest texts.</summary>
    public class SheetPanelTests
    {
        SheetPanel panel;

        [SetUp]
        public void CreatePanel()
        {
            panel = SheetPanel.Create(SheetSetup.LoadFonts());
        }

        [TearDown]
        public void DestroyPanel()
        {
            Object.DestroyImmediate(panel.gameObject);
        }

        [Test]
        public void InHandTheSheetFollowsTheControllerAtTabletSize()
        {
            var hand = new GameObject("Left Controller").transform;
            try
            {
                hand.SetPositionAndRotation(new Vector3(1, 1.2f, 2), Quaternion.Euler(0, 40, 0));
                panel.AttachTo(hand);
                Assert.AreEqual(hand, panel.transform.parent);
                var width = ((RectTransform)panel.transform).rect.width * panel.transform.lossyScale.x;
                Assert.AreEqual(SheetPanel.HandWidthMetres, width, 0.001f);
                // Above the controller, read by a player behind it: the canvas forward points away.
                Assert.Greater(panel.transform.localPosition.y, 0.1f);
                Assert.Greater(Vector3.Dot(panel.transform.forward, hand.forward), 0.5f);
                hand.position += Vector3.right;
                Assert.AreEqual(2f, panel.transform.position.x, 0.2f);
            }
            finally
            {
                panel.transform.SetParent(null); // the hand would take the panel with it
                Object.DestroyImmediate(hand.gameObject);
            }
        }

        [Test]
        public void BesideAnExhibitTheSheetIsBackInTheWorldAtFullSize()
        {
            var hand = new GameObject("Left Controller").transform;
            var exhibit = new GameObject("item:test").AddComponent<Museum.World.ExhibitAnchor>();
            try
            {
                exhibit.Facing = Vector3.forward;
                panel.AttachTo(hand);
                panel.PlaceBeside(exhibit, new Vector3(0, 1.6f, 2));
                Assert.IsNull(panel.transform.parent);
                var width = ((RectTransform)panel.transform).rect.width * panel.transform.lossyScale.x;
                Assert.AreEqual(SheetPanel.WidthMetres, width, 0.001f);
            }
            finally
            {
                Object.DestroyImmediate(hand.gameObject);
                Object.DestroyImmediate(exhibit.gameObject);
            }
        }

        static string Fill(string pattern, int length) =>
            string.Concat(Enumerable.Repeat(pattern, length / pattern.Length + 1)).Substring(0, length);

        /// <summary>Texts at the schema's maximum lengths, with accents and typographic marks.</summary>
        static SheetModel Longest(string image) => new SheetModel(
            "x", "Énergie", new Color(0.83f, 0.6f, 0.16f), "2046",
            Fill("Réussite « exceptionnelle » d’été ", 100),
            Fill("Équipe franco-québécoise, Université d’Orléans – ", 150),
            Fill("Où l’humanité a réussi, à côté des défis… Ça a changé l’été — très vite. ", 500),
            "Le saviez-vous ?",
            Fill("Dès l’aube, Noël à l’île, où ça bouge ; « tout » change… ", 300),
            image);

        static void AssertInside(SheetPanel panel, string label)
        {
            Canvas.ForceUpdateCanvases();
            var bounds = panel.ContentRect;
            foreach (var text in panel.GetComponentsInChildren<TMP_Text>())
            {
                text.ForceMeshUpdate();
                Assert.IsFalse(text.isTextOverflowing, $"{label}: {text.name} overflows");
                Assert.IsFalse(text.isTextTruncated, $"{label}: {text.name} is truncated");
                var corners = new Vector3[4];
                text.rectTransform.GetWorldCorners(corners);
                foreach (var c in corners)
                {
                    var local = (Vector2)bounds.InverseTransformPoint(c);
                    var r = bounds.rect;
                    Assert.IsTrue(local.x >= r.xMin - 0.5f && local.x <= r.xMax + 0.5f &&
                                  local.y >= r.yMin - 0.5f && local.y <= r.yMax + 0.5f,
                                  $"{label}: {text.name} leaves the panel");
                }
            }
        }

        [Test]
        public void TheSheetIsSetLikeAMuseumLabel()
        {
            var fonts = SheetSetup.LoadFonts();
            var content = MuseumLoader.LoadFromResources();
            var item = content.GetItem("spacex-reutilisable");
            panel.Show(SheetModel.From(item, content.GetRoom(item.RoomId)));
            TMP_Text Named(string name) => panel.GetComponentsInChildren<TMP_Text>(true).Single(t => t.name == name);
            Assert.AreSame(fonts.SerifBold, Named("Title").font);
            Assert.AreSame(fonts.SerifItalic, Named("Authors").font);
            Assert.AreSame(fonts.Serif, Named("Summary").font);
            foreach (var label in new[] { "Room", "Year", "AnecdoteTitle" })
            {
                Assert.AreEqual(fonts.Sans.faceInfo.familyName, Named(label).font.faceInfo.familyName, label);
                Assert.IsTrue((Named(label).fontStyle & FontStyles.UpperCase) != 0, label + " in capitals");
            }
            foreach (var t in panel.GetComponentsInChildren<TMP_Text>(true))
                Assert.AreNotEqual(TextAlignmentOptions.Center, t.alignment, t.name + " is set left, not centred");
            // Type and space only: the paper, the picture frame, the room colour bar and one hairline rule.
            var images = panel.GetComponentsInChildren<UnityEngine.UI.Image>(true).Select(i => i.name).OrderBy(n => n);
            CollectionAssert.AreEqual(new[] { "Accent", "Background", "Rule", "Visual" }, images);
            var accent = panel.GetComponentsInChildren<UnityEngine.UI.Image>(true).Single(i => i.name == "Accent");
            Assert.AreEqual(1f, accent.color.a, "a solid room colour, not a pastel tint");
        }

        [Test]
        public void LongestTextsFitWithAPicture()
        {
            panel.Show(Longest("Images/energie/essor-photovoltaique"));
            AssertInside(panel, "longest with picture");
            Assert.IsTrue(panel.ShowsPicture);
        }

        [Test]
        public void LongestTextsFitWithoutAPicture()
        {
            panel.Show(Longest(null));
            AssertInside(panel, "longest without picture");
            Assert.IsFalse(panel.ShowsPicture);
            Assert.AreEqual("2046", panel.BigYear);
        }

        [Test]
        public void EveryRealItemFitsAndHasAllItsGlyphs()
        {
            var content = MuseumLoader.LoadFromResources();
            foreach (var item in content.Rooms.SelectMany(r => r.Items))
            {
                panel.Show(SheetModel.From(item, content.GetRoom(item.RoomId)));
                Assert.AreEqual(item.Id, panel.ShownItemId);
                AssertInside(panel, item.Id);
                foreach (var text in panel.GetComponentsInChildren<TMP_Text>())
                    Assert.IsTrue(text.font.HasCharacters(text.text, out System.Collections.Generic.List<char> missing),
                                  $"{item.Id}: {text.name} misses {new string(missing?.ToArray() ?? new char[0])}");
            }
        }

        [Test]
        public void TypographicMarksHaveGlyphs()
        {
            panel.Show(Longest(null));
            foreach (var text in panel.GetComponentsInChildren<TMP_Text>())
                Assert.IsTrue(text.font.HasCharacters("’«»–—…ÉéèêàçôîïùœŒ", out System.Collections.Generic.List<char> missing),
                              $"{text.name} misses {new string(missing?.ToArray() ?? new char[0])}");
        }

        [Test]
        public void ShortTextsLeaveTheSpaceToThePicture()
        {
            var content = MuseumLoader.LoadFromResources();
            var item = content.GetItem("spacex-reutilisable");
            panel.Show(SheetModel.From(item, content.GetRoom(item.RoomId)));
            Canvas.ForceUpdateCanvases();
            foreach (var name in new[] { "Meta", "Room", "Title", "Anecdote" })
            {
                var rt = (RectTransform)panel.GetComponentsInChildren<Transform>(true).First(t => t.name == name);
                Assert.LessOrEqual(rt.rect.height, UnityEngine.UI.LayoutUtility.GetPreferredHeight(rt) + 1f, name + " height");
            }
            var pill = (RectTransform)panel.GetComponentsInChildren<Transform>(true).First(t => t.name == "Room");
            Assert.LessOrEqual(pill.rect.width, UnityEngine.UI.LayoutUtility.GetPreferredWidth(pill) + 1f, "pill width");
        }

        [Test]
        public void HideClearsTheShownItem()
        {
            panel.Show(Longest(null));
            panel.Hide();
            Assert.IsNull(panel.ShownItemId);
            Assert.IsFalse(panel.gameObject.activeSelf);
        }
    }
}
