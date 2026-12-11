using System.Collections.Generic;
using System.Linq;
using Museum.Data;
using Museum.Editor;
using Museum.Player;
using Museum.Plan;
using Museum.World;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Museum.Tests
{
    /// <summary>Travel on the scene saved by Museum/Build scene, with the PC player.</summary>
    public class NodeTravelTests
    {
        MuseumContent content;
        NodeTravel travel;
        PcPlayer pc;

        static T[] All<T>() where T : Object => Object.FindObjectsByType<T>(FindObjectsInactive.Include);
        static NodeAnchor Node(string id) => All<NodeAnchor>().Single(n => n.NodeId == id);

        IEnumerable<ExhibitAnchor> ExhibitsOf(string roomId) =>
            All<ExhibitAnchor>().Where(e => content.GetItem(e.ItemId).RoomId == roomId);

        static float Horizontal(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));

        [SetUp]
        public void Open()
        {
            VisitedNodes.Clear();
            content = MuseumLoader.LoadFromResources();
            EditorSceneManager.OpenScene(SceneBuilder.ScenePath, OpenSceneMode.Single);
            pc = All<PcPlayer>().Single();
            travel = new GameObject("Travel").AddComponent<NodeTravel>();
            travel.Pc = pc;
            travel.PcFade = ScreenFade.Create(pc.Eye);
            travel.Init(content, new VisitedNodes(content));
        }

        [TearDown]
        public void Clean() => VisitedNodes.Clear();

        [Test]
        public void MoveNowPutsThePlayerOnTheAnchorFacingTheExhibits()
        {
            travel.MoveNow("energie-fond");
            var anchor = Node("energie-fond");
            Assert.Less(Horizontal(anchor.transform.position, pc.transform.position), 0.01f);
            var facing = ArrivalFacing.For(anchor, ExhibitsOf("energie"));
            Assert.Less(Vector3.Angle(facing, pc.transform.forward), 1f);
        }

        static Pose PoseAt(Vector3 position, Vector3 facing) => new Pose(position, Quaternion.LookRotation(facing, Vector3.up));

        Pose NearHall() => PoseAt(Node("hall").transform.position + new Vector3(1.5f, 0f, 0.5f), new Vector3(1f, 0f, 1f).normalized);

        [Test]
        public void MoveNowToAPosePutsThePlayerThereFacingItsForward()
        {
            var pose = NearHall();
            travel.MoveNow(pose);
            Assert.Less(Horizontal(pose.position, pc.transform.position), 0.01f);
            Assert.Less(Vector3.Angle(pose.forward, pc.transform.forward), 1f);
        }

        [Test]
        public void APoseTripIsBusyUntilTheFadeEndsAndRefusesOtherTrips()
        {
            var pose = NearHall();
            Assert.IsTrue(travel.GoTo(pose));
            Assert.IsTrue(travel.Busy);
            Assert.IsFalse(travel.GoTo(pose));
            Assert.IsFalse(travel.GoTo("ia-entree"));
            for (int i = 0; i < 100 && travel.Busy; i++) travel.Tick(0.05f);
            Assert.IsFalse(travel.Busy);
            Assert.Less(Horizontal(pose.position, pc.transform.position), 0.01f);
        }

        [Test]
        public void InTheHallThePlayerFacesTheTopOfThePlan()
        {
            travel.MoveNow("energie-fond");
            travel.MoveNow("hall");
            Assert.Less(Vector3.Angle(Coordinates.YawDirection(0), pc.transform.forward), 1f);
        }

        [Test]
        public void GoingToTheCurrentNodeDoesNothing()
        {
            travel.MoveNow("ia-entree");
            travel.Tick(0);
            Assert.AreEqual("ia-entree", travel.CurrentNode);
            Assert.IsFalse(travel.GoTo("ia-entree"));
            Assert.IsFalse(travel.Busy);
        }

        [Test]
        public void UnknownNodesAreRefused()
        {
            Assert.IsFalse(travel.GoTo("nope"));
            Assert.IsFalse(travel.GoTo(null));
            Assert.IsFalse(travel.Busy);
        }

        [Test]
        public void ASecondChoiceDuringTheFadeIsIgnored()
        {
            Assert.IsTrue(travel.GoTo("sport-fond"));
            Assert.IsTrue(travel.Busy);
            Assert.IsFalse(travel.GoTo("ville-fond"));
            for (var i = 0; i < 10; i++) travel.Tick(0.1f);
            Assert.IsFalse(travel.Busy);
            Assert.Less(Horizontal(Node("sport-fond").transform.position, pc.transform.position), 0.01f);
        }

        [Test]
        public void TheScreenFadesOutThenBackIn()
        {
            travel.GoTo("espace-entree");
            travel.Tick(NodeTravel.FadeSeconds / 2);
            Assert.AreEqual(0.5f, travel.PcFade.Alpha, 0.05f);
            Assert.Greater(Horizontal(Node("espace-entree").transform.position, pc.transform.position), 1f);
            travel.Tick(NodeTravel.FadeSeconds / 2 + 0.01f);
            Assert.Less(Horizontal(Node("espace-entree").transform.position, pc.transform.position), 0.01f);
            travel.Tick(NodeTravel.FadeSeconds + 0.01f);
            Assert.AreEqual(0f, travel.PcFade.Alpha);
            Assert.IsFalse(travel.Busy);
        }

        [Test]
        public void ArrivedFiresOnce()
        {
            var arrived = new List<string>();
            travel.Arrived += arrived.Add;
            travel.GoTo("ville-entree");
            for (var i = 0; i < 10; i++) travel.Tick(0.1f);
            CollectionAssert.AreEqual(new[] { "ville-entree" }, arrived);
        }

        [Test]
        public void ArrivingMarksTheNodeVisited()
        {
            travel.MoveNow("historique-fond");
            Assert.IsTrue(travel.Visited.Contains("historique-fond"));
        }

        [Test]
        public void WalkingOntoANodeMarksItVisited()
        {
            pc.transform.position = Node("sport-milieu").transform.position + new Vector3(2, 0, 0);
            travel.Tick(0);
            Assert.AreEqual("sport-milieu", travel.CurrentNode);
            Assert.IsTrue(travel.Visited.Contains("sport-milieu"));
        }

        [Test]
        public void ArrivalFacesTheCentreOfTheRoomExhibits()
        {
            var node = new GameObject("n").AddComponent<NodeAnchor>();
            var e1 = new GameObject("e1").AddComponent<ExhibitAnchor>();
            var e2 = new GameObject("e2").AddComponent<ExhibitAnchor>();
            e1.transform.position = new Vector3(2, 1, 0);
            e2.transform.position = new Vector3(2, 1, 2);
            var facing = ArrivalFacing.For(node, new[] { e1, e2 });
            Assert.Less(Vector3.Angle(new Vector3(1, 0, 0.5f), facing), 0.01f);
            Assert.AreEqual(0f, facing.y);
            Assert.Less(Vector3.Angle(Coordinates.YawDirection(0), ArrivalFacing.For(node, new ExhibitAnchor[0])), 0.01f);
        }
    }
}
