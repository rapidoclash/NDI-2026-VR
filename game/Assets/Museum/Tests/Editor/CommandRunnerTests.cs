using System.Linq;
using System.Text.RegularExpressions;
using Museum.Data;
using Museum.Editor;
using Museum.Live;
using Museum.Plan;
using Museum.Sheets;
using Museum.Slot;
using Museum.World;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

namespace Museum.Tests
{
    /// <summary>The guide's move, open and slot orders carried out in the built scene (PC player, time driven by Tick).</summary>
    public class CommandRunnerTests
    {
        const float Dt = 0.05f;
        CommandRunner runner;
        NodeTravel travel;
        ExhibitInteractor exhibits;
        SlotMachine machine;
        MuseumContent content;

        static T[] All<T>() where T : Object => Object.FindObjectsByType<T>(FindObjectsInactive.Include);

        [SetUp]
        public void Open()
        {
            VisitedNodes.Clear();
            EditorSceneManager.OpenScene(SceneBuilder.ScenePath, OpenSceneMode.Single);
            content = MuseumLoader.LoadFromResources();
            runner = All<CommandRunner>().Single();
            travel = runner.Travel;
            exhibits = runner.Exhibits;
            machine = runner.Slot;
            travel.PcFade = ScreenFade.Create(travel.Pc.Eye);
            travel.EnsureReady();
            exhibits.Build();
            machine.Build();
            Physics.SyncTransforms();
        }

        [TearDown]
        public void Clean() => VisitedNodes.Clear();

        void Run(float seconds)
        {
            for (float t = 0; t < seconds - 1e-4f; t += Dt)
            {
                travel.Tick(Dt);
                machine.Tick(Dt);
                runner.Tick();
            }
        }

        NodeAnchor Anchor(string id) => travel.Nodes.Single(n => n.NodeId == id);

        string OtherNode(string than) => travel.Nodes.Select(n => n.NodeId).First(id => id != than && id != content.Meta.StartNode);

        [Test]
        public void MoveTravelsAndFaces()
        {
            var target = OtherNode(null);
            runner.Run(new GuideCommand { Type = "move", Node = target, LookYaw = 90 });
            Run(3f);
            Assert.AreEqual(target, travel.CurrentNode);
            var positions = All<ExhibitAnchor>().ToDictionary(a => a.ItemId, a => a.transform.position);
            var want = YawFrame.For(content.GetNode(target), Anchor(target).transform.position, positions).ToWorld(90);
            var head = Vector3.ProjectOnPlane(travel.Head.forward, Vector3.up);
            Assert.Less(Vector3.Angle(want, head), 2f);
        }

        [Test]
        public void OpenShowsTheSheet()
        {
            var node = travel.Nodes.Select(n => content.GetNode(n.NodeId)).First(n => n.Markers.Any());
            var item = node.Markers.First().Item;
            runner.Run(new GuideCommand { Type = "open", Node = node.Id, Item = item, LookYaw = 0 });
            Run(3f);
            Assert.AreEqual(node.Id, travel.CurrentNode);
            Assert.AreEqual(item, exhibits.Panel.ShownItemId);
        }

        [Test]
        public void SlotPlaysTheDrawnRoom()
        {
            var room = machine.Faces.First().Id;
            runner.Run(new GuideCommand { Type = "slot", Node = content.Meta.StartNode, Room = room, LookYaw = 0 });
            for (var t = 0f; t < 5f && !machine.Game.Busy; t += Dt) Run(Dt);
            Assert.IsTrue(machine.Game.Busy);
            Assert.AreEqual(room, machine.Game.Room.Id);
        }

        [Test]
        public void OrderWhileTravellingRunsAfterArrival()
        {
            var a = OtherNode(null);
            var b = OtherNode(a);
            Assert.IsTrue(travel.GoTo(a));
            runner.Run(new GuideCommand { Type = "move", Node = b });
            Run(6f);
            Assert.AreEqual(b, travel.CurrentNode);
            Assert.IsFalse(travel.Busy);
        }

        [Test]
        public void UnknownIdsAreIgnored()
        {
            LogAssert.Expect(LogType.Warning, new Regex("unknown"));
            runner.Run(new GuideCommand { Type = "move", Node = "nope" });
            LogAssert.Expect(LogType.Warning, new Regex("unknown"));
            runner.Run(new GuideCommand { Type = "slot", Room = "nope" });
            Run(1f);
            Assert.IsFalse(travel.Busy);
            Assert.IsFalse(machine.Game.Busy);
        }
    }
}
