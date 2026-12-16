using System.Collections.Generic;
using System.Linq;
using Museum.Data;
using Museum.Slot;
using NUnit.Framework;
using UnityEngine;

namespace Museum.Tests
{
    public class ReelTests
    {
        static MuseumContent RealContent => MuseumLoader.LoadFromResources();

        static Room MakeRoom(string id, string name, string color, string kind = "theme")
        {
            return new Room
            {
                Id = id,
                Name = name,
                Color = color,
                Kind = kind,
                EntryNode = id + "-entree",
                Nodes = new List<Node>(),
                Items = new List<Item>()
            };
        }

        static MuseumContent FixtureContent(params Room[] rooms)
        {
            var meta = new Meta { Title = "T", Subtitle = "S", StartNode = rooms[0].EntryNode };
            return new MuseumContent(meta, rooms.ToList());
        }

        #region ReelFaces Tests

        [Test]
        public void Themed_OnRealData_ReturnsSixRoomsInDataOrderNoHall()
        {
            var themed = ReelFaces.Themed(RealContent);
            Assert.AreEqual(6, themed.Count);
            CollectionAssert.AreEqual(
                RealContent.Rooms.Where(r => r.Kind == "theme").Select(r => r.Id).ToList(),
                themed.Select(r => r.Id).ToList());
            Assert.IsFalse(themed.Any(r => r.Id == "hall"));
        }

        [Test]
        public void From_OnRealData_ReturnsTwelveFacesRepeated()
        {
            var faces = ReelFaces.From(RealContent);
            Assert.AreEqual(12, faces.Count);
            for (int k = 0; k < 6; k++)
                Assert.AreEqual(faces[k].Id, faces[k + 6].Id);
        }

        [Test]
        public void From_ThreeThemedRooms_ReturnsNineFaces()
        {
            var content = FixtureContent(
                MakeRoom("a", "A", "#111111"),
                MakeRoom("b", "B", "#222222"),
                MakeRoom("c", "C", "#333333"));
            var faces = ReelFaces.From(content);
            Assert.AreEqual(9, faces.Count);
            Assert.AreEqual(new[] { "a", "b", "c", "a", "b", "c", "a", "b", "c" }, faces.Select(f => f.Id).ToArray());
        }

        [Test]
        public void From_OneThemedRoom_ReturnsEightFaces()
        {
            var content = FixtureContent(MakeRoom("a", "A", "#111111"));
            var faces = ReelFaces.From(content);
            Assert.AreEqual(8, faces.Count);
            Assert.IsTrue(faces.All(f => f.Id == "a"));
        }

        [Test]
        public void From_NoThemedRoom_ThrowsMuseumDataException()
        {
            var content = FixtureContent(MakeRoom("hall", "Hall", "#000000", "hall"));
            var ex = Assert.Throws<MuseumDataException>(() => ReelFaces.From(content));
            StringAssert.Contains("no themed room for the slot machine", ex.Message);
        }

        #endregion

        #region ReelSpin Tests

        static IReadOnlyList<Room> Faces12 => ReelFaces.From(RealContent);

        [Test]
        public void Plan_From30ToIa_EndMinusStartAtLeast720()
        {
            var spin = ReelSpin.Plan(30f, Faces12, "ia", 1.4f);
            Assert.GreaterOrEqual(spin.End - spin.Start, 720f - 1e-3f);
        }

        [Test]
        public void Plan_From30ToIa_EndIsIaFace()
        {
            var spin = ReelSpin.Plan(30f, Faces12, "ia", 1.4f);
            int faceIdx = ReelSpin.FaceAt(spin.End, 12);
            Assert.AreEqual("ia", Faces12[faceIdx].Id);
        }

        [Test]
        public void Plan_From30ToIa_EndMatchesFaceAngleWithinEpsilon()
        {
            var spin = ReelSpin.Plan(30f, Faces12, "ia", 1.4f);
            int faceIdx = ReelSpin.FaceAt(spin.End, 12);
            float faceAngle = ReelSpin.FaceAngle(faceIdx, 12);
            Assert.AreEqual(0f, Mathf.DeltaAngle(spin.End, faceAngle), 1e-3f);
        }

        [Test]
        public void AngleAt_Zero_ReturnsStart()
        {
            var spin = ReelSpin.Plan(30f, Faces12, "ia", 1.4f);
            Assert.AreEqual(spin.Start, spin.AngleAt(0f), 1e-3f);
        }

        [Test]
        public void AngleAt_Duration_ReturnsEnd()
        {
            var spin = ReelSpin.Plan(30f, Faces12, "ia", 1.4f);
            Assert.AreEqual(spin.End, spin.AngleAt(1.4f));
        }

        [Test]
        public void AngleAt_AfterDuration_ReturnsEnd()
        {
            var spin = ReelSpin.Plan(30f, Faces12, "ia", 1.4f);
            Assert.AreEqual(spin.End, spin.AngleAt(5f));
        }

        [Test]
        public void Plan_StartAlreadyOnIaFace_StillTurnsAtLeast720()
        {
            // Start at an IA face angle (face 2 for 12 faces = 60 degrees)
            float iaFaceAngle = ReelSpin.FaceAngle(2, 12);
            var spin = ReelSpin.Plan(iaFaceAngle, Faces12, "ia", 1.4f);
            Assert.GreaterOrEqual(spin.End - spin.Start, 720f - 1e-3f);
        }

        [Test]
        public void Plan_UnknownRoom_ThrowsArgumentException()
        {
            Assert.Throws<System.ArgumentException>(() => ReelSpin.Plan(0f, Faces12, "nope", 1.4f));
        }

