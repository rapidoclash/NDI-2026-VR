using System.Linq;
using Museum.Data;
using Museum.Plan;
using NUnit.Framework;
using UnityEngine;

namespace Museum.Tests
{
    public class PlanModelTests
    {
        static MuseumContent content;
        static PlanModel model;

        [OneTimeSetUp]
        public void Load()
        {
            content = MuseumLoader.LoadFromResources();
            model = PlanModel.From(content);
        }

        static Color ColorOf(string roomId)
        {
            Assert.IsTrue(ColorUtility.TryParseHtmlString(content.GetRoom(roomId).Color, out var c));
            return c;
        }

        static int NodeCount => content.Rooms.Sum(r => r.Nodes.Count);

        [Test]
        public void OneDotPerNode()
        {
            Assert.AreEqual(14, NodeCount);
            Assert.AreEqual(NodeCount, model.Dots.Count);
            CollectionAssert.AreEquivalent(content.Rooms.SelectMany(r => r.Nodes).Select(n => n.Id),
                model.Dots.Select(d => d.NodeId));
        }

        [Test]
        public void DotsSitOnThePlanCoordinatesInTheRoomColour()
        {
            var node = content.GetNode("energie-entree");
            var dot = model.Dots.Single(d => d.NodeId == "energie-entree");
            Assert.AreEqual(new Vector2(node.Plan.X, node.Plan.Y), dot.Position);
            Assert.AreEqual("energie", dot.RoomId);
            Assert.AreEqual(ColorOf("energie"), dot.Color);
        }

        [Test]
        public void OneLinePerUndirectedLink()
        {
            var pairs = content.Rooms.SelectMany(r => r.Nodes)
                .SelectMany(n => n.Links.Select(l => string.Join("|", new[] { n.Id, l.To }.OrderBy(s => s, System.StringComparer.Ordinal))))
                .Distinct().Count();
            Assert.AreEqual(pairs, model.Lines.Count);
            Assert.AreEqual(1, model.Lines.Count(l => (l.From == "hall" && l.To == "historique-entree") ||
                                                      (l.From == "historique-entree" && l.To == "hall")));
        }

        [Test]
        public void LinesBetweenRoomsAreNeutralAndInsideARoomInItsColour()
        {
            var door = model.Lines.Single(l => new[] { l.From, l.To }.OrderBy(s => s).SequenceEqual(new[] { "hall", "historique-entree" }));
            Assert.IsTrue(door.BetweenRooms);
            Assert.AreEqual(PlanModel.DoorColor, door.Color);
            var inside = model.Lines.Single(l => new[] { l.From, l.To }.OrderBy(s => s).SequenceEqual(new[] { "energie-entree", "energie-fond" }));
            Assert.IsFalse(inside.BetweenRooms);
            Assert.AreEqual(ColorOf("energie"), inside.Color);
        }

        [Test]
        public void OneLabelPerRoomWithItsName()
        {
            Assert.AreEqual(content.Rooms.Count, model.Labels.Count);
            foreach (var room in content.Rooms)
                Assert.AreEqual(room.Name, model.Labels.Single(l => l.RoomId == room.Id).Text);
        }

        [Test]
        public void LabelsArePlacedAsOnTheSite()
        {
            // Hall: under its single position. Sport (left side): beside its positions, aligned right.
            var hall = model.Labels.Single(l => l.RoomId == "hall");
            Assert.AreEqual(new Vector2(50, 56.5f), hall.Position);
            Assert.AreEqual(TextAnchor.MiddleCenter, hall.Alignment);
            var sport = model.Labels.Single(l => l.RoomId == "sport");
            Assert.AreEqual(TextAnchor.MiddleRight, sport.Alignment);
            Assert.AreEqual(20 - 4.5f, sport.Position.x, 1e-4);
            var energie = model.Labels.Single(l => l.RoomId == "energie");
            Assert.AreEqual(TextAnchor.MiddleLeft, energie.Alignment);
        }

        [Test]
        public void OneAreaPerRoom()
        {
            Assert.AreEqual(content.Rooms.Count, model.Areas.Count);
            Assert.AreEqual(1, model.Areas.Single(a => a.RoomId == "hall").Points.Count);
            Assert.AreEqual(3, model.Areas.Single(a => a.RoomId == "sport").Points.Count);
        }

        [Test]
        public void CaptionNamesTheRoomAndThePosition()
        {
            var node = content.GetNode("energie-entree");
            Assert.AreEqual($"{content.GetRoom("energie").Name} · {node.Name}", model.Caption("energie-entree"));
            StringAssert.StartsWith("Énergie · ", model.Caption("energie-entree"));
        }

        [Test]
        public void CaptionIsEmptyForNoOrUnknownNode()
        {
            Assert.AreEqual("", model.Caption(null));
            Assert.AreEqual("", model.Caption("nope"));
        }
    }
}
