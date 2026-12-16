using System.Linq;
using Museum.Data;
using Museum.Editor;
using Museum.Player;
using Museum.Sheets;
using Museum.Slot;
using Museum.World;
using NUnit.Framework;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Comfort;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Casters;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;

namespace Museum.Tests
{
    /// <summary>XR rig, player mode, lighting and quality levels of the built scene (run Museum/Build scene first).</summary>
    public class XrTests
    {
        MuseumContent content;

        [OneTimeSetUp]
        public void OpenScene()
        {
            content = MuseumLoader.LoadFromResources();
            EditorSceneManager.OpenScene(SceneBuilder.ScenePath, OpenSceneMode.Single);
        }

        static T[] All<T>() where T : Object =>
            Object.FindObjectsByType<T>(FindObjectsInactive.Include);

        [Test]
        public void EveryFloorIsATeleportArea()
        {
            var floors = All<MeshFilter>().Where(f => f.name.EndsWith("_sol")).ToArray();
            Assert.IsNotEmpty(floors);
            foreach (var f in floors)
            {
                var area = f.GetComponent<TeleportationArea>();
                Assert.IsNotNull(area, f.name);
                Assert.AreEqual(SceneBuilder.TeleportInteractionLayer, area.interactionLayers.value, f.name);
            }
            Assert.IsFalse(All<TeleportationArea>().Any(a => !a.name.EndsWith("_sol")));
        }

        [Test]
        public void NoScreenSpaceAmbientOcclusion()
        {
            // The URP template's SSAO (blue noise, 30 cm radius) painted a grainy dark halo around every desk and
            // plinth on PC; the lightmaps already carry the room's shading.
            foreach (var path in new[] { "Assets/Settings/PC_Renderer.asset", "Assets/Settings/Mobile_Renderer.asset" })
                foreach (var feature in AssetDatabase.LoadAllAssetsAtPath(path)
                             .Where(o => o != null && o.GetType().Name == "ScreenSpaceAmbientOcclusion"))
                    Assert.IsFalse(new SerializedObject(feature).FindProperty("m_Active").boolValue, path + ": SSAO is on");
        }

        [Test]
        public void SmoothMoveDarkensTheEdgesOfTheView()
        {
            var rig = All<XROrigin>().Single();
            var vignette = rig.GetComponentsInChildren<TunnelingVignetteController>(true).Single();
            Assert.AreEqual(rig.Camera.transform, vignette.transform.parent, "the vignette follows the head");
            var move = rig.GetComponentsInChildren<ContinuousMoveProvider>(true).Single();
            var provider = vignette.locomotionVignetteProviders.Single();
            Assert.AreEqual(move, provider.locomotionProvider);
            Assert.IsTrue(provider.enabled);
        }

        [Test]
        public void TeleportRaysSeeTheFloor()
        {
            // The starter rig's teleport rays only cast on some physics layers: the floors must be on one of them.
            var rays = All<XRRayInteractor>()
                .Where(r => (r.interactionLayers.value & SceneBuilder.TeleportInteractionLayer) != 0).ToArray();
            Assert.AreEqual(2, rays.Length, "one teleport ray per hand");
            var start = All<NodeAnchor>().Single(n => n.NodeId == content.Meta.StartNode).transform.position;
            Physics.SyncTransforms();
            foreach (var ray in rays)
            {
                Assert.IsTrue(Physics.Raycast(start + Vector3.up * 1.5f, Vector3.down, out var hit, 5f,
                    ray.raycastMask, QueryTriggerInteraction.Ignore), ray.name + ": no hit below the start node");
                Assert.IsNotNull(hit.collider.GetComponent<TeleportationArea>(), ray.name + " hits " + hit.collider.name);
            }
        }

        [Test]
        public void BothHandsReachTheSlotLever()
        {
            // The starter hands only cast on some physics layers: the lever has its own layer.
            var lever = All<SlotMachine>().Single().Lever;
            var colliders = lever.GetComponentsInChildren<Collider>(true);
            Assert.IsNotEmpty(colliders);
            var hands = All<NearFarInteractor>();
            Assert.AreEqual(2, hands.Length, "one near-far interactor per hand");
            foreach (var hand in hands)
            {
                var near = hand.GetComponentInChildren<SphereInteractionCaster>(true);
                var far = hand.GetComponentInChildren<CurveInteractionCaster>(true);
                foreach (var c in colliders)
                {
                    Assert.AreNotEqual(0, near.physicsLayerMask.value & (1 << c.gameObject.layer), hand.name + " grip: " + c.name);
                    Assert.AreNotEqual(0, far.raycastMask.value & (1 << c.gameObject.layer), hand.name + " ray: " + c.name);
                }
            }
        }