        [Test]
        public void FaceAngle_FormulaCorrect()
        {
            for (int f = 0; f < 12; f++)
            {
                float expected = f * 30f;
                Assert.AreEqual(expected, ReelSpin.FaceAngle(f, 12), 1e-3f);
            }
        }

        [Test]
        public void FaceAt_ReturnsNearestFace()
        {
            Assert.AreEqual(0, ReelSpin.FaceAt(0f, 12));
            Assert.AreEqual(1, ReelSpin.FaceAt(20f, 12)); // closer to 30
            Assert.AreEqual(11, ReelSpin.FaceAt(340f, 12)); // closer to 330 than to 360
            Assert.AreEqual(0, ReelSpin.FaceAt(350f, 12)); // closer to 360
            Assert.AreEqual(0, ReelSpin.FaceAt(360f, 12));
        }

        #endregion

        #region DrumMesh Tests

        static Vector3 FaceNormal(int k, int faces) => Quaternion.AngleAxis(k * 360f / faces, Vector3.right) * Vector3.forward;

        /// <summary>Triangles of the mesh whose geometric normal (Unity's winding) is closest to <paramref name="direction"/>.</summary>
        static List<int[]> TrianglesFacing(Mesh mesh, Vector3 direction)
        {
            var v = mesh.vertices;
            var t = mesh.triangles;
            var result = new List<int[]>();
            for (int i = 0; i < t.Length; i += 3)
            {
                var n = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]).normalized;
                if (Vector3.Angle(n, direction) < 1f) result.Add(new[] { t[i], t[i + 1], t[i + 2] });
            }
            return result;
        }

        [Test]
        public void Build_12Faces_EachFaceTrianglesFaceItsNormal()
        {
            var mesh = DrumMesh.Build(12);
            for (int k = 0; k < 12; k++)
            {
                var tris = TrianglesFacing(mesh, FaceNormal(k, 12));
                Assert.AreEqual(2, tris.Count, $"face {k}: two triangles wound outwards along its normal");
                foreach (var tri in tris)
                foreach (var i in tri)
                    Assert.Less(Vector3.Angle(mesh.normals[i], FaceNormal(k, 12)), 1f, $"face {k}: vertex normal");
            }
        }

        [Test]
        public void Build_12Faces_CapsWoundOutwards()
        {
            var mesh = DrumMesh.Build(12);
            Assert.AreEqual(12, TrianglesFacing(mesh, Vector3.right).Count);
            Assert.AreEqual(12, TrianglesFacing(mesh, Vector3.left).Count);
        }

        [Test]
        public void Build_12Faces_EachFaceSamplesItsTexel()
        {
            var mesh = DrumMesh.Build(12);
            var uv = mesh.uv;
            for (int k = 0; k < 12; k++)
            foreach (var tri in TrianglesFacing(mesh, FaceNormal(k, 12)))
            foreach (var i in tri)
                Assert.AreEqual(k, Mathf.FloorToInt(uv[i].x * 13), $"face {k} samples texel {Mathf.FloorToInt(uv[i].x * 13)}");
            foreach (var tri in TrianglesFacing(mesh, Vector3.right))
            foreach (var i in tri)
                Assert.AreEqual(12, Mathf.FloorToInt(uv[i].x * 13), "caps sample the dark texel");
        }

        [Test]
        public void Build_12Faces_BoundsWidthAndExtent()
        {
            var mesh = DrumMesh.Build(12);
            var bounds = mesh.bounds;
            Assert.AreEqual(DrumMesh.Width, bounds.size.x, 1e-3f);
            Assert.LessOrEqual(bounds.size.y, DrumMesh.Radius * 2f + 1e-3f);
            Assert.LessOrEqual(bounds.size.z, DrumMesh.Radius * 2f + 1e-3f);
        }

        [Test]
        public void Build_TurnedToFace3_ShowsFace3ToTheWindow()
        {
            var mesh = DrumMesh.Build(12);
            var turn = Quaternion.AngleAxis(-ReelSpin.FaceAngle(3, 12), Vector3.right);
            var shown = TrianglesFacing(mesh, FaceNormal(3, 12));
            var n = turn * Vector3.Cross(mesh.vertices[shown[0][1]] - mesh.vertices[shown[0][0]],
                                         mesh.vertices[shown[0][2]] - mesh.vertices[shown[0][0]]).normalized;
            Assert.Less(Vector3.Angle(n, Vector3.forward), 1f);
            Assert.AreEqual(3, ReelSpin.FaceAt(ReelSpin.FaceAngle(3, 12), 12));
        }

        [Test]
        public void Build_TurningForward_MovesTheFrontSurfaceUp()
        {
            var front = new Vector3(0f, 0f, DrumMesh.Radius);   // point of the drum in the window
            var moved = Quaternion.AngleAxis(-5f, Vector3.right) * front;
            Assert.Greater(moved.y, front.y, "a growing angle moves the front surface up (top towards the back)");
        }

        [Test]
        public void Strip_12Faces_Width13ColorsMatchRooms()
        {
            var texture = DrumMesh.Strip(Faces12);
            Assert.AreEqual(13, texture.width);
            Assert.AreEqual(1, texture.height);

            var pixels = texture.GetPixels();
            for (int k = 0; k < 12; k++)
            {
                Color expected;
                ColorUtility.TryParseHtmlString(Faces12[k].Color, out expected);
                Assert.AreEqual(expected.r, pixels[k].r, 1e-3f, $"Texel {k} R");
                Assert.AreEqual(expected.g, pixels[k].g, 1e-3f, $"Texel {k} G");
                Assert.AreEqual(expected.b, pixels[k].b, 1e-3f, $"Texel {k} B");
            }
            // Last texel is dark cap colour
            Assert.AreEqual(0.05f, pixels[12].r, 2f / 255f, "dark cap texel");
        }

        #endregion
    }
}
