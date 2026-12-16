using System.Linq;
using System.Collections.Generic;
using Museum.Data;
using Museum.Slot;
using NUnit.Framework;
using UnityEngine;

namespace Museum.Tests
{
    public class SlotGameTests
    {
        static Room MakeRoom(string id, string name, string color, string entryNode = null)
        {
            return new Room
            {
                Id = id,
                Name = name,
                Color = color,
                Kind = "theme",
                EntryNode = entryNode ?? id + "-entree",
                Nodes = new List<Node>(),
                Items = new List<Item>()
            };
        }

        static MuseumContent FixtureContent(params Room[] rooms)
        {
            var meta = new Meta { Title = "T", Subtitle = "S", StartNode = rooms[0].EntryNode };
            return new MuseumContent(meta, rooms.ToList());
        }

        #region SlotGame Tests

        [Test]
        public void Start_ValidRoom_ReturnsTrueAndSetsBusy()
        {
            var a = MakeRoom("a", "A", "#111111");
            var b = MakeRoom("b", "B", "#222222");
            var c = MakeRoom("c", "C", "#333333");
            var content = FixtureContent(a, b, c);
            var themed = ReelFaces.From(content);

            var goToCalls = new List<string>();
            var random = new System.Random(42);
            var game = new SlotGame(themed, id => { goToCalls.Add(id); return true; }, random);

            Room started = null;
            game.Started += r => started = r;
            Assert.IsTrue(game.Start("b", Vector3.zero));
            Assert.IsTrue(game.Busy);
            Assert.AreEqual(SlotGame.Spinning, game.Status);
            Assert.AreEqual("b", game.Room.Id);
            Assert.AreEqual("b", started?.Id, "Started raised with the room drawn");
            CollectionAssert.IsEmpty(goToCalls, "no trip before the countdown");
        }

        [Test]
        public void Start_SecondCallWhileBusy_ReturnsFalse()
        {
            var a = MakeRoom("a", "A", "#111111");
            var b = MakeRoom("b", "B", "#222222");
            var c = MakeRoom("c", "C", "#333333");
            var content = FixtureContent(a, b, c);
            var themed = ReelFaces.From(content);

            var random = new System.Random(42);
            var game = new SlotGame(themed, id => true, random);

            Assert.IsTrue(game.Start("b", Vector3.zero));
            Assert.IsFalse(game.Start("a", Vector3.zero));
        }

        [Test]
        public void Start_HallOrUnknown_ReturnsFalseAndNotBusy()
        {
            var a = MakeRoom("a", "A", "#111111");
            var b = MakeRoom("b", "B", "#222222");
            var c = MakeRoom("c", "C", "#333333");
            var content = FixtureContent(a, b, c);
            var themed = ReelFaces.From(content);

            var random = new System.Random(42);
            var game = new SlotGame(themed, id => true, random);

            Assert.IsFalse(game.Start("hall", Vector3.zero));
            Assert.IsFalse(game.Busy);
            Assert.IsFalse(game.Start("nope", Vector3.zero));
            Assert.IsFalse(game.Busy);
        }

        [Test]
        public void Tick_AfterSpinDuration_EntersCountdownWithCorrectStatus()
        {
            var a = MakeRoom("a", "A", "#111111");
            var b = MakeRoom("b", "B", "#222222");
            var c = MakeRoom("c", "C", "#333333");
            var content = FixtureContent(a, b, c);
            var themed = ReelFaces.From(content);

            var random = new System.Random(42);
            var game = new SlotGame(themed, id => true, random);
            game.Start("b", Vector3.zero);

            game.Tick(2.4f, Vector3.zero);
            Assert.AreEqual(SlotGame.Phase.Countdown, game.Current);
            Assert.AreEqual("B ! Départ dans 3", game.Status);
        }

        [Test]
        public void Tick_CountdownSeconds_Shows3Then2Then1()
        {
            var a = MakeRoom("a", "A", "#111111");
            var b = MakeRoom("b", "B", "#222222");
            var c = MakeRoom("c", "C", "#333333");
            var content = FixtureContent(a, b, c);
            var themed = ReelFaces.From(content);

            var random = new System.Random(42);
            var game = new SlotGame(themed, id => true, random);
            game.Start("b", Vector3.zero);

            // Spin phase
            game.Tick(2.4f, Vector3.zero);
            // Countdown: 3
            game.Tick(0.1f, Vector3.zero);
            Assert.AreEqual("B ! Départ dans 3", game.Status);
            // Countdown: 2
            game.Tick(1f, Vector3.zero);
            Assert.AreEqual("B ! Départ dans 2", game.Status);
            // Countdown: 1
            game.Tick(1f, Vector3.zero);
            Assert.AreEqual("B ! Départ dans 1", game.Status);
        }

