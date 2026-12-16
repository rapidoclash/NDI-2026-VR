using System.Linq;
using Museum.Data;
using Museum.Editor;
using Museum.Plan;
using Museum.Player;
using Museum.Slot;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Museum.Tests
{
    /// <summary>Playing the slot machine of the built scene with the PC player; time is driven by Tick.</summary>
    public class SlotPlayTests
    {
        const float Dt = 0.05f;
        SlotMachine machine;
        NodeTravel travel;
        PcPlayer pc;
        MuseumContent content;

        static T[] All<T>() where T : Object => Object.FindObjectsByType<T>(FindObjectsInactive.Include);
        static float Horizontal(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));

        [SetUp]
        public void Open()
        {
            VisitedNodes.Clear();
            EditorSceneManager.OpenScene(SceneBuilder.ScenePath, OpenSceneMode.Single);
            content = MuseumLoader.LoadFromResources();
            machine = All<SlotMachine>().Single();
            travel = machine.Travel;
            pc = machine.Pc;
            travel.PcFade = ScreenFade.Create(pc.Eye);   // ScreenFade.Awake does not run on a scene opened in edit mode
            travel.EnsureReady();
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
            }
        }

        void StandAtPlaySpot()
        {
            travel.MoveNow(machine.PlaySpot);
            Physics.SyncTransforms();
        }

        Vector3 Ball
        {
            get
            {
                var sphere = machine.Lever.GetComponentInChildren<SphereCollider>(true);
                return sphere.transform.TransformPoint(sphere.center);
            }
        }

        [Test]
        public void PlayFromTheHallCentreWalksToTheMachineThenStopsOnTheRoomAndLeaves()
        {
            travel.MoveNow("hall");
            var start = machine.Angles.ToArray();
            Assert.IsTrue(machine.Play("ia"));
            Assert.IsTrue(travel.Busy, "first the trip to the machine");
            Assert.IsFalse(machine.Game.Busy);
            Run(2 * NodeTravel.FadeSeconds + 0.1f);
            Assert.Less(Horizontal(machine.PlaySpot.position, pc.transform.position), 0.02f);
            Assert.IsTrue(machine.Game.Busy, "the game starts after the trip and is not cancelled by it");

            Run(2.4f);
            var faces = machine.Faces;
            for (int i = 0; i < 3; i++)
            {
                Assert.AreEqual("ia", faces[machine.ShownFace(i)].Id, $"reel {i}");
                var face = ReelSpin.FaceAngle(machine.ShownFace(i), faces.Count);
                Assert.Less(Mathf.Abs(Mathf.DeltaAngle(machine.Angles[i], face)), 1f, $"reel {i} centred");
                Assert.GreaterOrEqual(machine.Angles[i] - start[i], 720f, $"reel {i} turned twice");
            }
            Assert.AreEqual("IA ! Départ dans 3", machine.Message.text);

            Run(3.05f);
            Assert.IsFalse(machine.Game.Busy);
            Assert.IsTrue(travel.Busy, "heading to the room");
            Run(2 * NodeTravel.FadeSeconds + 0.1f);
            Assert.AreEqual(content.GetRoom("ia").EntryNode, travel.CurrentNode);
            Assert.AreEqual(SlotGame.Rest, machine.Message.text);
        }

        [Test]
        public void PlayRefusesHallUnknownRoomsAndBusyMoments()
        {
            StandAtPlaySpot();
            Assert.IsFalse(machine.Play("hall"));
            Assert.IsFalse(machine.Play("nope"));
            Assert.IsTrue(machine.Play("ia"));
            Assert.IsFalse(machine.Play("ia"), "a game is running");
        }

        [Test]
        public void PlayIsRefusedWhileAnotherTripRuns()
        {
            Assert.IsTrue(travel.GoTo("energie-entree"));
            Assert.IsFalse(machine.Play("ia"));
            Assert.IsFalse(machine.Game.Busy);
        }

        [Test]
        public void PlayIsRefusedDuringItsOwnApproach()
        {
            travel.MoveNow("hall");
            Assert.IsTrue(machine.Play("ia"));
            Assert.IsFalse(machine.Play("sport"));
            Assert.IsFalse(machine.Pull());
        }

        [Test]
        public void PullingAnimatesTheLeverAndLocksItDuringTheGame()
        {
            StandAtPlaySpot();
            var rest = Ball;
            Assert.IsTrue(machine.Pull());
            Assert.IsFalse(machine.Pull());
            Run(LeverMotion.DownSeconds);
            Assert.AreEqual(1f, machine.LeverTravel, 0.05f);
            var down = Ball;
            Assert.Less(down.y, rest.y, "the ball goes down");
            Assert.Greater(Vector3.Dot(down - rest, machine.Facing), 0f, "towards the room");
            Run(LeverMotion.BackSeconds);
            Assert.AreEqual(0f, machine.LeverTravel, 0.02f);
            Assert.IsFalse(machine.LeverGrab.enabled);
            Assert.IsFalse(machine.Hint.activeSelf);
            Run(2.4f + 3.05f);
            Assert.IsFalse(machine.Game.Busy);
            Assert.IsTrue(machine.LeverGrab.enabled);
        }

        [Test]
        public void WalkingAwayCancelsAndTheNextSpinStartsWhereTheDrumsStopped()
        {
            StandAtPlaySpot();
            Assert.IsTrue(machine.Play("sport"));
            Run(2.5f);
            var shown = machine.ShownFace(0);
            var away = pc.transform.position + machine.Facing * 3.1f;
            pc.Teleport(new Pose(away, pc.transform.rotation));
            Run(Dt);
            Assert.IsFalse(machine.Game.Busy);
            Assert.AreEqual(SlotGame.Rest, machine.Message.text);
            Assert.AreEqual(shown, machine.ShownFace(0), "the drums keep the room");
            Run(2f);
            Assert.IsFalse(travel.Busy, "no trip");

            StandAtPlaySpot();
            var before = machine.Angles.ToArray();
            Assert.IsTrue(machine.Pull());
            machine.Tick(0.001f);
            for (int i = 0; i < 3; i++)
                Assert.Less(machine.Angles[i] - before[i], 5f, $"reel {i} jumped instead of starting from where it stopped");
        }

        [Test]
        public void AimingAtTheLeverShowsTheHintAndHoldsTheExhibits()
        {
            StandAtPlaySpot();
            pc.Teleport(new Pose(pc.transform.position, Quaternion.LookRotation(Flat(Ball - pc.Eye.transform.position))));
            pc.Eye.transform.LookAt(Ball);
            Physics.SyncTransforms();
            machine.Tick(Dt);
            Assert.IsTrue(machine.Aimed);
            Assert.IsTrue(machine.Hint.activeSelf);
            Assert.AreEqual(SlotMachine.HintText, machine.Hint.GetComponentInChildren<TMPro.TMP_Text>().text);
            Assert.IsTrue(machine.Exhibits.Suspended, "the press that pulls must not open a sheet");

            pc.Frozen = true;   // the plan is open
            machine.Tick(Dt);
            Assert.IsFalse(machine.Hint.activeSelf);
            Assert.IsFalse(machine.Pull());
            pc.Frozen = false;
        }

        [Test]
        public void AimingNearTheLeverIsEnough()
        {
            StandAtPlaySpot();
            pc.Teleport(new Pose(pc.transform.position, Quaternion.LookRotation(Flat(Ball - pc.Eye.transform.position))));
            pc.Eye.transform.LookAt(Ball);
            pc.Eye.transform.Rotate(Vector3.up, 6f, Space.World);   // a little beside the ball
            Physics.SyncTransforms();
            machine.Tick(Dt);
            Assert.IsTrue(machine.Aimed);

            pc.Eye.transform.Rotate(Vector3.up, 30f, Space.World);
            machine.Tick(Dt);
            Assert.IsFalse(machine.Aimed);
        }

        [Test]
        public void ThePcPlayerHasACrosshair()
        {
            Assert.IsNotNull(pc.Crosshair);
            Assert.IsTrue(pc.Crosshair.transform.IsChildOf(pc.transform));
            Assert.AreEqual(RenderMode.ScreenSpaceOverlay, pc.Crosshair.GetComponent<Canvas>().renderMode);
            Assert.IsNotNull(pc.Crosshair.GetComponentInChildren<UnityEngine.UI.Image>(true));
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z).normalized;

        [Test]
        public void ReleasingTheLeverPlaysOnlyPastSixtyPercent()
        {
            StandAtPlaySpot();
            machine.ReleaseLever(0.59f);
            Assert.IsFalse(machine.Game.Busy);
            Run(LeverMotion.BackSeconds);
            Assert.AreEqual(0f, machine.LeverTravel, 0.02f, "springs back");
            machine.ReleaseLever(0.61f);
            Assert.IsTrue(machine.Game.Busy);
        }
    }
}
