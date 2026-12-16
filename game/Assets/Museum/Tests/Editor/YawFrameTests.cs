using System.Collections.Generic;
using System.Linq;
using Museum.Data;
using Museum.Editor;
using Museum.Live;
using Museum.World;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Museum.Tests
{
    /// <summary>View yaw converted between the game's world and the data's per-node frame.</summary>
    public class YawFrameTests
    {
        [Test]
        public void GameYawInvertsYawDirection()
        {
            foreach (var y in new[] { -170f, -90f, 0f, 45f, 179f })
                Assert.AreEqual(y, new YawFrame().ToData(Coordinates.YawDirection(y)), 0.01f);
        }

        [Test]
        public void OffsetFromMarkers()
        {
            var node = new Node { Id = "n", Markers = { new Marker { Item = "a", Yaw = 30 }, new Marker { Item = "b", Yaw = 120 } } };
            var pos = new Dictionary<string, Vector3> { ["a"] = Coordinates.YawDirection(10) * 3, ["b"] = Coordinates.YawDirection(100) * 3 };
            var f = YawFrame.For(node, Vector3.zero, pos);
            Assert.AreEqual(20f, f.Offset, 0.01f);
            Assert.AreEqual(30f, f.ToData(Coordinates.YawDirection(10)), 0.01f);
            Assert.AreEqual(0f, Vector3.Angle(Coordinates.YawDirection(10), f.ToWorld(30)), 0.01f);
        }

        [Test]
        public void OffsetWrapsAround180()
        {
            var node = new Node { Id = "n", Markers = { new Marker { Item = "a", Yaw = -175 }, new Marker { Item = "b", Yaw = 175 } } };
            var pos = new Dictionary<string, Vector3> { ["a"] = Coordinates.YawDirection(-175) * 3, ["b"] = Coordinates.YawDirection(175) * 3 };
            Assert.AreEqual(0f, YawFrame.For(node, Vector3.zero, pos).Offset, 0.01f);
        }

        [Test]
        public void NoMarkerNoOffset() =>
            Assert.AreEqual(0f, YawFrame.For(new Node { Id = "n" }, Vector3.zero, new Dictionary<string, Vector3>()).Offset);

        [Test]
        public void ToDataStaysWithinHalfTurn()
        {
            var node = new Node { Id = "n", Markers = { new Marker { Item = "a", Yaw = 170 } } };
            var pos = new Dictionary<string, Vector3> { ["a"] = Coordinates.YawDirection(-170) * 3 };
            var f = YawFrame.For(node, Vector3.zero, pos);
            var y = f.ToData(Coordinates.YawDirection(-170));   // the marker itself: -170 + (-20) wraps to 170
            Assert.That(y, Is.GreaterThan(-180f).And.LessThanOrEqualTo(180f));
            Assert.AreEqual(170f, y, 0.01f);
        }

        /// <summary>The data's marker yaws and the exported exhibit positions agree once the offset is applied.</summary>
        [Test]
        public void SceneMarkersAgreeWithTheData()
        {
            var content = MuseumLoader.LoadFromResources();
            EditorSceneManager.OpenScene(SceneBuilder.ScenePath, OpenSceneMode.Single);
            var exhibits = Object.FindObjectsByType<ExhibitAnchor>(FindObjectsInactive.Include)
                .ToDictionary(a => a.ItemId, a => a.transform.position);
            var checkedNodes = 0;
            var residuals = new List<string>();
            foreach (var anchor in Object.FindObjectsByType<NodeAnchor>(FindObjectsInactive.Include))
            {
                var node = content.GetNode(anchor.NodeId);
                var markers = node.Markers.Where(m => exhibits.ContainsKey(m.Item)).ToList();
                if (markers.Count < 2) continue;
                checkedNodes++;
                var frame = YawFrame.For(node, anchor.transform.position, exhibits);
                foreach (var m in markers)
                {
                    var d = Mathf.Abs(Mathf.DeltaAngle(m.Yaw, frame.ToData(exhibits[m.Item] - anchor.transform.position)));
                    if (d > 20f) residuals.Add($"{node.Id}/{m.Item}: {d:0.0}° (offset {frame.Offset:0.0}°)");
                }
            }
            Assert.Greater(checkedNodes, 0);
            Assert.IsEmpty(residuals, string.Join("; ", residuals));
        }
    }
}
