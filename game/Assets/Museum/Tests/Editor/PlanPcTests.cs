using System.Linq;
using Museum.Data;
using Museum.Editor;
using Museum.Player;
using Museum.Plan;
using Museum.Sheets;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;

namespace Museum.Tests
{
    /// <summary>The PC plan of the scene saved by Museum/Build scene (run it first).</summary>
    public class PlanPcTests
    {
        PlanToggle toggle;

        static T[] All<T>() where T : Object => Object.FindObjectsByType<T>(FindObjectsInactive.Include);

        [SetUp]
        public void Open()
        {
            VisitedNodes.Clear();
            EditorSceneManager.OpenScene(SceneBuilder.ScenePath, OpenSceneMode.Single);
            toggle = All<PlanToggle>().Single();
            toggle.Build();
        }

        [TearDown]
        public void Clean()
        {
            VisitedNodes.Clear();
            Cursor.lockState = CursorLockMode.None;
        }

        [Test]
        public void TheSceneHasOneEventSystemWithTheInputSystemModule()
        {
            var systems = All<EventSystem>();
            Assert.AreEqual(1, systems.Length);
            Assert.IsNotNull(systems[0].GetComponent<InputSystemUIInputModule>());
        }

        [Test]
        public void ThePlanKeyIsTheKeyPrintedM()
        {
            var actions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(SceneBuilder.InputActionsPath);
            var plan = actions.FindActionMap("Player", true).FindAction("Plan", true);
            Assert.AreEqual(new[] { "<Keyboard>/#(M)" }, plan.bindings.Select(b => b.path).ToArray());
            Assert.AreEqual(plan.id, toggle.PlanAction.action.id);
        }

        [Test]
        public void TheToggleIsWiredToThePcPlayer()
        {
            Assert.AreEqual(All<PcPlayer>().Single(), toggle.Pc);
            Assert.AreEqual(All<ExhibitInteractor>().Single(), toggle.Exhibits);
            Assert.AreEqual(All<NodeTravel>().Single(), toggle.Travel);
            Assert.AreEqual(All<PcPlayer>().Single(), toggle.Travel.Pc);
            Assert.IsNotNull(toggle.Travel.PcFade);
        }

        [Test]
        public void OpeningClosesTheSheetAndFreezesThePlayer()
        {
            var exhibits = toggle.Exhibits;
            exhibits.Build();
            var item = All<Museum.World.ExhibitAnchor>().First().ItemId;
            exhibits.Open(item, Vector3.zero);
            Assert.IsNotNull(exhibits.Panel.ShownItemId);

            toggle.Open();
            Assert.IsTrue(toggle.IsOpen);
            Assert.IsNull(exhibits.Panel.ShownItemId);
            Assert.IsTrue(exhibits.Suspended);
            Assert.IsTrue(toggle.Pc.Frozen);
            Assert.AreEqual(CursorLockMode.None, Cursor.lockState);
            Assert.IsTrue(toggle.Panel.gameObject.activeInHierarchy);
        }

        [Test]
        public void ExhibitsStaySuspendedWhileAnyOwnerHoldsThem()
        {
            var exhibits = toggle.Exhibits;
            object a = new object(), b = new object();
            exhibits.Suspend(a, true);
            exhibits.Suspend(b, true);
            exhibits.Suspend(a, false);
            Assert.IsTrue(exhibits.Suspended);
            exhibits.Suspend(b, false);
            Assert.IsFalse(exhibits.Suspended);
        }

        [Test]
        public void ClosingThePlanKeepsAnotherOwnersSuspension()
        {
            var other = new object();
            toggle.Exhibits.Suspend(other, true);
            toggle.Open();
            toggle.Close();
            Assert.IsTrue(toggle.Exhibits.Suspended, "the slot machine still holds the exhibits");
            toggle.Exhibits.Suspend(other, false);
        }

        [Test]
        public void ClosingGivesTheGameBack()
        {
            toggle.Open();
            toggle.Close();
            Assert.IsFalse(toggle.IsOpen);
            Assert.IsFalse(toggle.Exhibits.Suspended);
            Assert.IsFalse(toggle.Pc.Frozen);
            Assert.IsFalse(toggle.Panel.gameObject.activeInHierarchy);
        }

        [Test]
        public void ChoosingAPositionClosesThePlanAtTheEndOfTheFrameAndTravels()
        {
            toggle.Open();
            toggle.Panel.GetComponentsInChildren<PlanDotView>(true).Single(d => d.NodeId == "ia-entree")
                .GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
            Assert.IsTrue(toggle.Travel.Busy);
            Assert.IsTrue(toggle.Exhibits.Suspended, "the click must not reach the exhibits in the same frame");
            toggle.EndOfFrame();
            Assert.IsFalse(toggle.IsOpen);
            Assert.IsFalse(toggle.Exhibits.Suspended);
        }

        [TestCase(1920, 1080)]
        [TestCase(1280, 720)]
        [TestCase(960, 720)]
        [TestCase(2560, 1080)]
        [TestCase(1024, 768)]
        public void ThePlanFitsTheScreen(int width, int height)
        {
            var canvas = PlanToggle.CanvasSize(new Vector2(width, height));
            var scale = PlanToggle.ScaleFor(canvas, toggle.Panel.Root.sizeDelta);
            var size = toggle.Panel.Root.sizeDelta * scale;
            Assert.LessOrEqual(size.y, canvas.y * PlanToggle.HeightShare + 0.01f);
            Assert.LessOrEqual(size.x, canvas.x * PlanToggle.MaxWidthShare + 0.01f);
            Assert.Greater(size.y, canvas.y * 0.4f, "too small to read");
        }

        [Test]
        public void TheHintNamesTheKey()
        {
            Assert.AreEqual("M : plan", PlanToggle.HintText);
            var hint = toggle.Hint.GetComponentInChildren<TMP_Text>(true);
            Assert.AreEqual(PlanToggle.HintText, hint.text);
        }
    }
}
