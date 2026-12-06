using System.Collections.Generic;
using System.Linq;
using Museum.Data;
using NUnit.Framework;

namespace Museum.Tests
{
    public class MuseumLoaderTests
    {
        static MuseumContent Real() => MuseumLoader.LoadFromResources();

        [Test]
        public void LoadsTheRoomsInMuseumOrder()
        {
            var content = Real();
            CollectionAssert.AreEqual(
                new[] { "hall", "historique", "energie", "ia", "espace", "sport", "ville" },
                content.Rooms.Select(r => r.Id).ToArray());
        }

        [Test]
        public void ReadsTheMeta()
        {
            var content = Real();
            Assert.AreEqual("hall", content.Meta.StartNode);
            Assert.IsNotEmpty(content.Meta.Title);
            Assert.IsNotNull(content.GetNode(content.Meta.StartNode));
        }

        [Test]
        public void FindsNodesRoomsAndItemsById()
        {
            var content = Real();
            Assert.AreEqual("hall", content.GetNode("hall").RoomId);
            Assert.AreEqual("energie", content.GetRoom("energie").Id);
            Assert.AreEqual("energie", content.GetItem("essor-photovoltaique").RoomId);
            Assert.IsNull(content.GetItem("does-not-exist"));
        }

        [Test]
        public void EveryItemAndNodeKnowsTheFileItCameFrom()
        {
            foreach (var room in Real().Rooms)
            {
                Assert.IsTrue(room.Items.All(i => i.RoomId == room.Id), room.Id);
                Assert.IsTrue(room.Nodes.All(n => n.RoomId == room.Id), room.Id);
            }
        }

        [Test]
        public void ReadsNodeDetails()
        {
            var content = Real();
            var hall = content.GetNode("hall");
            Assert.IsNotNull(hall.SlotMachine);
            Assert.IsNotEmpty(hall.Links);
            var entree = content.GetNode("energie-entree");
            Assert.AreEqual("essor-photovoltaique", entree.Markers[0].Item);
            Assert.IsNotEmpty(entree.Visible);
            Assert.AreEqual(-5f, entree.Links[0].Pitch);
        }

        [Test]
        public void NullImageLoadsAsNull()
        {
            var content = MuseumLoader.Load(Fixture(new Dictionary<string, string>
            {
                ["museum"] = MuseumJson("solo"),
                ["rooms/solo"] = RoomJson("solo", @"{ ""id"": ""sans-image"", ""source"": ""fiction"", ""year"": 2040,
                    ""title"": ""T"", ""authors"": ""A"", ""summary"": ""S"", ""anecdote"": ""N"", ""image"": null }"),
            }));
            Assert.IsNull(content.GetItem("sans-image").Image);
        }

        [Test]
        public void MissingImageKeyLoadsAsNull()
        {
            var content = MuseumLoader.Load(Fixture(new Dictionary<string, string>
            {
                ["museum"] = MuseumJson("solo"),
                ["rooms/solo"] = RoomJson("solo", @"{ ""id"": ""sans-image"", ""source"": ""fiction"", ""year"": 2040,
                    ""title"": ""T"", ""authors"": ""A"", ""summary"": ""S"", ""anecdote"": ""N"" }"),
            }));
            Assert.IsNull(content.GetItem("sans-image").Image);
        }

        [Test]
        public void MissingRoomFileThrowsNamingIt()
        {
            var ex = Assert.Throws<MuseumDataException>(() => MuseumLoader.Load(Fixture(new Dictionary<string, string>
            {
                ["museum"] = MuseumJson("fantome"),
            })));
            StringAssert.Contains("fantome", ex.Message);
        }

        [Test]
        public void RoomFileWithAnotherIdThrows()
        {
            var ex = Assert.Throws<MuseumDataException>(() => MuseumLoader.Load(Fixture(new Dictionary<string, string>
            {
                ["museum"] = MuseumJson("solo"),
                ["rooms/solo"] = RoomJson("autre", null),
            })));
            StringAssert.Contains("solo", ex.Message);
        }

        static System.Func<string, string> Fixture(Dictionary<string, string> files) =>
            name => files.TryGetValue(name, out var text) ? text : null;

        static string MuseumJson(string room) =>
            @"{ ""$schema"": ""./museum.schema.json"",
                ""meta"": { ""title"": ""Musée"", ""subtitle"": ""2006 — 2046"", ""startNode"": """ + room + @""" },
                ""rooms"": [""" + room + @"""] }";

        static string RoomJson(string id, string item) =>
            @"{ ""$schema"": ""../room.schema.json"", ""id"": """ + id + @""", ""kind"": ""theme"", ""name"": ""Salle"",
                ""tagline"": ""T"", ""color"": ""#112233"", ""entryNode"": """ + id + @""",
                ""nodes"": [{ ""id"": """ + id + @""", ""name"": ""N"", ""panorama"": null, ""plan"": { ""x"": 1, ""y"": 2 },
                              ""links"": [{ ""to"": """ + id + @""" }] }],
                ""items"": [" + (item ?? "") + "] }";
    }
}
