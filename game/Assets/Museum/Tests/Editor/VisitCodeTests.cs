using System.Collections.Generic;
using System.Linq;
using Museum.Editor;
using Museum.Live;
using Museum.Player;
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

        static List<T> All<T>() where T : Object =>
            Resources.FindObjectsOfTypeAll<T>().Where(o => !UnityEditor.EditorUtility.IsPersistent(o)).ToList();
    }
}
