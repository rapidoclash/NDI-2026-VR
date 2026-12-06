using System.Linq;
using Museum.Data;
using Museum.Editor;
using Museum.Player;
using Museum.World;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Museum.Tests
{
    /// <summary>Checks the PC player of the scene saved by Museum/Build scene (run it first).</summary>
    public class SpawnTests
    {
        MuseumContent content;

        [OneTimeSetUp]
        public void OpenScene()
        {
            content = MuseumLoader.LoadFromResources();
            EditorSceneManager.OpenScene(SceneBuilder.ScenePath, OpenSceneMode.Single);
        }

        static T[] All<T>() where T : Object =>
            Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None);

        NodeAnchor StartNode() => All<NodeAnchor>().Single(n => n.NodeId == content.Meta.StartNode);

        [Test]
        public void OnePcPlayer()
        {
            Assert.AreEqual(1, All<PcPlayer>().Length);
        }

        [Test]
        public void PlayerStartsOnTheStartNode()
        {
            var player = All<PcPlayer>().Single();
            Assert.Less(Vector3.Distance(StartNode().transform.position, player.transform.position), 0.01f);
        }

        [Test]
        public void PlayerFacesTheTopOfThePlan()
        {
            var player = All<PcPlayer>().Single();
            Assert.Less(Vector3.Angle(Coordinates.YawDirection(0), player.transform.forward), 0.5f);
        }

        [Test]
        public void SpawnIsTheAnchorWithYawZero()
        {
            var pose = Spawn.At(StartNode());
            Assert.AreEqual(StartNode().transform.position, pose.position);
            Assert.Less(Vector3.Angle(Coordinates.YawDirection(0), pose.rotation * Vector3.forward), 0.01f);
        }

        [Test]
        public void PlayerHasTheMainCameraAtEyeHeight()
        {
            var player = All<PcPlayer>().Single();
            var eye = player.GetComponentInChildren<Camera>(true);
            Assert.IsNotNull(eye);
            Assert.AreEqual("MainCamera", eye.tag);
            Assert.AreEqual(PcPlayer.EyeHeight, eye.transform.localPosition.y, 0.001f);
            var controller = player.GetComponent<CharacterController>();
            Assert.AreEqual(PcPlayer.Height, controller.height, 0.001f);
        }

        [Test]
        public void ExhibitsAreLookedAtThroughThePlayerCamera()
        {
            var player = All<PcPlayer>().Single();
            var interactor = All<Museum.Sheets.ExhibitInteractor>().Single();
            Assert.AreEqual(player.GetComponentInChildren<Camera>(true), interactor.Eye);
        }
    }
}
