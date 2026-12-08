using System.Collections.Generic;
using System.Linq;
using Museum.Data;
using Museum.Editor;
using Museum.Plan;
using Museum.World;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Museum.Tests
{
    public class PlanFitTests
    {
        static readonly Vector3[] World =
        {
            new Vector3(0, 0, 0), new Vector3(4.8f, 0, 17.4f), new Vector3(-10f, 1f, 3f), new Vector3(7f, 0, -12f),
        };

        /// <summary>World (x, z) to plan by a known similarity: scale 1.667, rotation 30°, optional X mirror, offset (50, 50).</summary>
        static Vector2 Known(Vector3 w, bool mirror)
        {
            var x = mirror ? -w.x : w.x;
            var r = 30f * Mathf.Deg2Rad;
            var p = new Vector2(x * Mathf.Cos(r) - w.z * Mathf.Sin(r), x * Mathf.Sin(r) + w.z * Mathf.Cos(r));
            return p * 1.667f + new Vector2(50, 50);
        }

        static List<(Vector3, Vector2)> Pairs(bool mirror) => World.Select(w => (w, Known(w, mirror))).ToList();

        [Test]
        public void RecoversAKnownTransform()
        {
            var fit = PlanFit.Solve(Pairs(false));
            Assert.Less(fit.MaxResidual, 1e-3f);
            var probe = new Vector3(3, 0, 5);
            Assert.Less(Vector2.Distance(Known(probe, false), fit.ToPlan(probe)), 1e-3f);
            Assert.AreEqual(1.667f, fit.Scale, 1e-3f);
        }

        [Test]
        public void RecoversAMirroredTransform()
        {
            var fit = PlanFit.Solve(Pairs(true));
            Assert.IsTrue(fit.Mirrored);
            Assert.Less(fit.MaxResidual, 1e-3f);
            var probe = new Vector3(-2, 0, 8);
            Assert.Less(Vector2.Distance(Known(probe, true), fit.ToPlan(probe)), 1e-3f);
        }

        [Test]
        public void DirectionsFollowTheRotationWithoutTheOffset()
        {
            var fit = PlanFit.Solve(Pairs(false));
            var d = fit.DirectionToPlan(new Vector3(0, 0, 1));
            var expected = (Known(new Vector3(0, 0, 1), false) - Known(Vector3.zero, false)).normalized;
            Assert.Less(Vector2.Distance(expected, d), 1e-4f);
        }

        [Test]
        public void OnePairIsNotEnough()
        {
            Assert.Throws<MuseumDataException>(() => PlanFit.Solve(Pairs(false).Take(1).ToList()));
        }

        [Test]
        public void TheBuiltSceneMatchesThePlanCoordinates()
        {
            var content = MuseumLoader.LoadFromResources();
            EditorSceneManager.OpenScene(SceneBuilder.ScenePath, OpenSceneMode.Single);
            var pairs = Object.FindObjectsByType<NodeAnchor>(FindObjectsInactive.Include)
                .Select(a => (a.transform.position, new Vector2(content.GetNode(a.NodeId).Plan.X, content.GetNode(a.NodeId).Plan.Y)))
                .ToList();
            Assert.AreEqual(14, pairs.Count);
            var fit = PlanFit.Solve(pairs);
            Debug.Log($"[museum] plan fit: scale {fit.Scale:F3}, mirrored {fit.Mirrored}, max residual {fit.MaxResidual:F3}");
            Assert.Less(fit.MaxResidual, PlanFit.MaxHealthyResidual);
        }
    }
}
