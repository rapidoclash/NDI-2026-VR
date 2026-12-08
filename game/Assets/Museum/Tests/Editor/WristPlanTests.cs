using System.Linq;
using Museum.Data;
using Museum.Editor;
using Museum.Plan;
using Museum.Player;
using Museum.World;
using NUnit.Framework;
using Unity.XR.CoreUtils;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.XR.Interaction.Toolkit.Samples.StarterAssets;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace Museum.Tests
{
    public class WristGestureTests
    {
        static readonly Vector3 Head = new Vector3(0, 1.6f, 0);
        static readonly Vector3 Wrist = new Vector3(0, 1.2f, 0.35f);

        /// <summary>A panel normal at <paramref name="degrees"/> from the direction to the head.</summary>
        static Vector3 NormalAt(float degrees)
        {
            var toHead = (Head - Wrist).normalized;
            var side = Vector3.Cross(toHead, Vector3.right).normalized;
            return Quaternion.AngleAxis(degrees, side) * toHead;
        }

        static bool Run(WristGesture g, float degrees, float seconds, float step = 0.02f)
        {
            var shown = g.Shown;
            for (var t = 0f; t < seconds - 1e-5f; t += step) shown = g.Update(NormalAt(degrees), Wrist, Head, step);
            return shown;
        }

        [Test]
        public void ABriefLookDoesNotShowThePlan() => Assert.IsFalse(Run(new WristGesture(), 0, 0.1f));

        [Test]
        public void HoldingTheWristTowardsTheFaceShowsIt() => Assert.IsTrue(Run(new WristGesture(), 0, 0.25f));

        [Test]
        public void ItStaysBetweenTheTwoAngles()
        {
            var g = new WristGesture();
            Run(g, 10, 0.3f);
            Assert.IsTrue(Run(g, 50, 0.5f));
        }

        [Test]
        public void ItHidesPastTheHideAngle()
        {
            var g = new WristGesture();
            Run(g, 10, 0.3f);
            Assert.IsFalse(g.Update(NormalAt(60), Wrist, Head, 0.02f));
        }

        [Test]
        public void FlickeringAroundTheShowAngleDoesNotShowIt()
        {
            var g = new WristGesture();
            var shown = false;
            for (var i = 0; i < 50; i++) shown |= g.Update(NormalAt(i % 2 == 0 ? 39 : 41), Wrist, Head, 0.02f);
            Assert.IsFalse(shown);
        }
    }

    /// <summary>The XR plan of the scene saved by Museum/Build scene (run it first).</summary>
    public class WristPlanTests
    {
        MuseumContent content;
        WristPlan wrist;

        static T[] All<T>() where T : Object => Object.FindObjectsByType<T>(FindObjectsInactive.Include);

        [SetUp]
        public void Open()
        {
            VisitedNodes.Clear();
            content = MuseumLoader.LoadFromResources();
            EditorSceneManager.OpenScene(SceneBuilder.ScenePath, OpenSceneMode.Single);
            wrist = All<WristPlan>().Single();
        }

        [TearDown]
        public void Clean() => VisitedNodes.Clear();

        [Test]
        public void ThePanelIsOnTheLeftControllerAndClickableByTheRay()
        {
            wrist.Build();
            var left = All<ControllerInputActionManager>().Single(c => c.name == "Left Controller");
            Assert.AreEqual(left.transform, wrist.LeftHand);
            Assert.IsTrue(wrist.Panel.transform.IsChildOf(left.transform));
            Assert.IsNotNull(wrist.Panel.GetComponentInParent<TrackedDeviceGraphicRaycaster>(true));
            Assert.AreEqual(WristPlan.WidthMetres, wrist.Panel.Root.rect.width * wrist.Panel.Root.lossyScale.x, 0.005f);
            Assert.IsFalse(wrist.Panel.gameObject.activeSelf);
        }

        [Test]
        public void TheEventSystemCanServeTheXrRay()
        {
            var system = All<EventSystem>().Single();
            Assert.IsNotNull(system.GetComponent<XRUIInputModule>());
        }

        [Test]
        public void TravelMovesTheXrRig()
        {
            var travel = All<NodeTravel>().Single();
            Assert.AreEqual(All<XROrigin>().Single(), travel.Xr);
            Assert.IsNotNull(travel.XrFade);
            Assert.AreEqual(travel, wrist.Travel);
            travel.Xr.gameObject.SetActive(true);
            try
            {
                travel.Init(content, new VisitedNodes(content));
                travel.MoveNow("espace-fond");
                var anchor = All<NodeAnchor>().Single(n => n.NodeId == "espace-fond").transform.position;
                var eye = travel.Xr.Camera.transform.position;
                Assert.Less(Vector2.Distance(new Vector2(anchor.x, anchor.z), new Vector2(eye.x, eye.z)), 0.01f);
            }
            finally
            {
                travel.Xr.gameObject.SetActive(false);
            }
        }

        [Test]
        public void TheRigCharacterControllerKeepsTheTeleport()
        {
            // Auto sync transforms is off: a CharacterController.Move right after the teleport must not
            // start from the old physics position and put the rig back.
            var travel = All<NodeTravel>().Single();
            var body = travel.Xr.GetComponent<CharacterController>();
            Assert.IsNotNull(body, "the starter rig has a CharacterController");
            travel.Xr.gameObject.SetActive(true);
            try
            {
                travel.Init(content, new VisitedNodes(content));
                travel.MoveNow("espace-fond");
                body.Move(new Vector3(0, -0.01f, 0));
                var anchor = All<NodeAnchor>().Single(n => n.NodeId == "espace-fond").transform.position;
                var eye = travel.Xr.Camera.transform.position;
                Assert.Less(Vector2.Distance(new Vector2(anchor.x, anchor.z), new Vector2(eye.x, eye.z)), 0.05f);
            }
            finally
            {
                travel.Xr.gameObject.SetActive(false);
            }
        }

        [Test]
        public void ShowingThePlanReplacesTheSheetAndSuspendsTheExhibits()
        {
            wrist.Build();
            var exhibits = wrist.Exhibits;
            exhibits.Build();
            exhibits.Open(All<ExhibitAnchor>().First().ItemId, Vector3.zero);
            wrist.SetShown(true);
            Assert.IsTrue(wrist.Panel.gameObject.activeSelf);
            Assert.IsNull(exhibits.Panel.ShownItemId);
            Assert.IsTrue(exhibits.Suspended);
            wrist.SetShown(false);
            Assert.IsFalse(wrist.Panel.gameObject.activeSelf);
            Assert.IsFalse(exhibits.Suspended);
        }
    }
}
