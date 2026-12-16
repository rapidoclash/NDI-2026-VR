using System.Collections.Generic;
using System.Linq;
using Museum.Data;
using Museum.Editor;
using Museum.Live;
using Museum.Player;
using Museum.World;
using NUnit.Framework;
using TMPro;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Museum.Tests
{
    /// <summary>Goal 5: the visit code shown to the player, for their own AI assistant.</summary>
    public class VisitCodeTests
    {
        [Test]
        public void ChipShowsTheCodeOnlyWhenOnline()
        {
            Assert.AreEqual("Code de visite : MUSE-K7HY-PCPW", VisitCodeText.Chip(true, "MUSE-K7HY-PCPW"));
            Assert.AreEqual("Serveur du musée injoignable", VisitCodeText.Chip(false, "MUSE-K7HY-PCPW"));
            Assert.AreEqual(VisitCodeText.Offline, VisitCodeText.Chip(true, null));
        }

        [Test]
        public void McpUrlHasNoDoubleSlash()
        {
            Assert.AreEqual("http://localhost:3000/mcp", VisitCodeText.McpUrl("http://localhost:3000"));
            Assert.AreEqual("https://host/mcp", VisitCodeText.McpUrl("https://host/"));
        }

        [Test]
        public void PanelMirrorsTheSiteHelp()
        {
            var t = VisitCodeText.Panel(true, "MUSE-K7HY-PCPW", "http://localhost:3000");
            StringAssert.Contains("Pilotez votre visite depuis votre IA", t);
            StringAssert.Contains("Branchez le serveur MCP du musée à votre assistant IA (Claude, ChatGPT, Cursor…)", t);
            StringAssert.Contains("MUSE-K7HY-PCPW", t);
            StringAssert.Contains("http://localhost:3000/mcp", t);
            StringAssert.Contains("« Mon code de visite est MUSE-K7HY-PCPW. Emmène-moi voir l'exposition la plus ancienne du musée. »", t);
            var off = VisitCodeText.Panel(false, "MUSE-K7HY-PCPW", "http://localhost:3000");
            StringAssert.Contains(VisitCodeText.Offline, off);
            StringAssert.DoesNotContain("MUSE-K7HY-PCPW", off);
            StringAssert.Contains("Pilotez votre visite depuis votre IA", off);   // the explanation stays
        }

        [Test]
        public void LabelFollowsTheSession()
        {
            var go = new GameObject("label", typeof(RectTransform));
            var label = go.AddComponent<VisitCodeLabel>();
            label.Label = go.AddComponent<TextMeshPro>();
            label.Kind = VisitCodeLabel.Style.Chip;
            Assert.IsTrue(label.Refresh(false, null, "http://x"));
            Assert.AreEqual(VisitCodeText.Offline, label.Label.text);
            Assert.IsTrue(label.Refresh(true, "MUSE-AAAA-BBBB", "http://x"));    // server came up
            Assert.IsFalse(label.Refresh(true, "MUSE-AAAA-BBBB", "http://x"));   // nothing changed: no rewrite
            Assert.IsTrue(label.Refresh(true, "MUSE-CCCC-DDDD", "http://x"));    // 404: new visit
            StringAssert.Contains("MUSE-CCCC-DDDD", label.Label.text);
            Object.DestroyImmediate(go);
        }

        [Test]
        public void ControllerCodeSitsBelowTheHint()
        {
            Assert.Less(VisitCodeLabel.ControllerOffset.y + 0.035f / 2, LocomotionSettings.HintOffset.y - 0.07f / 2,
                        "code label top under the hint label bottom");
        }

        [Test]
        public void SceneShowsTheCodeOnBothPlayers()
        {
            EditorSceneManager.OpenScene(SceneBuilder.ScenePath, OpenSceneMode.Single);
            var session = All<VisitSession>().Single();
            var labels = All<VisitCodeLabel>().Where(l => l.Kind == VisitCodeLabel.Style.Chip).ToList();
            Assert.AreEqual(2, labels.Count);
            Assert.IsTrue(labels.All(l => l.Session == session));
            var xr = labels.Single(l => l.Label is TextMeshPro);
            Assert.AreSame(All<LocomotionSettings>().Single().Hint.transform.parent, xr.transform.parent);
            Assert.IsTrue(xr.gameObject.activeSelf);
            Assert.IsNotNull(xr.Head);
            Assert.IsNotNull(labels.Single(l => l.Label is TextMeshProUGUI).GetComponentInParent<Canvas>(true));
        }

        [Test]
        public void HallPanelStaysClear()
        {
            EditorSceneManager.OpenScene(SceneBuilder.ScenePath, OpenSceneMode.Single);
            var panel = All<VisitCodeLabel>().Single(l => l.Kind == VisitCodeLabel.Style.Panel);
            var content = MuseumLoader.LoadFromResources();
            var start = All<NodeAnchor>().Single(n => n.NodeId == content.Meta.StartNode);
            var hall = start.GetComponentInParent<RoomGeometry>();
            Assert.AreSame(hall, panel.GetComponentInParent<RoomGeometry>());
            var p = panel.transform.position;
            var flat = new Vector3(p.x - start.transform.position.x, 0, p.z - start.transform.position.z);
            Assert.That(flat.magnitude, Is.InRange(PanelSpot.MinDistance, PanelSpot.MaxDistance));
            Assert.Greater(Vector3.Dot(panel.transform.forward, flat.normalized), 0.5f, "text faces the start position");
            var look = Vector3.ProjectOnPlane(Spawn.At(start).rotation * Vector3.forward, Vector3.up).normalized;
            Assert.Greater(Vector3.Dot(look, flat.normalized), 0.3f, "in front of the player on arrival");
            foreach (var a in hall.GetComponentsInChildren<ExhibitAnchor>(true).Select(x => x.transform.position)
                         .Concat(hall.GetComponentsInChildren<NodeAnchor>(true).Select(x => x.transform.position))
                         .Concat(content.GetNode(start.NodeId).Links.Select(l => All<NodeAnchor>().Single(n => n.NodeId == l.To).transform.position))
                         .Append(GameObject.Find("slot").transform.position))
            {
                Assert.GreaterOrEqual(Vector2.Distance(new Vector2(p.x, p.z), new Vector2(a.x, a.z)), PanelSpot.Clearance);
                // Not on the way (nor the sight line) from the start to an exit, an exhibit or the slot machine.
                var s0 = new Vector2(start.transform.position.x, start.transform.position.z);
                var s1 = new Vector2(a.x, a.z);
                if ((s1 - s0).sqrMagnitude < 0.01f) continue;
                var t = Mathf.Clamp01(Vector2.Dot(new Vector2(p.x, p.z) - s0, s1 - s0) / (s1 - s0).sqrMagnitude);
                Assert.GreaterOrEqual(Vector2.Distance(new Vector2(p.x, p.z), s0 + t * (s1 - s0)), PanelSpot.Clearance, $"on the way to {a}");
            }
            Assert.AreSame(All<VisitSession>().Single(), panel.Session);
        }

        static List<T> All<T>() where T : Object =>
            Resources.FindObjectsOfTypeAll<T>().Where(o => !UnityEditor.EditorUtility.IsPersistent(o)).ToList();
    }
}
