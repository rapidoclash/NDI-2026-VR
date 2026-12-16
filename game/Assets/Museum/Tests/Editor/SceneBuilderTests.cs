using System.Linq;
using Museum.Data;
using Museum.Editor;
using Museum.World;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Museum.Tests
{
    /// <summary>Checks the scene saved by Museum/Build scene (run it first).</summary>
    public class SceneBuilderTests
    {
        MuseumContent content;
        AnchorsFile anchors;

        [OneTimeSetUp]
        public void OpenScene()
        {
            content = MuseumLoader.LoadFromResources();
            anchors = AnchorsFile.LoadFromAssets();
            EditorSceneManager.OpenScene(SceneBuilder.ScenePath, OpenSceneMode.Single);
        }

        static T[] All<T>() where T : Object =>
            Object.FindObjectsByType<T>(FindObjectsInactive.Include);

        [Test]
        public void OneExhibitAnchorPerItem()
        {
            var ids = All<ExhibitAnchor>().Select(a => a.ItemId).OrderBy(i => i).ToArray();
            var expected = content.Rooms.SelectMany(r => r.Items).Select(i => i.Id).OrderBy(i => i).ToArray();
            CollectionAssert.AreEqual(expected, ids);
        }

        [Test]
        public void OneNodeAnchorPerNode()
        {
            var ids = All<NodeAnchor>().Select(a => a.NodeId).OrderBy(i => i).ToArray();
            var expected = content.Rooms.SelectMany(r => r.Nodes).Select(n => n.Id).OrderBy(i => i).ToArray();
            CollectionAssert.AreEqual(expected, ids);
        }

        [Test]
        public void OneSlotAnchor()
        {
            Assert.AreEqual(1, GameObject.FindGameObjectsWithTag(SceneBuilder.SlotTag).Length);
        }

        [Test]
        public void AnchorsSitWhereTheExportPutThem()
        {
            var placed = All<ExhibitAnchor>().ToDictionary(a => a.ItemId, a => a.transform.position);
            foreach (var room in anchors.Rooms.Values)
            foreach (var a in room.Anchors.Where(a => a.Kind == "item"))
                Assert.Less(Vector3.Distance(Coordinates.FromBlender(a.Position), placed[a.Id]), 0.001f, a.Id);
        }

        [Test]
        public void EveryRoomMeshHasACollider()
        {
            var missing = All<MeshFilter>()
                .Where(f => f.GetComponentInParent<RoomGeometry>() != null)
                .Where(f => f.GetComponentInParent<ExhibitAnchor>() == null)   // pictures added by the builder
                .Where(f => f.gameObject.layer != LayerMask.NameToLayer(Museum.Slot.SlotMachine.LeverLayer))   // the lever moves
                .Where(f => f.GetComponent<MeshCollider>() == null)
                .Select(f => f.name).ToArray();
            CollectionAssert.IsEmpty(missing);
        }

        [Test]
        public void EveryTextIsSetInPlexWithoutAHardOutline()
        {
            // The museum's type (docs/superpowers/specs/2026-12-16-game-ui-design.md): IBM Plex everywhere; words
            // over the scene get a soft shadow, never the white-on-black outline of a debug label.
            var texts = Object.FindObjectsByType<TMPro.TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            Assert.IsNotEmpty(texts);
            foreach (var t in texts)
            {
                StringAssert.StartsWith("IBM Plex", t.font.faceInfo.familyName, t.name);
                Assert.IsFalse(t.fontSharedMaterial.IsKeywordEnabled(TMPro.ShaderUtilities.Keyword_Outline), t.name + " has an outline");
            }
        }

        [Test]
        public void PlinthsAndDesksGetFinerLightmaps()
        {
            var furniture = All<MeshRenderer>().Where(r => SceneBuilder.IsFurniture(r.gameObject)).ToArray();
            var rooms = All<RoomGeometry>().Where(g => g.GetComponentsInChildren<MeshRenderer>(true).Any(r => r.name.EndsWith("_Socle_blanc")));
            Assert.AreEqual(All<RoomGeometry>().Length, rooms.Count(), "every room has its plinths mesh");
            foreach (var r in furniture)
                Assert.AreEqual(SceneBuilder.FurnitureLightmapScale, r.scaleInLightmap, r.name);
        }

        [Test]
        public void FloorsAreOnTheFloorLayer()
        {
            var floor = LayerMask.NameToLayer(SceneBuilder.FloorLayer);
            Assert.GreaterOrEqual(floor, 0);
            var floors = All<MeshFilter>().Where(f => f.name.EndsWith("_sol")).ToArray();
            Assert.AreEqual(content.Rooms.Count, floors.Length);
            Assert.IsTrue(floors.All(f => f.gameObject.layer == floor));
        }

        [Test]
        public void OneInteractorWithAHiddenSheet()
        {
            var interactors = All<Museum.Sheets.ExhibitInteractor>();
            Assert.AreEqual(1, interactors.Length);
            Assert.IsNotNull(interactors[0].Panel);
            Assert.IsFalse(interactors[0].Panel.gameObject.activeSelf);
            Assert.IsNotNull(interactors[0].Hint);
        }

        [Test]
        public void LightsAreBackToBlenderScale()
        {
            var lights = All<Light>();
            Assert.IsNotEmpty(lights);
            var tooStrong = lights.Where(l => l.intensity > 100f).Select(l => $"{l.name}: {l.intensity}").ToArray();
            CollectionAssert.IsEmpty(tooStrong);
        }

        [Test]
        public void PicturesHangOnlyOverItemsWithAnImage()
        {
            foreach (var anchor in All<ExhibitAnchor>())
            {
                var hasPicture = anchor.transform.Find(SceneBuilder.PictureName) != null;
                var item = content.GetItem(anchor.ItemId);
                Assert.AreEqual(item.Image != null, hasPicture, item.Id);
            }
        }
    }
}
