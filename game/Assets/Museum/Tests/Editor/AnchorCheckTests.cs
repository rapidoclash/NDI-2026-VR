using System.Collections.Generic;
using System.Linq;
using Museum.Data;
using NUnit.Framework;

namespace Museum.Tests
{
    public class AnchorCheckTests
    {
        const string MuseumJson = @"{ ""meta"": { ""title"": ""M"", ""subtitle"": ""S"", ""startNode"": ""a"" }, ""rooms"": [""salle""] }";
        const string RoomJson = @"{ ""id"": ""salle"", ""kind"": ""theme"", ""name"": ""Salle"", ""tagline"": ""T"", ""color"": ""#112233"",
            ""entryNode"": ""a"",
            ""nodes"": [{ ""id"": ""a"", ""name"": ""A"", ""panorama"": null, ""plan"": { ""x"": 1, ""y"": 2 },
                          ""links"": [{ ""to"": ""a"" }], ""markers"": [{ ""item"": ""x"", ""yaw"": 0, ""pitch"": 0 }],
                          ""slotMachine"": { ""yaw"": 10, ""pitch"": 0 } }],
            ""items"": [{ ""id"": ""x"", ""source"": ""reel"", ""year"": 2010, ""title"": ""X"", ""authors"": ""A"",
                          ""summary"": ""S"", ""anecdote"": ""N"", ""image"": null }] }";

        static MuseumContent Content() => MuseumLoader.Load(name =>
            name == "museum" ? MuseumJson : name == "rooms/salle" ? RoomJson : null);

        static Anchor A(string kind, string id) =>
            new Anchor { Kind = kind, Id = id, Room = "salle", Position = new[] { 0f, 0f, 0f } };

        static AnchorsFile File(List<Anchor> anchors, params string[] skipped) => new AnchorsFile
        {
            Rooms = new Dictionary<string, RoomAnchors>
            {
                ["salle"] = new RoomAnchors { Anchors = anchors, Skipped = skipped.ToList() },
            },
        };

        [Test]
        public void CompleteExportHasNoProblem()
        {
            var anchors = File(new List<Anchor> { A("node", "a"), A("item", "x"), A("slot", null), A("slot", "lever"), A("slot", "reel-0"), A("slot", "reel-1"), A("slot", "reel-2") });
            CollectionAssert.IsEmpty(AnchorCheck.Problems(Content(), anchors));
        }

        [Test]
        public void SkippedItemIsReported()
        {
            var anchors = File(new List<Anchor> { A("node", "a"), A("slot", null), A("slot", "lever"), A("slot", "reel-0"), A("slot", "reel-1"), A("slot", "reel-2") }, "x");
            CollectionAssert.AreEqual(
                new[] { @"item ""x"" has no anchor (skipped by the export)" },
                AnchorCheck.Problems(Content(), anchors));
        }

        [Test]
        public void ItemMissingWithoutReasonIsReported()
        {
            var anchors = File(new List<Anchor> { A("node", "a"), A("slot", null), A("slot", "lever"), A("slot", "reel-0"), A("slot", "reel-1"), A("slot", "reel-2") });
            CollectionAssert.AreEqual(new[] { @"item ""x"" has no anchor" }, AnchorCheck.Problems(Content(), anchors));
        }

        [Test]
        public void ExtraAnchorIsReported()
        {
            var anchors = File(new List<Anchor> { A("node", "a"), A("item", "x"), A("item", "y"), A("slot", null), A("slot", "lever"), A("slot", "reel-0"), A("slot", "reel-1"), A("slot", "reel-2") });
            CollectionAssert.AreEqual(
                new[] { @"anchor item:""y"" has no item in the data" },
                AnchorCheck.Problems(Content(), anchors));
        }

        [Test]
        public void MissingNodeAndSlotAreReported()
        {
            var anchors = File(new List<Anchor> { A("item", "x") });
            CollectionAssert.AreEquivalent(
                new[] { @"node ""a"" has no anchor", @"room ""salle"" has no slot anchor" },
                AnchorCheck.Problems(Content(), anchors));
        }

        [Test]
        public void RoomNotExportedIsReported()
        {
            var anchors = new AnchorsFile { Rooms = new Dictionary<string, RoomAnchors>() };
            CollectionAssert.AreEqual(new[] { @"room ""salle"" was not exported" }, AnchorCheck.Problems(Content(), anchors));
        }

