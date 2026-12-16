using System.IO;
using System.Linq;
using Museum.Data;
using Museum.Plan;
using Museum.Sheets;
using Museum.Slot;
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
            var exhibits = Object.FindObjectsByType<ExhibitAnchor>()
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
                foreach (var node in Object.FindObjectsByType<NodeAnchor>())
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
                count += CaptureSheets(camera, target, content, Path.Combine(folder, "sheets"));
                count += CapturePlan(camera, target, content, folder);
                count += CaptureSlot(camera, target, folder);
            }
            finally
            {
                Object.DestroyImmediate(camera.gameObject);
                target.Release();
            }
            Debug.Log($"[museum] {count} views captured in {folder}");
        }

        /// <summary>The plan alone, as the PC shows it: player in Énergie, the first rooms visited.</summary>
        public static void CapturePlanOnly()
        {
            EditorSceneManager.OpenScene(SceneBuilder.ScenePath, OpenSceneMode.Single);
            var folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Captures"));
            Directory.CreateDirectory(folder);
            var camera = new GameObject("CaptureCamera").AddComponent<Camera>();
            var target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
            try { CapturePlan(camera, target, MuseumLoader.LoadFromResources(), folder); }
            finally
            {
                Object.DestroyImmediate(camera.gameObject);
                target.Release();
            }
        }

        static int CapturePlan(Camera camera, RenderTexture target, MuseumContent content, string folder)
        {
            var anchors = Object.FindObjectsByType<NodeAnchor>(FindObjectsInactive.Include);
            var fit = PlanFit.Solve(anchors.Select(a => (a.transform.position,
                new Vector2(content.GetNode(a.NodeId).Plan.X, content.GetNode(a.NodeId).Plan.Y))).ToList());
            var saved = PlayerPrefs.GetString(VisitedNodes.Key, null);
            VisitedNodes.Clear();
            var visited = new VisitedNodes(content);
            foreach (var id in new[] { "hall", "historique-entree", "historique-fond", "energie-entree", "energie-fond" }) visited.Add(id);
            var panel = PlanPanel.Create(PlanModel.From(content), SheetSetup.LoadFonts(), withTitle: true);
            var canvas = new GameObject("PlanCanvas", typeof(RectTransform), typeof(Canvas)).GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            panel.transform.SetParent(canvas.transform, false);
            var origin = new Vector3(0, 100, 0); // above the museum: nothing behind the panel
            canvas.transform.position = origin;
            canvas.transform.localScale = Vector3.one / 1000f;
            panel.Bind(fit, visited);
            var energie = anchors.Single(a => a.NodeId == "energie-fond").transform.position;
            panel.SetPlayer(energie, Coordinates.YawDirection(200), "energie-fond");
            panel.Hover("ia-entree");
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.2f, 0.2f, 0.2f);
            camera.fieldOfView = 60;
            var height = panel.Root.sizeDelta.y / 1000f;
            var distance = height / 0.8f / (2 * Mathf.Tan(30 * Mathf.Deg2Rad));
            var eye = origin - Vector3.forward * distance;
            Shoot(camera, target, eye, Vector3.forward, Path.Combine(folder, "plan.png"));
            Object.DestroyImmediate(canvas.gameObject);
            VisitedNodes.Clear();
            if (!string.IsNullOrEmpty(saved)) PlayerPrefs.SetString(VisitedNodes.Key, saved);
            return 1;
        }

        /// <summary>One view per exhibit with its sheet open, from 1.5 m in front of it.</summary>
        static int CaptureSheets(Camera camera, RenderTexture target, MuseumContent content, string folder)
        {
            Directory.CreateDirectory(folder);
            var panel = Object.FindAnyObjectByType<ExhibitInteractor>(FindObjectsInactive.Include).Panel;
            var count = 0;
            foreach (var anchor in Object.FindObjectsByType<ExhibitAnchor>())
            {
                var item = content.GetItem(anchor.ItemId);
                var eye = anchor.transform.position + anchor.Facing * 1.5f;
                eye.y = Eye;
                panel.PlaceBeside(anchor, eye);
                panel.Show(SheetModel.From(item, content.GetRoom(item.RoomId)));
                var middle = (anchor.transform.position + Vector3.up * 0.3f + panel.transform.position) / 2;
                Shoot(camera, target, eye, middle - eye, Path.Combine(folder, $"{item.Id}.png"));
                count++;
            }
            panel.Hide();
            return count;
        }

        /// <summary>
        /// Close-ups of the sheet seen square on, to judge its typography: one exhibit with a picture and one
        /// without (the big year), in Captures/sheets-close/.
        /// </summary>
        public static void CaptureSheetCloseUps()
        {
            EditorSceneManager.OpenScene(SceneBuilder.ScenePath, OpenSceneMode.Single);
            var folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Captures", "sheets-close"));
            Directory.CreateDirectory(folder);
            var camera = new GameObject("CaptureCamera").AddComponent<Camera>();
            camera.fieldOfView = 70;
            camera.nearClipPlane = 0.05f;
            var target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
            try
            {
                var content = MuseumLoader.LoadFromResources();
                var panel = Object.FindAnyObjectByType<ExhibitInteractor>(FindObjectsInactive.Include).Panel;
                var anchors = Object.FindObjectsByType<ExhibitAnchor>();
                var withPicture = anchors.First(a => content.GetItem(a.ItemId).Image != null);
                var withoutPicture = anchors.FirstOrDefault(a => content.GetItem(a.ItemId).Image == null);
                foreach (var anchor in new[] { withPicture, withoutPicture }.Where(a => a != null))
                {
                    var item = content.GetItem(anchor.ItemId);
                    var eye = anchor.transform.position + anchor.Facing * 1.5f;
                    eye.y = Eye;
                    panel.PlaceBeside(anchor, eye);
                    panel.Show(SheetModel.From(item, content.GetRoom(item.RoomId)));
                    var distance = SheetPanel.HeightMetres / 0.9f / (2 * Mathf.Tan(35 * Mathf.Deg2Rad));
                    var at = panel.transform.position - panel.transform.forward * distance;
                    Shoot(camera, target, at, panel.transform.forward, Path.Combine(folder, $"{item.Id}.png"));
                }
                panel.Hide();
            }
            finally
            {
                Object.DestroyImmediate(camera.gameObject);
                target.Release();
            }
        }

        /// <summary>Close on the first exhibit's reading desk, as a visitor leaning over it: Captures/desk-close.png.</summary>
        public static void CaptureDeskCloseUp()
        {
            EditorSceneManager.OpenScene(SceneBuilder.ScenePath, OpenSceneMode.Single);
            var folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Captures"));
            Directory.CreateDirectory(folder);
            var camera = new GameObject("CaptureCamera").AddComponent<Camera>();
            camera.fieldOfView = 70;
            camera.nearClipPlane = 0.05f;
            var target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
            try
            {
                var anchor = Object.FindObjectsByType<ExhibitAnchor>(FindObjectsSortMode.InstanceID)
                    .OrderBy(a => a.ItemId).First();
                var desk = anchor.transform.position;
                var eye = desk + anchor.Facing * 0.7f + Vector3.up * 0.45f;
                Shoot(camera, target, eye, desk - Vector3.up * 0.1f - eye, Path.Combine(folder, "desk-close.png"));
            }
            finally
            {
                Object.DestroyImmediate(camera.gameObject);
                target.Release();
            }
        }

        /// <summary>The slot machine alone: from where the player plays, and close on the reels.</summary>
        public static void CaptureSlotOnly()
        {
            EditorSceneManager.OpenScene(SceneBuilder.ScenePath, OpenSceneMode.Single);
            var folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Captures"));
            Directory.CreateDirectory(folder);
            var camera = new GameObject("CaptureCamera").AddComponent<Camera>();
            camera.fieldOfView = 70;
            camera.nearClipPlane = 0.05f;
            var target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
            try { CaptureSlot(camera, target, folder); }
            finally
            {
                Object.DestroyImmediate(camera.gameObject);
                target.Release();
            }
        }

        /// <summary>The hall's visit code sign, seen from the start node (as a player arriving), with an example code.</summary>
        public static void CaptureVisitCodeOnly()
        {
            EditorSceneManager.OpenScene(SceneBuilder.ScenePath, OpenSceneMode.Single);
            var folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Captures"));
            Directory.CreateDirectory(folder);
            var camera = new GameObject("CaptureCamera").AddComponent<Camera>();
            camera.fieldOfView = 70;
            camera.nearClipPlane = 0.05f;
            var target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
            try
            {
                var label = Object.FindObjectsByType<Museum.Live.VisitCodeLabel>(FindObjectsInactive.Include)
                    .Single(l => l.Kind == Museum.Live.VisitCodeLabel.Style.Panel);
                label.Refresh(true, "MUSE-K7HY-PCPW", "http://localhost:3000");
                label.Label.ForceMeshUpdate();
                var content = MuseumLoader.LoadFromResources();
                var start = Object.FindObjectsByType<NodeAnchor>(FindObjectsInactive.Include)
                    .Single(n => n.NodeId == content.Meta.StartNode);
                var eye = start.transform.position + Vector3.up * Eye;
                var sign = label.transform.position;
                Shoot(camera, target, eye, sign - eye, Path.Combine(folder, "visit-code.png"));
                var wide = Spawn.At(start).rotation * Vector3.forward;
                Shoot(camera, target, eye, wide, Path.Combine(folder, "visit-code-start.png"));
            }
            finally
            {
                Object.DestroyImmediate(camera.gameObject);
                target.Release();
            }
        }

        static int CaptureSlot(Camera camera, RenderTexture target, string folder)
        {
            var machine = Object.FindObjectsByType<SlotMachine>(FindObjectsInactive.Include).SingleOrDefault();
            if (machine == null) return 0;
            machine.Build();
            var reel = machine.Reels[1].position;
            var spot = machine.PlaySpot;
            var eye = spot.position + Vector3.up * Eye;
            Shoot(camera, target, eye, reel - eye, Path.Combine(folder, "slot.png"));
            var close = reel + machine.Facing * 0.9f;
            Shoot(camera, target, close, reel - close, Path.Combine(folder, "slot-reels.png"));
            return 2;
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
