using System.Collections.Generic;
using System.Linq;
using Museum.Data;
using Museum.Editor;
using Museum.Plan;
using Museum.World;
using NUnit.Framework;
using TMPro;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Museum.Tests
{
    /// <summary>The plan panel built from the real data and fonts, fitted on the scene saved by Museum/Build scene.</summary>
    public class PlanPanelTests
    {
        MuseumContent content;
        PlanModel model;
        PlanFit fit;
        VisitedNodes visited;
        PlanPanel panel;
        Dictionary<string, NodeAnchor> anchors;

        [SetUp]
        public void Build()
        {
            VisitedNodes.Clear();
            content = MuseumLoader.LoadFromResources();
            EditorSceneManager.OpenScene(SceneBuilder.ScenePath, OpenSceneMode.Single);
            anchors = Object.FindObjectsByType<NodeAnchor>(FindObjectsInactive.Include).ToDictionary(a => a.NodeId);
            fit = PlanFit.Solve(anchors.Values
                .Select(a => (a.transform.position, new Vector2(content.GetNode(a.NodeId).Plan.X, content.GetNode(a.NodeId).Plan.Y)))
                .ToList());
            model = PlanModel.From(content);
            visited = new VisitedNodes(content);
            visited.Add("hall");
            panel = PlanPanel.Create(model, SheetSetup.LoadFonts(), withTitle: true);
            panel.Bind(fit, visited);
        }

        [TearDown]
        public void Clean()
        {
            Object.DestroyImmediate(panel.gameObject);
            VisitedNodes.Clear();
        }

        PlanDotView Dot(string id) => panel.GetComponentsInChildren<PlanDotView>(true).Single(d => d.NodeId == id);

        [Test]
        public void OneDotPerNode()
        {
            var dots = panel.GetComponentsInChildren<PlanDotView>(true);
            Assert.AreEqual(14, dots.Length);
            CollectionAssert.AreEquivalent(model.Dots.Select(d => d.NodeId), dots.Select(d => d.NodeId));
        }

        [Test]
        public void OneLabelPerRoom()
        {
            var texts = panel.GetComponentsInChildren<TMP_Text>(true).Select(t => t.text).ToList();
            foreach (var room in content.Rooms) Assert.Contains(room.Name, texts);
        }

        [Test]
        public void VisitedDotsAreFilled()
        {
            Assert.IsTrue(Dot("hall").Visited);
            Assert.IsFalse(Dot("ia-entree").Visited);
            visited.Add("ia-entree");
            Assert.IsTrue(Dot("ia-entree").Visited);
        }

        [Test]
        public void ThePlayerMarkerFollowsTheFit()
        {
            var at = anchors["energie-fond"].transform.position;
            panel.SetPlayer(at, Vector3.forward, "energie-fond");
            var dot = model.Dots.Single(d => d.NodeId == "energie-fond").Position;
            Assert.Less(Vector2.Distance(dot, panel.PlayerPlanPosition), 2f);
            Assert.IsTrue(Dot("energie-fond").Current);
            Assert.AreEqual(1, panel.GetComponentsInChildren<PlanDotView>(true).Count(d => d.Current));
        }

        [Test]
        public void BetweenPositionsNoDotIsCurrentButTheMarkerMoves()
        {
            var a = anchors["sport-fond"].transform.position;
            var b = anchors["ville-entree"].transform.position;
            panel.SetPlayer((a + b) / 2, Vector3.forward, null);
            Assert.AreEqual(0, panel.GetComponentsInChildren<PlanDotView>(true).Count(d => d.Current));
            Assert.Less(Vector2.Distance(fit.ToPlan((a + b) / 2), panel.PlayerPlanPosition), 0.01f);
        }

        [Test]
        public void ClickingADotChoosesIt()
        {
            var chosen = new List<string>();
            panel.Chosen += chosen.Add;
            Dot("ville-fond").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
            CollectionAssert.AreEqual(new[] { "ville-fond" }, chosen);
        }

        [Test]
        public void HoveringADotShowsItsCaption()
        {
            Assert.AreEqual("", panel.CaptionText);
            var data = new PointerEventData(null);
            ExecuteEvents.Execute(Dot("energie-entree").gameObject, data, ExecuteEvents.pointerEnterHandler);
            Assert.AreEqual("energie-entree", panel.Hovered);
            Assert.AreEqual(model.Caption("energie-entree"), panel.CaptionText);
            ExecuteEvents.Execute(Dot("energie-entree").gameObject, data, ExecuteEvents.pointerExitHandler);
            Assert.AreEqual("", panel.CaptionText);
        }

        [Test]
        public void EveryTextHasItsGlyphs()
        {
            panel.Hover("energie-entree");
            foreach (var t in panel.GetComponentsInChildren<TMP_Text>(true))
                Assert.IsTrue(t.font.HasCharacters(t.text, out var missing), $"\"{t.text}\": missing {string.Join(",", missing ?? new List<char>())}");
        }

        [Test]
        public void TitleOnlyWhenAsked()
        {
            Assert.IsTrue(panel.GetComponentsInChildren<TMP_Text>(true).Any(t => t.text == PlanPanel.Title));
            var small = PlanPanel.Create(model, SheetSetup.LoadFonts(), withTitle: false);
            Assert.IsFalse(small.GetComponentsInChildren<TMP_Text>(true).Any(t => t.text == PlanPanel.Title));
            Object.DestroyImmediate(small.gameObject);
        }
    }
}