        [Test]
        public void RealExportHasNoProblem()
        {
            var problems = AnchorCheck.Problems(MuseumLoader.LoadFromResources(), AnchorsFile.LoadFromAssets());
            CollectionAssert.IsEmpty(problems, string.Join("\n", problems));
        }

        // Slot machine anchor tests
        static AnchorsFile SlotFile(List<Anchor> anchors) => new AnchorsFile
        {
            Rooms = new Dictionary<string, RoomAnchors>
            {
                ["salle"] = new RoomAnchors { Anchors = anchors, Skipped = new List<string>() },
            },
        };

        [Test]
        public void HallWithSlotAndAllFourPartsHasNoProblem()
        {
            var anchors = SlotFile(new List<Anchor>
            {
                A("node", "a"),
                A("item", "x"),
                A("slot", null),
                A("slot", "lever"),
                A("slot", "reel-0"),
                A("slot", "reel-1"),
                A("slot", "reel-2"),
            });
            CollectionAssert.IsEmpty(AnchorCheck.Problems(Content(), anchors));
        }

        [Test]
        public void HallWithSlotButMissingLeverReportsProblem()
        {
            var anchors = SlotFile(new List<Anchor>
            {
                A("node", "a"),
                A("item", "x"),
                A("slot", null),
                A("slot", "reel-0"),
                A("slot", "reel-1"),
                A("slot", "reel-2"),
            });
            var problems = AnchorCheck.Problems(Content(), anchors);
            CollectionAssert.AreEqual(new[] { @"room ""salle"" has a slot but no slot:lever anchor" }, problems);
        }

        [Test]
        public void HallWithSlotButMissingReel2ReportsProblem()
        {
            var anchors = SlotFile(new List<Anchor>
            {
                A("node", "a"),
                A("item", "x"),
                A("slot", null),
                A("slot", "lever"),
                A("slot", "reel-0"),
                A("slot", "reel-1"),
            });
            var problems = AnchorCheck.Problems(Content(), anchors);
            CollectionAssert.AreEqual(new[] { @"room ""salle"" has a slot but no slot:reel-2 anchor" }, problems);
        }

        [Test]
        public void SlotReel0InRoomWithoutSlotReportsOrphanProblem()
        {
            // No slot anchor in the room, but a slot:reel-0 exists
            var museumJson = @"{ ""meta"": { ""title"": ""M"", ""subtitle"": ""S"", ""startNode"": ""a"" }, ""rooms"": [""salle""] }";
            var roomJson = @"{ ""id"": ""salle"", ""kind"": ""theme"", ""name"": ""Salle"", ""tagline"": ""T"", ""color"": ""#112233"",
                ""entryNode"": ""a"",
                ""nodes"": [{ ""id"": ""a"", ""name"": ""A"", ""panorama"": null, ""plan"": { ""x"": 1, ""y"": 2 },
                              ""links"": [{ ""to"": ""a"" }], ""markers"": [{ ""item"": ""x"", ""yaw"": 0, ""pitch"": 0 }] }],
                ""items"": [{ ""id"": ""x"", ""source"": ""reel"", ""year"": 2010, ""title"": ""X"", ""authors"": ""A"",
                              ""summary"": ""S"", ""anecdote"": ""N"", ""image"": null }] }";

            var content = MuseumLoader.Load(name =>
                name == "museum" ? museumJson : name == "rooms/salle" ? roomJson : null);

            var anchors = SlotFile(new List<Anchor>
            {
                A("node", "a"),
                A("item", "x"),
                A("slot", "reel-0"),
            });
            var problems = AnchorCheck.Problems(content, anchors);
            CollectionAssert.AreEqual(new[] { @"anchor slot:""reel-0"" has no slot" }, problems);
        }

        [Test]
        public void RealExportHasNoSlotProblem()
        {
            var content = MuseumLoader.LoadFromResources();
            var anchors = AnchorsFile.LoadFromAssets();
            var problems = AnchorCheck.Problems(content, anchors);
            var slotProblems = problems.Where(p => p.Contains("slot:") || p.Contains("slot but no")).ToList();
            CollectionAssert.IsEmpty(slotProblems, string.Join("\n", slotProblems));
        }
    }
}
