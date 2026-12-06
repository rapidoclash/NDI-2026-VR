using System.Collections.Generic;
using System.IO;
using System.Linq;
using Museum.Data;
using Museum.Player;
using Museum.Sheets;
using Museum.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Museum.Editor
{
    /// <summary>
    /// Menu Museum/Build scene: builds Scenes/Museum.unity from the room GLBs and the museum
    /// data. The scene is generated: never edit it by hand, rebuild it.
    /// </summary>
    public static class SceneBuilder
    {
        public const string ScenePath = "Assets/Museum/Scenes/Museum.unity";
        public const string RoomsFolder = "Assets/Museum/Rooms";
        public const string GeneratedFolder = "Assets/Museum/Generated";
        public const string FloorLayer = "Floor";
        public const string SlotTag = "MuseumSlot";
        public const string PictureName = "Picture";
        public const string InputActionsPath = "Assets/Museum/Input/Museum.inputactions";

        const float PictureWidth = 0.6f;
        const float FrameMargin = 0.03f;
        const float PictureGap = 0.12f;      // between the top of the desk and the frame
        const float PictureBack = 0.22f;     // behind the anchor, at the back of the desk
        // The Blender glTF exporter turns watts into candelas (x 683 / 4 pi); URP has no
        // physical exposure, so bring the lights back to Blender's radiometric scale.
        public const float BlenderLightFactor = 1f / 683f;

        [MenuItem("Museum/Build scene")]
        public static void Build()
        {
            var content = MuseumLoader.LoadFromResources();
            var anchors = AnchorsFile.LoadFromAssets();
            var problems = AnchorCheck.Problems(content, anchors);
            if (problems.Count > 0)
            {
                foreach (var p in problems) Debug.LogError("[museum] " + p);
                throw new MuseumDataException($"Build scene refused: {problems.Count} content problem(s)");
            }

            var floorLayer = ProjectTags.EnsureLayer(FloorLayer);
            ProjectTags.EnsureTag(SlotTag);
            if (!AssetDatabase.IsValidFolder(GeneratedFolder)) AssetDatabase.CreateFolder("Assets/Museum", "Generated");
            used.Clear();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.32f, 0.31f, 0.29f);

            var frame = FrameMaterial();
            var facing = anchors.Rooms.Values.SelectMany(r => r.Anchors)
                .Where(a => a.Kind == "item")
                .ToDictionary(a => a.Id, a => Coordinates.YawDirection(a.Yaw));

            foreach (var room in content.Rooms)
            {
                var root = InstantiateRoom(room.Id);
                foreach (var light in root.GetComponentsInChildren<Light>(true))
                    light.intensity *= BlenderLightFactor;
                foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
                {
                    var go = filter.gameObject;
                    if (go.GetComponent<MeshCollider>() == null)
                        go.AddComponent<MeshCollider>().sharedMesh = filter.sharedMesh;
                    if (go.name.EndsWith("_sol")) go.layer = floorLayer;
                    GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.ContributeGI |
                        StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic |
                        StaticEditorFlags.BatchingStatic | StaticEditorFlags.ReflectionProbeStatic);
                }

                foreach (var t in root.GetComponentsInChildren<Transform>(true).ToArray())
                {
                    var name = t.name;
                    if (name.StartsWith("item:"))
                    {
                        var item = content.GetItem(name.Substring(5));
                        var anchor = t.gameObject.AddComponent<ExhibitAnchor>();
                        anchor.ItemId = item.Id;
                        anchor.Facing = facing[item.Id];
                        AddPicture(anchor, item, frame);
                    }
                    else if (name.StartsWith("node:"))
                        t.gameObject.AddComponent<NodeAnchor>().NodeId = name.Substring(5);
                    else if (name == "slot")
                        t.gameObject.tag = SlotTag;
                }
            }

            RemoveUnusedMaterials();
            var fonts = SheetSetup.LoadFonts();
            var interactor = new GameObject("Exhibits").AddComponent<ExhibitInteractor>();
            interactor.Panel = SheetPanel.Create(fonts);
            interactor.Hint = ExhibitInteractor.CreateHint(fonts.SemiBold);
            AddPcPlayer(content, interactor);

            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            EditorSceneManager.SaveScene(scene, ScenePath);
            AddToBuild(ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log($"[museum] scene built: {content.Rooms.Count} rooms, " +
                      $"{Object.FindObjectsByType<ExhibitAnchor>(FindObjectsSortMode.None).Length} exhibits");
        }

        /// <summary>The PC player, standing on the start node of the data.</summary>
        static void AddPcPlayer(MuseumContent content, ExhibitInteractor interactor)
        {
            var start = Object.FindObjectsByType<NodeAnchor>(FindObjectsSortMode.None)
                            .FirstOrDefault(n => n.NodeId == content.Meta.StartNode)
                        ?? throw new MuseumDataException($"start node \"{content.Meta.StartNode}\" has no anchor");
            var actions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputActionsPath)
                          ?? throw new MuseumDataException($"{InputActionsPath} missing or not imported");
            var player = PcPlayer.Create(Spawn.At(start), actions);
            player.Exhibits = interactor;
            interactor.Eye = player.Eye;
        }

        static GameObject InstantiateRoom(string roomId)
        {
            var path = $"{RoomsFolder}/{roomId}.glb";
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path)
                        ?? throw new MuseumDataException($"room \"{roomId}\": {path} missing or not imported");
            var root = (GameObject)PrefabUtility.InstantiatePrefab(asset);
            root.name = roomId;
            root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            root.AddComponent<RoomGeometry>().RoomId = roomId;
            return root;
        }

        /// <summary>The item picture in a thin frame, hung above the back of the desk.</summary>
        static void AddPicture(ExhibitAnchor anchor, Item item, Material frameMaterial)
        {
            var resource = Coordinates.PictureResource(item);
            if (resource == null) return;
            var texture = Resources.Load<Texture2D>(resource)
                          ?? throw new MuseumDataException($"item \"{item.Id}\": picture {resource} missing");
            var height = PictureWidth * texture.height / texture.width;

            var holder = new GameObject(PictureName).transform;
            holder.SetParent(anchor.transform, false);
            holder.position = anchor.transform.position - anchor.Facing * PictureBack
                              + Vector3.up * (PictureGap + FrameMargin + height / 2);
            // A Unity quad shows its face towards -Z: point -Z at the visitor.
            holder.rotation = Quaternion.LookRotation(-anchor.Facing, Vector3.up);

            var frame = GameObject.CreatePrimitive(PrimitiveType.Cube);
            frame.name = "Frame";
            Object.DestroyImmediate(frame.GetComponent<Collider>());
            frame.transform.SetParent(holder, false);
            frame.transform.localPosition = new Vector3(0, 0, 0.012f);
            frame.transform.localScale = new Vector3(PictureWidth + 2 * FrameMargin, height + 2 * FrameMargin, 0.02f);
            frame.GetComponent<Renderer>().sharedMaterial = frameMaterial;

            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "Image";
            Object.DestroyImmediate(quad.GetComponent<Collider>());
            quad.transform.SetParent(holder, false);
            quad.transform.localScale = new Vector3(PictureWidth, height, 1);
            quad.GetComponent<Renderer>().sharedMaterial = PictureMaterial(item, texture);
        }

        static readonly HashSet<string> used = new HashSet<string>();

        static Material PictureMaterial(Item item, Texture2D texture)
        {
            var material = Generated($"{item.Id}.mat", "Universal Render Pipeline/Unlit");
            material.SetTexture("_BaseMap", texture);
            return material;
        }

        static Material FrameMaterial()
        {
            var material = Generated("frame.mat", "Universal Render Pipeline/Lit");
            material.SetColor("_BaseColor", new Color(0.08f, 0.08f, 0.08f));
            material.SetFloat("_Smoothness", 0.35f);
            return material;
        }

        /// <summary>Updated in place, so a rebuild with the same content changes no file.</summary>
        static Material Generated(string file, string shader)
        {
            var path = $"{GeneratedFolder}/{file}";
            used.Add(path);
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find(shader)) { name = Path.GetFileNameWithoutExtension(file) };
                AssetDatabase.CreateAsset(material, path);
            }
            EditorUtility.SetDirty(material);
            return material;
        }

        static void RemoveUnusedMaterials()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { GeneratedFolder }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (!used.Contains(path)) AssetDatabase.DeleteAsset(path);
            }
        }

        static void AddToBuild(string path)
        {
            var scenes = EditorBuildSettings.scenes.Where(s => s.path != path).ToList();
            scenes.Insert(0, new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
