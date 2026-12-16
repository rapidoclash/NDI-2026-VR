using System.Linq;
using Museum.Data;
using Museum.Editor;
using Museum.Player;
using Museum.Slot;
using Museum.World;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Museum.Tests
{
    /// <summary>The slot machine of the scene saved by Museum/Build scene.</summary>
    public class SlotSceneTests
    {
        SlotMachine machine;

        static T[] All<T>() where T : Object => Object.FindObjectsByType<T>(FindObjectsInactive.Include);
        static Transform Named(string name) => All<Transform>().Single(t => t.name == name);

        /// <summary>Right of a player facing the machine.</summary>
        Vector3 ViewerRight => Vector3.Cross(Vector3.up, -machine.Facing);

        /// <summary>Hall colliders, the lever's excepted.</summary>
        int HallMask => ~(1 << LayerMask.NameToLayer(SlotMachine.LeverLayer));

        [SetUp]
        public void Open()
        {
            EditorSceneManager.OpenScene(SceneBuilder.ScenePath, OpenSceneMode.Single);
            machine = All<SlotMachine>().Single();
            Physics.SyncTransforms();
        }

        [Test]
        public void TheHallHasOneMachineWiredToItsAnchors()
        {
            var hall = All<RoomGeometry>().Single(r => r.RoomId == "hall");
            Assert.IsTrue(machine.transform.IsChildOf(hall.transform));
            Assert.AreEqual("slot_lever", machine.Lever.name);
            Assert.AreEqual(Named("slot"), machine.Slot);
            Assert.AreEqual(Named("slot:lever"), machine.LeverAnchor);
            Assert.AreEqual(3, machine.Reels.Length);
            for (int i = 0; i < 3; i++)
                Assert.Less(Vector3.Distance(Named($"slot:reel-{i}").position, machine.Reels[i].position), 0.001f, $"reel {i}");
            var along = machine.Reels.Select(r => Vector3.Dot(r.position, ViewerRight)).ToArray();
            Assert.That(along[0] < along[1] && along[1] < along[2], "reels left to right for a player facing the machine");
            Assert.IsNotNull(machine.Travel);
            Assert.IsNotNull(machine.Pc);
            Assert.IsNotNull(machine.Exhibits);
            Assert.Greater(Vector3.Dot(machine.Facing, machine.Slot.position - machine.Reels[1].position), 0f,
                "the machine faces the room, away from its reels");
        }

        [Test]
        public void TheDrumsCarryTheThemedRoomsInDataOrder()
        {
            machine.Build();
            var themed = ReelFaces.Themed(MuseumLoader.LoadFromResources());
            Assert.AreEqual(12, machine.Faces.Count);
            for (int k = 0; k < 12; k++) Assert.AreEqual(themed[k % 6].Id, machine.Faces[k].Id);
            for (int i = 0; i < 3; i++)
            {
                var reel = machine.Reels[i];
                var renderer = reel.GetComponent<MeshRenderer>();
                Assert.IsNotNull(reel.GetComponent<MeshFilter>().sharedMesh, $"reel {i} mesh");
                Assert.IsNotNull(renderer.sharedMaterial.mainTexture, $"reel {i} strip texture");
                Assert.AreEqual(UnityEngine.Rendering.LightProbeUsage.BlendProbes, renderer.lightProbeUsage);
                var labels = reel.GetComponentsInChildren<TextMeshPro>(true);
                Assert.AreEqual(12, labels.Length, $"reel {i} labels");
                Assert.AreEqual(0, machine.ShownFace(i));
                for (int k = 0; k < 12; k++)
                {
                    var label = labels[k];
                    Assert.AreEqual(machine.Faces[k].Name, label.text);
                    Assert.IsTrue(label.font.HasCharacters(label.text), $"glyphs of {label.text}");
                    label.ForceMeshUpdate();
                    var size = label.textBounds.size;
                    var faceHeight = 2f * DrumMesh.Radius * Mathf.Sin(Mathf.PI / 12);
                    Assert.LessOrEqual(size.x, DrumMesh.Width, $"{label.text} wider than its face");
                    Assert.LessOrEqual(size.y, faceHeight, $"{label.text} taller than its face");
                    Assert.Greater(size.y, 0.015f, $"{label.text} too small to read");
                    Assert.AreEqual(labels[0].fontSize, label.fontSize, 1e-4f, $"{label.text}: every name at the same size");
                }
            }
        }

        [Test]
        public void TheDrumsSitInsideTheirRecesses()
        {
            machine.Build();
            Physics.SyncTransforms();
            for (int i = 0; i < 3; i++)
            {
                var bounds = machine.Reels[i].GetComponent<MeshRenderer>().bounds;
                var hits = Physics.OverlapBox(bounds.center, bounds.extents - Vector3.one * 0.002f, Quaternion.identity, HallMask);
                CollectionAssert.IsEmpty(hits.Select(h => h.name), $"reel {i} overlaps the cabinet");
                var front = Vector3.Dot(bounds.center + Vector3.Scale(bounds.extents, Abs(machine.Facing)), machine.Facing);
                Assert.Less(front, Vector3.Dot(machine.Reels[i].position, machine.Facing) + 0.16f, $"reel {i} sticks out of its window");
            }
        }

        static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));

        [Test]
        public void TheLeverMovesAndIsGrabbable()
        {
            var lever = machine.Lever;
            foreach (var t in lever.GetComponentsInChildren<Transform>(true))
            {
                Assert.IsNull(t.GetComponent<MeshCollider>(), $"{t.name} has a mesh collider");
                Assert.AreEqual((StaticEditorFlags)0, GameObjectUtility.GetStaticEditorFlags(t.gameObject), $"{t.name} is static");
                Assert.AreEqual(LayerMask.NameToLayer(SlotMachine.LeverLayer), t.gameObject.layer, $"{t.name} layer");
            }
            foreach (var r in lever.GetComponentsInChildren<Renderer>(true))
                Assert.AreEqual(UnityEngine.Rendering.LightProbeUsage.BlendProbes, r.lightProbeUsage, r.name);
            Assert.IsNotNull(lever.GetComponent<XRSimpleInteractable>());
            Assert.IsNotNull(lever.GetComponentInChildren<SphereCollider>(true));
            Assert.IsNotNull(lever.GetComponentInChildren<CapsuleCollider>(true));
            Assert.IsNotNull(machine.LeverGrab);
            var leverLayer = LayerMask.NameToLayer(SlotMachine.LeverLayer);
            Assert.IsTrue(Physics.GetIgnoreLayerCollision(leverLayer, 0), "the lever must not block the players");
        }

        [Test]
        public void LightProbesSurroundTheMachine()
        {
            var group = Named("SlotProbes").GetComponent<LightProbeGroup>();
            Assert.AreEqual(18, group.probePositions.Length);
            foreach (var local in group.probePositions)
            {
                var p = group.transform.TransformPoint(local);
                Assert.Less(Vector3.Distance(p, machine.Slot.position), 2.2f, "probes stay around the machine");
                Assert.IsFalse(Physics.CheckSphere(p, 0.02f), $"probe {p} inside a collider");
            }
        }

        [Test]
        public void ThePlaySpotIsFreeBesideTheLeverAndFacesTheReels()
        {
            var spot = machine.PlaySpot;
            var bottom = spot.position + Vector3.up * (PcPlayer.Radius + 0.05f);
            var top = spot.position + Vector3.up * (PcPlayer.Height - PcPlayer.Radius);
            Assert.IsFalse(Physics.CheckCapsule(bottom, top, PcPlayer.Radius, HallMask), "the play spot is blocked");
            var ball = machine.Lever.GetComponentInChildren<SphereCollider>(true).bounds.center;
            Assert.Less(Vector2.Distance(new Vector2(ball.x, ball.z), new Vector2(spot.position.x, spot.position.z)), 1.2f);
            var toReel = machine.Reels[1].position - spot.position;
            toReel.y = 0;
            Assert.Less(Vector3.Angle(toReel, spot.forward), 1f);
        }

        [Test]
        public void TheMessageInvitesToPlayAndFitsTheMachine()
        {
            Assert.AreEqual(SlotGame.Rest, machine.Message.text);
            machine.Message.ForceMeshUpdate();
            Assert.LessOrEqual(machine.Message.textBounds.size.x, 0.62f);
            Assert.IsTrue(machine.Message.font.HasCharacters("Ça tourne… Départ dans 3 !"));
        }
    }
}
