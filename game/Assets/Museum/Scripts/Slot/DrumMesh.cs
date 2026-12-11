using System.Collections.Generic;
using Museum.Data;
using UnityEngine;

namespace Museum.Slot
{
    /// <summary>
    /// Builds the drum mesh and its texture atlas for the slot machine reels.
    /// </summary>
    public static class DrumMesh
    {
        /// <summary>Radius of the drum (distance from axis to face centre).</summary>
        public const float Radius = 0.15f;

        /// <summary>Width of the drum along its axis (local X).</summary>
        public const float Width = 0.15f;

        /// <summary>
        /// Builds a prism mesh with <paramref name="faces"/> flat sides around local X axis,
        /// plus two end caps. The drum is centred at the origin, width along X.
        /// Face k's outward normal is Quaternion.AngleAxis(k * 360/faces, Vector3.right) * Vector3.forward.
        /// </summary>
        public static Mesh Build(int faces)
        {
            var mesh = new Mesh { name = $"Drum_{faces}" };
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();

            float halfWidth = Width * 0.5f;
            float angleStep = 360f / faces;

            // Side faces
            for (int k = 0; k < faces; k++)
            {
                // Face k is centred on k * angleStep: its edges are half a step either side.
                float angle = (k - 0.5f) * angleStep;
                float nextAngle = (k + 0.5f) * angleStep;

                var n0 = Quaternion.AngleAxis(angle, Vector3.right) * Vector3.forward;
                var n1 = Quaternion.AngleAxis(nextAngle, Vector3.right) * Vector3.forward;

                var v0 = n0 * Radius;
                var v1 = n1 * Radius;

                int baseIndex = vertices.Count;

                // Front face (at -halfWidth)
                vertices.Add(new Vector3(-halfWidth, v0.y, v0.z));
                vertices.Add(new Vector3(-halfWidth, v1.y, v1.z));
                // Back face (at +halfWidth)
                vertices.Add(new Vector3(halfWidth, v1.y, v1.z));
                vertices.Add(new Vector3(halfWidth, v0.y, v0.z));

                var normal = Quaternion.AngleAxis(k * angleStep, Vector3.right) * Vector3.forward;
                for (int i = 0; i < 4; i++) normals.Add(normal);

                // UV: each face maps to centre of texel k (faces x 1 texture)
                float uCentre = (k + 0.5f) / (faces + 1);
                uvs.Add(new Vector2(uCentre, 0f));
                uvs.Add(new Vector2(uCentre, 0f));
                uvs.Add(new Vector2(uCentre, 1f));
                uvs.Add(new Vector2(uCentre, 1f));

                // Two triangles for the quad (CCW from outside)
                triangles.Add(baseIndex);
                triangles.Add(baseIndex + 1);
                triangles.Add(baseIndex + 2);
                triangles.Add(baseIndex);
                triangles.Add(baseIndex + 2);
                triangles.Add(baseIndex + 3);
            }

            // End caps (dark texel at index faces)
            // Front cap at -halfWidth (facing -X)
            int frontCapStart = vertices.Count;
            vertices.Add(new Vector3(-halfWidth, 0f, 0f)); // centre
            normals.Add(Vector3.left);
            uvs.Add(new Vector2((faces + 0.5f) / (faces + 1), 0.5f));

            for (int k = 0; k < faces; k++)
            {
                float angle = (k - 0.5f) * angleStep;
                var n = Quaternion.AngleAxis(angle, Vector3.right) * Vector3.forward;
                var v = n * Radius;
                vertices.Add(new Vector3(-halfWidth, v.y, v.z));
                normals.Add(Vector3.left);
                uvs.Add(new Vector2((faces + 0.5f) / (faces + 1), 0.5f));
            }
            // Triangles for front cap (fan, CCW from outside = clockwise when viewed from -X)
            for (int k = 0; k < faces; k++)
            {
                triangles.Add(frontCapStart);
                triangles.Add(frontCapStart + 1 + (k + 1) % faces);
                triangles.Add(frontCapStart + 1 + k);
            }

            // Back cap at +halfWidth (facing +X)
            int backCapStart = vertices.Count;
            vertices.Add(new Vector3(halfWidth, 0f, 0f)); // centre
            normals.Add(Vector3.right);
            uvs.Add(new Vector2((faces + 0.5f) / (faces + 1), 0.5f));

            for (int k = 0; k < faces; k++)
            {
                float angle = (k - 0.5f) * angleStep;
                var n = Quaternion.AngleAxis(angle, Vector3.right) * Vector3.forward;
                var v = n * Radius;
                vertices.Add(new Vector3(halfWidth, v.y, v.z));
                normals.Add(Vector3.right);
                uvs.Add(new Vector2((faces + 0.5f) / (faces + 1), 0.5f));
            }
            // Triangles for back cap (fan, CCW from outside)
            for (int k = 0; k < faces; k++)
            {
                triangles.Add(backCapStart);
                triangles.Add(backCapStart + 1 + k);
                triangles.Add(backCapStart + 1 + (k + 1) % faces);
            }

            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// Creates a texture atlas (faces x 1, plus one extra dark texel for caps).
        /// Each texel is the room's colour parsed from Room.Color. Point filtered, clamp mode.
        /// </summary>
        public static Texture2D Strip(IReadOnlyList<Room> faces)
        {
            int faceCount = faces.Count;
            int width = faceCount + 1; // +1 for the dark cap texel
            var texture = new Texture2D(width, 1, TextureFormat.RGBA32, false)
            {
                name = "DrumStrip",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };

            var colors = new Color[width];
            for (int k = 0; k < faceCount; k++)
            {
                ColorUtility.TryParseHtmlString(faces[k].Color, out colors[k]);
            }
            // Dark cap colour
            colors[faceCount] = new Color(0.05f, 0.05f, 0.05f, 1f);

            texture.SetPixels(colors);
            texture.Apply();
            return texture;
        }
    }
}