        [Test]
        public void XrRigStartsOnTheStartNode()
        {
            var rig = All<XROrigin>().Single();
            var start = All<NodeAnchor>().Single(n => n.NodeId == content.Meta.StartNode);
            Assert.Less(Vector3.Distance(start.transform.position, rig.transform.position), 0.01f);
            Assert.IsNotNull(rig.GetComponent<LocomotionSettings>());
        }

        [Test]
        public void BothPlayersWaitForThePlayerMode()
        {
            var mode = All<PlayerMode>().Single();
            Assert.AreEqual(All<PcPlayer>().Single(), mode.Pc);
            Assert.AreEqual(All<XROrigin>().Single().gameObject, mode.Xr);
            Assert.IsFalse(mode.Pc.gameObject.activeSelf);
            Assert.IsFalse(mode.Xr.activeSelf);
            Assert.AreEqual(All<ExhibitInteractor>().Single(), mode.Exhibits);
            Assert.IsNotNull(mode.XrPointer);
            Assert.IsNotNull(mode.XrSheetHand);
            // Points along the visible ray of the right hand, not along the grip.
            var right = mode.XrPointer.GetComponentInParent<UnityEngine.XR.Interaction.Toolkit.Samples.StarterAssets.ControllerInputActionManager>(true);
            Assert.AreEqual("Right Controller", right.name);
            UnityEngine.XR.Interaction.Toolkit.Interactors.IXRRayProvider ray =
                right.GetComponentInChildren<UnityEngine.XR.Interaction.Toolkit.Interactors.NearFarInteractor>(true);
            Assert.AreSame(ray.GetOrCreateRayOrigin(), mode.XrPointer);
            Assert.AreNotSame(mode.XrPointer, mode.XrSheetHand);
            Assert.IsNotNull(mode.XrActivate);
        }

        [Test]
        public void RoomLightsAreBaked()
        {
            var lights = All<Light>();
            Assert.IsNotEmpty(lights);
            foreach (var l in lights) Assert.AreEqual(LightmapBakeType.Baked, l.lightmapBakeType, l.name);
        }

        [Test]
        public void SceneHasLightmaps()
        {
            Assert.IsNotEmpty(LightmapSettings.lightmaps);
        }

        [Test]
        public void SmoothLocomotionIsOffByDefault()
        {
            PlayerPrefs.DeleteKey(LocomotionSettings.SmoothKey);
            Assert.IsFalse(LocomotionSettings.Smooth);
            LocomotionSettings.Smooth = true;
            Assert.AreEqual(1, PlayerPrefs.GetInt(LocomotionSettings.SmoothKey));
            PlayerPrefs.DeleteKey(LocomotionSettings.SmoothKey);
        }

        [Test]
        public void LocomotionHintSitsAboveTheLeftController()
        {
            var locomotion = All<LocomotionSettings>().Single();
            var mode = All<PlayerMode>().Single();
            Assert.IsNotNull(locomotion.Hint);
            Assert.AreSame(mode.XrSheetHand, locomotion.Hint.transform.parent);
            Assert.AreEqual("Left Controller", locomotion.Hint.transform.parent.name);
            Assert.AreSame(mode.XrEye.transform, locomotion.Head);
            Assert.IsFalse(locomotion.Hint.gameObject.activeSelf, "shown only at start and after a switch");
            Assert.IsNotNull(locomotion.Hint.font);
        }

        [Test]
        public void LocomotionHintNamesTheModeAndTheButton()
        {
            var teleport = LocomotionSettings.HintText(false);
            var smooth = LocomotionSettings.HintText(true);
            StringAssert.StartsWith("Déplacement par téléportation", teleport);
            StringAssert.Contains("Bouton menu : passer au déplacement continu", teleport);
            StringAssert.StartsWith("Déplacement continu", smooth);
            StringAssert.Contains("Bouton menu : passer à la téléportation", smooth);
        }

        [Test]
        public void QualityLevelsArePcAndQuest()
        {
            CollectionAssert.AreEquivalent(new[] { XrSetup.PcQuality, XrSetup.QuestQuality }, QualitySettings.names);
        }

        [Test]
        public void PicturesAreCappedOnAndroid()
        {
            var guids = AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/Museum/Resources/Images" });
            Assert.IsNotEmpty(guids);
            foreach (var guid in guids)
            {
                var importer = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid));
                var android = importer.GetPlatformTextureSettings("Android");
                Assert.IsTrue(android.overridden, importer.assetPath);
                Assert.LessOrEqual(android.maxTextureSize, XrSetup.QuestTextureSize, importer.assetPath);
            }
        }
    }
}