        [Test]
        public void Tick_AfterCountdown_CallsGoToOnceAndGoesIdle()
        {
            var a = MakeRoom("a", "A", "#111111");
            var b = MakeRoom("b", "B", "#222222");
            var c = MakeRoom("c", "C", "#333333");
            var content = FixtureContent(a, b, c);
            var themed = ReelFaces.From(content);

            var goToCalls = new List<string>();
            var random = new System.Random(42);
            var game = new SlotGame(themed, id => { goToCalls.Add(id); return true; }, random);
            game.Start("b", Vector3.zero);

            game.Tick(2.4f, Vector3.zero); // spin
            game.Tick(3.5f, Vector3.zero); // past countdown

            Assert.AreEqual(SlotGame.Phase.Idle, game.Current);
            Assert.AreEqual(SlotGame.Rest, game.Status);
            CollectionAssert.AreEqual(new[] { "b-entree" }, goToCalls);

            // More ticks call nothing
            game.Tick(1f, Vector3.zero);
            CollectionAssert.AreEqual(new[] { "b-entree" }, goToCalls);
        }

        [Test]
        public void Tick_HeadMoved2_9m_DoesNotCancel()
        {
            var a = MakeRoom("a", "A", "#111111");
            var b = MakeRoom("b", "B", "#222222");
            var c = MakeRoom("c", "C", "#333333");
            var content = FixtureContent(a, b, c);
            var themed = ReelFaces.From(content);

            var random = new System.Random(42);
            var game = new SlotGame(themed, id => true, random);
            var start = new Vector3(0, 1.5f, 0);
            game.Start("b", start);

            game.Tick(2.4f, start); // spin
            // Move 2.9m horizontally + 1m up + turning (yaw doesn't matter, only horizontal pos)
            var moved = start + new Vector3(2.9f, 1f, 0);
            game.Tick(0.5f, moved);
            Assert.AreEqual(SlotGame.Phase.Countdown, game.Current);
        }

        [Test]
        public void Tick_HeadMoved3_1m_DuringSpin_Cancels()
        {
            var a = MakeRoom("a", "A", "#111111");
            var b = MakeRoom("b", "B", "#222222");
            var c = MakeRoom("c", "C", "#333333");
            var content = FixtureContent(a, b, c);
            var themed = ReelFaces.From(content);

            var goToCalls = new List<string>();
            var random = new System.Random(42);
            var game = new SlotGame(themed, id => { goToCalls.Add(id); return true; }, random);
            var start = Vector3.zero;
            game.Start("b", start);

            // During spin, move 3.1m away
            game.Tick(1f, new Vector3(3.1f, 0, 0));
            Assert.AreEqual(SlotGame.Phase.Idle, game.Current);
            Assert.AreEqual(SlotGame.Rest, game.Status);
            Assert.AreEqual(0, goToCalls.Count);

            // Can start again
            Assert.IsTrue(game.Start("a", Vector3.zero));
        }

        [Test]
        public void Tick_HeadMoved3_1m_DuringCountdown_Cancels()
        {
            var a = MakeRoom("a", "A", "#111111");
            var b = MakeRoom("b", "B", "#222222");
            var c = MakeRoom("c", "C", "#333333");
            var content = FixtureContent(a, b, c);
            var themed = ReelFaces.From(content);

            var goToCalls = new List<string>();
            var random = new System.Random(42);
            var game = new SlotGame(themed, id => { goToCalls.Add(id); return true; }, random);
            var start = Vector3.zero;
            game.Start("b", start);

            game.Tick(2.4f, start); // spin done
            // During countdown, move 3.1m away
            game.Tick(0.5f, new Vector3(3.1f, 0, 0));
            Assert.AreEqual(SlotGame.Phase.Idle, game.Current);
            Assert.AreEqual(SlotGame.Rest, game.Status);
            Assert.AreEqual(0, goToCalls.Count);

            // Can start again
            Assert.IsTrue(game.Start("a", Vector3.zero));
        }

        [Test]
        public void Tick_GoToReturnsFalse_GoesIdleAndCanStartAgain()
        {
            var a = MakeRoom("a", "A", "#111111");
            var b = MakeRoom("b", "B", "#222222");
            var c = MakeRoom("c", "C", "#333333");
            var content = FixtureContent(a, b, c);
            var themed = ReelFaces.From(content);

            var random = new System.Random(42);
            var game = new SlotGame(themed, id => false, random); // goTo returns false (busy)
            game.Start("b", Vector3.zero);

            game.Tick(2.4f, Vector3.zero);
            game.Tick(3.5f, Vector3.zero);

            Assert.AreEqual(SlotGame.Phase.Idle, game.Current);
            Assert.IsTrue(game.Start("a", Vector3.zero));
        }

        [Test]
        public void Start_NullRoomId_DrawsUniformly()
        {
            var a = MakeRoom("a", "A", "#111111");
            var b = MakeRoom("b", "B", "#222222");
            var c = MakeRoom("c", "C", "#333333");
            var content = FixtureContent(a, b, c);
            var themed = ReelFaces.From(content);

            var random = new System.Random(12345);
            var game = new SlotGame(themed, id => true, random);

            var counts = new Dictionary<string, int> { { "a", 0 }, { "b", 0 }, { "c", 0 } };
            for (int i = 0; i < 300; i++)
            {
                game.Start(null, Vector3.zero);
                counts[game.Room.Id]++;
                game.Tick(6f, Vector3.zero); // finish the game
            }

            foreach (var kvp in counts)
            {
                Assert.GreaterOrEqual(kvp.Value, 60, $"Room {kvp.Key} drawn {kvp.Value} times, expected at least 60");
            }
        }

        #endregion
    }
}
