using System.IO;
using System.Linq;
using Museum.Data;
using Museum.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Museum.Editor
{
    /// <summary>
    /// Menu Museum/Capture views: renders the built scene from 1.6 m above every node, towards
    /// the top of the plan and towards the node's first exhibit, into game/Captures/.
    /// Needs a graphics device: do not run it with -nographics.
    /// </summary>
    public static class ViewCapture
    {
        const int Width = 1280, Height = 720;
        const float Eye = 1.6f;

        [MenuItem("Museum/Capture views")]
        public static void CaptureAll()
        {
            EditorSceneManager.OpenScene(SceneBuilder.ScenePath, OpenSceneMode.Single);
            var content = MuseumLoader.LoadFromResources();
            var exhibits = Object.FindObjectsByType<ExhibitAnchor>(FindObjectsSortMode.None)
                .ToDictionary(a => a.ItemId, a => a.transform.position);
            var folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Captures"));
            Directory.CreateDirectory(folder);

            var camera = new GameObject("CaptureCamera").AddComponent<Camera>();
            camera.fieldOfView = 70;
            camera.nearClipPlane = 0.05f;
            var target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
            var count = 0;
            try
            {
                foreach (var node in Object.FindObjectsByType<NodeAnchor>(FindObjectsSortMode.None))
                {
                    var eye = node.transform.position + Vector3.up * Eye;
                    Shoot(camera, target, eye, Coordinates.YawDirection(0), Path.Combine(folder, $"{node.NodeId}.png"));
                    count++;
                    var first = content.GetNode(node.NodeId)?.Markers.FirstOrDefault();
                    if (first != null && exhibits.TryGetValue(first.Item, out var exhibit))
                    {
                        Shoot(camera, target, eye, exhibit + Vector3.up * 0.4f - eye,
                              Path.Combine(folder, $"{node.NodeId}--{first.Item}.png"));
                        count++;
                    }
                }
            }
            finally
            {
                Object.DestroyImmediate(camera.gameObject);
                target.Release();
            }
            Debug.Log($"[museum] {count} views captured in {folder}");
        }

        static void Shoot(Camera camera, RenderTexture target, Vector3 eye, Vector3 direction, string file)
        {
            camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(direction, Vector3.up));
            var request = new RenderPipeline.StandardRequest { destination = target };
            if (RenderPipeline.SupportsRenderRequest(camera, request))
                RenderPipeline.SubmitRenderRequest(camera, request);
            else
            {
                camera.targetTexture = target;
                camera.Render();
                camera.targetTexture = null;
            }

            var previous = RenderTexture.active;
            RenderTexture.active = target;
            var image = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            image.Apply();
            RenderTexture.active = previous;
            File.WriteAllBytes(file, image.EncodeToPNG());
            Object.DestroyImmediate(image);
        }
    }
}
