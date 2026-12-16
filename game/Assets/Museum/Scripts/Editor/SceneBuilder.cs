using System.Collections.Generic;
using System.IO;
using System.Linq;
using Museum.Data;
using Museum.Guide;
using Museum.Live;
using Museum.Plan;
using Museum.Player;
using Museum.Sheets;
using Museum.Slot;
using Museum.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using TMPro;
using UnityEngine;
using Unity.XR.CoreUtils;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Comfort;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Casters;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;
using UnityEngine.XR.Interaction.Toolkit.Samples.StarterAssets;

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
        public const string LightingPath = "Assets/Museum/Scenes/Museum.lighting";
        const string XrSamplePath = "Assets/Samples/XR Interaction Toolkit/3.7.0/Starter Assets";
        public const string XrRigPath = XrSamplePath + "/Prefabs/XR Origin (XR Rig).prefab";
        const string VignettePath = XrSamplePath + "/TunnelingVignette/TunnelingVignette.prefab";
        const string XrActionsPath = XrSamplePath + "/XRI Default Input Actions.inputactions";
        /// <summary>Interaction layer 31, "Teleport" in XRI, the one of the starter rig's teleport interactor.</summary>
        public const int TeleportInteractionLayer = 1 << 31;

        const float PictureWidth = 0.6f;
        const float FrameMargin = 0.03f;
        const float PictureGap = 0.12f;      // between the top of the desk and the frame
        const float PictureBack = 0.22f;     // behind the anchor, at the back of the desk
        // The Blender glTF exporter turns watts into candelas (x 683 / 4 pi); URP has no
        // physical exposure, so bring the lights back to Blender's radiometric scale.
        public const float BlenderLightFactor = 1f / 683f;
        // glTF lights have no range; glTFast gives them 100 km, which the lightmapper turns into
        // absurd values (thousands). A room is under 30 m across.
        public const float BakedLightRange = 30f;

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
            var glass = GlassMaterial();
            var facing = anchors.Rooms.Values.SelectMany(r => r.Anchors)
                .Where(a => a.Kind == "item")
                .ToDictionary(a => a.Id, a => Coordinates.YawDirection(a.Yaw));

            foreach (var room in content.Rooms)
            {
                var root = InstantiateRoom(room.Id);
                foreach (var light in root.GetComponentsInChildren<Light>(true))
                {
                    light.intensity *= BlenderLightFactor;
                    light.lightmapBakeType = LightmapBakeType.Baked;
                    light.shadows = LightShadows.Soft;
                    light.range = BakedLightRange;
                }
                foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
                {
                    var go = filter.gameObject;
                    if (IsLever(go.transform)) continue;   // moves: no mesh collider, not static (AddSlotMachine)
                    if (go.GetComponent<MeshCollider>() == null)
                        go.AddComponent<MeshCollider>().sharedMesh = filter.sharedMesh;
                    if (go.name.EndsWith("_sol"))
                    {
                        go.layer = floorLayer;
                        go.AddComponent<TeleportationArea>().interactionLayers = TeleportInteractionLayer;
                    }
                    if (IsGlass(go))
                    {
                        // Solid but see-through: no shadow in the bake, hides nothing from occlusion culling.
                        var r = go.GetComponent<MeshRenderer>();
                        r.sharedMaterials = r.sharedMaterials.Select(m => IsGlass(m) ? glass : m).ToArray();
                        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.OccludeeStatic |
                            StaticEditorFlags.BatchingStatic);
                        continue;
                    }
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
            interactor.Hint = ExhibitInteractor.CreateHint(fonts);
            var mode = AddPlayers(content, interactor, fonts);
            var travel = AddPlan(mode, interactor, fonts);
            var slot = AddSlotMachine(content, anchors, travel, mode, interactor, fonts);
            var session = AddLive(travel, interactor, slot);
            AddGuide(session, mode, interactor, fonts);
            AddVisitCode(content, session, mode, fonts);

            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            EditorSceneManager.SaveScene(scene, ScenePath);
            BakeLighting();
            EditorSceneManager.SaveScene(scene, ScenePath);
            AddToBuild(ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log($"[museum] scene built: {content.Rooms.Count} rooms, " +
                      $"{Object.FindObjectsByType<ExhibitAnchor>().Length} exhibits");
        }

        /// <summary>
        /// The PC player and the XR rig, both on the start node of the data and saved inactive:
        /// <see cref="PlayerMode"/> enables one at start.
        /// </summary>
        static PlayerMode AddPlayers(MuseumContent content, ExhibitInteractor interactor, SheetFonts fonts)
        {
            var start = Object.FindObjectsByType<NodeAnchor>()
                            .FirstOrDefault(n => n.NodeId == content.Meta.StartNode)
                        ?? throw new MuseumDataException($"start node \"{content.Meta.StartNode}\" has no anchor");
            var pose = Spawn.At(start);
            var actions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputActionsPath)
                          ?? throw new MuseumDataException($"{InputActionsPath} missing or not imported");
            var pc = PcPlayer.Create(pose, actions);
            pc.Exhibits = interactor;
            interactor.Eye = pc.Eye;

            var rigAsset = AssetDatabase.LoadAssetAtPath<GameObject>(XrRigPath)
                           ?? throw new MuseumDataException($"{XrRigPath} missing: run Museum/Setup/XR");
            var rig = (GameObject)PrefabUtility.InstantiatePrefab(rigAsset);
            rig.transform.SetPositionAndRotation(pose.position, pose.rotation);
            var locomotion = rig.AddComponent<LocomotionSettings>();
            locomotion.Controllers = rig.GetComponentsInChildren<ControllerInputActionManager>(true);
            foreach (var c in locomotion.Controllers) c.smoothMotionEnabled = false; // teleport by default
            // The starter teleport rays cast on Default, UI and layer 31 only: let them see the floors.
            var floorMask = LayerMask.GetMask(FloorLayer);
            foreach (var r in rig.GetComponentsInChildren<XRRayInteractor>(true)
                         .Where(r => (r.interactionLayers.value & TeleportInteractionLayer) != 0))
                r.raycastMask |= floorMask;
            // The hands grab (near) and point (far) on Default only: let them reach the slot lever too.
            var leverMask = 1 << ProjectTags.EnsureLayer(SlotMachine.LeverLayer);
            foreach (var near in rig.GetComponentsInChildren<SphereInteractionCaster>(true)) near.physicsLayerMask |= leverMask;
            foreach (var far in rig.GetComponentsInChildren<CurveInteractionCaster>(true)) far.raycastMask |= leverMask;

            var mode = new GameObject("Players").AddComponent<PlayerMode>();
            mode.Pc = pc;
            mode.Xr = rig;
            mode.XrEye = rig.GetComponentsInChildren<Camera>(true).Single();
            AddVignette(rig, mode.XrEye.transform);
            // The visible ray starts at the aim pose, not at the controller (grip) pose: point from there.
            var right = locomotion.Controllers.Single(c => c.name == "Right Controller");
            IXRRayProvider ray = right.GetComponentInChildren<NearFarInteractor>(true)
                                 ?? throw new MuseumDataException("XR rig: no near-far interactor on the right controller");
            mode.XrPointer = ray.GetOrCreateRayOrigin();
            mode.XrSheetHand = locomotion.Controllers.Single(c => c.name == "Left Controller").transform;
            locomotion.Head = mode.XrEye.transform;
            locomotion.Hint = LocomotionSettings.CreateHint(fonts, mode.XrSheetHand);
            // The asset may list a reference more than once (one per load): any of them points at the action.
            mode.XrActivate = AssetDatabase.LoadAllAssetsAtPath(XrActionsPath).OfType<InputActionReference>()
                                  .FirstOrDefault(r => r.action.actionMap.name == "XRI Right Interaction" && r.action.name == "Activate")
                              ?? throw new MuseumDataException($"{XrActionsPath}: action XRI Right Interaction/Activate missing");
            mode.Exhibits = interactor;
            pc.gameObject.SetActive(false);
            rig.SetActive(false);
            return mode;
        }

        /// <summary>
        /// Comfort: the XRI tunneling vignette on the head darkens the edges of the view while the
        /// stick moves the player (smooth mode). Turning is by snaps, teleport and plan travel fade.
        /// </summary>
        static void AddVignette(GameObject rig, Transform head)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(VignettePath)
                        ?? throw new MuseumDataException($"{VignettePath} missing: run Museum/Setup/XR");
            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, head);
            go.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            var move = rig.GetComponentsInChildren<ContinuousMoveProvider>(true).Single();
            go.GetComponent<TunnelingVignetteController>().locomotionVignetteProviders =
                new List<LocomotionVignetteProvider> { new() { locomotionProvider = move, enabled = true } };
        }

        /// <summary>
        /// The museum plan: travel between nodes (with a fade on each player's camera), the UI event
        /// system, and the PC presenter on the Plan key. The panel itself is built at run time from the data.
        /// </summary>
        static NodeTravel AddPlan(PlayerMode mode, ExhibitInteractor interactor, SheetFonts fonts)
        {
            var travel = new GameObject("Travel").AddComponent<NodeTravel>();
            travel.Pc = mode.Pc;
            travel.PcFade = ScreenFade.Create(mode.Pc.Eye);
            travel.Xr = mode.Xr.GetComponent<XROrigin>();
            travel.XrFade = ScreenFade.Create(mode.XrEye);

            // Mouse on PC, controller rays in XR: WristPlan enables the module of the mode at start.
            var events = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            events.AddComponent<UnityEngine.XR.Interaction.Toolkit.UI.XRUIInputModule>().enabled = false;

            var toggle = new GameObject("PlanToggle").AddComponent<PlanToggle>();
            toggle.Fonts = fonts;
            toggle.Travel = travel;
            toggle.Pc = mode.Pc;
            toggle.Exhibits = interactor;
            toggle.PlanAction = AssetDatabase.LoadAllAssetsAtPath(InputActionsPath).OfType<InputActionReference>()
                                    .FirstOrDefault(r => r.action.actionMap.name == "Player" && r.action.name == "Plan")
                                ?? throw new MuseumDataException($"{InputActionsPath}: action Player/Plan missing");
            toggle.Hint = PlanToggle.CreateHint(fonts);

            var wrist = new GameObject("WristPlan").AddComponent<WristPlan>();
            wrist.Fonts = fonts;
            wrist.Travel = travel;
            wrist.Exhibits = interactor;
            wrist.Head = mode.XrEye.transform;
            wrist.LeftHand = mode.XrSheetHand;
            return travel;
        }

        const string LeverName = "slot_lever";

        static bool IsLever(Transform t) => t.GetComponentsInParent<Transform>(true).Any(p => p.name == LeverName);

        /// <summary>
        /// The hall's slot machine, placed from the slot anchors: the lever (grabbable, own layer, lit by probes),
        /// one empty per reel anchor (the drums are built at run time from the data), the message line, the PC
        /// hint and a light probe group around the machine. Nothing when the export has no slot anchor.
        /// </summary>
        static SlotMachine AddSlotMachine(MuseumContent content, AnchorsFile anchors, NodeTravel travel, PlayerMode mode,
                                   ExhibitInteractor interactor, SheetFonts fonts)
        {
            var slotAnchor = anchors.Rooms.Values.SelectMany(r => r.Anchors).FirstOrDefault(a => a.Kind == "slot" && a.Id == null);
            if (slotAnchor == null) return null;
            ReelFaces.From(content);   // a museum with no themed room refuses the build here, not at run time
            var all = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include);
            Transform Find(string name) => all.SingleOrDefault(t => t.name == name)
                                           ?? throw new MuseumDataException($"slot machine: no \"{name}\" in the scene");

            var slot = Find("slot");
            var facing = Coordinates.YawDirection(slotAnchor.Yaw);
            var hall = slot.GetComponentInParent<RoomGeometry>().transform;
            var machine = new GameObject("SlotMachine").AddComponent<SlotMachine>();
            machine.transform.SetParent(hall, false);
            machine.Travel = travel;
            machine.Pc = mode.Pc;
            machine.Exhibits = interactor;
            machine.Fonts = fonts;
            machine.Slot = slot;
            machine.Facing = facing;
            machine.LeverAnchor = Find("slot:lever");
            machine.Lever = Find(LeverName);
            machine.LeverGrab = SetUpLever(machine.Lever, Find("slot_lever_ball"));
            machine.Reels = new Transform[3];
            for (var i = 0; i < 3; i++)
            {
                var reel = new GameObject($"Reel {i}").transform;
                reel.SetParent(Find($"slot:reel-{i}"), false);
                machine.Reels[i] = reel;
            }
            var drum = Generated("SlotDrum.mat", "Universal Render Pipeline/Lit");
            drum.SetFloat("_Smoothness", 0.35f);
            machine.DrumMaterial = drum;

            var message = new GameObject("SlotMessage", typeof(RectTransform)).AddComponent<TextMeshPro>();
            message.transform.SetParent(machine.transform, false);
            message.transform.SetPositionAndRotation(
                machine.Reels[1].position + facing * MessageForward + Vector3.down * MessageDrop,
                Quaternion.LookRotation(-facing, Vector3.up));
            message.rectTransform.sizeDelta = new Vector2(0.6f, 0.06f);
            message.font = fonts.SansBold;
            message.color = new Color32(0xff, 0xbf, 0x33, 0xff);   // the cabinet's lamp amber
            MuseumStyle.Caps(message);
            message.alignment = TextAlignmentOptions.Center;
            message.textWrappingMode = TextWrappingModes.NoWrap;
            message.enableAutoSizing = true;
            message.fontSizeMin = 0.05f;
            message.fontSizeMax = 0.35f;
            message.text = SlotGame.Rest;
            machine.Message = message;
            machine.Hint = ExhibitInteractor.CreateHint(fonts, SlotMachine.HintText);

            var probes = new GameObject("SlotProbes").AddComponent<LightProbeGroup>();
            probes.transform.SetParent(machine.transform, false);
            probes.transform.SetPositionAndRotation(slot.position, Quaternion.identity);
            var right = Vector3.Cross(Vector3.up, facing);
            probes.probePositions = (from side in new[] { -0.7f, 0f, 0.7f }
                                     from height in new[] { 0.9f, 1.35f, 1.9f }
                                     from forward in new[] { 0f, 0.5f }
                                     select right * side + Vector3.up * height + facing * forward).ToArray();
            return machine;
        }

        /// <summary>
        /// The link to the museum server's visit: the session (code, event channel), the view reports and the runner of
        /// the guide's orders. All of them stay quiet when no server answers.
        /// </summary>
        static VisitSession AddLive(NodeTravel travel, ExhibitInteractor interactor, SlotMachine slot)
        {
            var live = new GameObject("Live");
            var session = live.AddComponent<VisitSession>();
            var reporter = live.AddComponent<ViewReporter>();
            reporter.Session = session;
            reporter.Travel = travel;
            reporter.Exhibits = interactor;
            var runner = live.AddComponent<CommandRunner>();
            runner.Session = session;
            runner.Travel = travel;
            runner.Exhibits = interactor;
            runner.Slot = slot;
            return session;
        }

        /// <summary>
        /// The AI guide: the text chat and its PC panel (G), the push-to-talk voice (V on PC, B in XR) and its label above
        /// the right controller, sharing the visit's session and one conversation.
        /// </summary>
        static void AddGuide(VisitSession session, PlayerMode mode, ExhibitInteractor interactor, SheetFonts fonts)
        {
            var guide = new GameObject("Guide");
            var chat = guide.AddComponent<GuideChat>();
            chat.Session = session;
            var panel = ChatPanel.Create(guide, fonts);
            panel.Chat = chat;
            panel.Pc = mode.Pc;
            panel.Exhibits = interactor;
            panel.ChatAction = Action("Chat");

            var voice = guide.AddComponent<VoiceLink>();
            voice.Session = session;
            panel.Voice = voice;
            var talk = guide.AddComponent<TalkButton>();
            talk.Voice = voice;
            talk.PcTalk = Action("Talk");

            var right = mode.Xr.GetComponentsInChildren<ControllerInputActionManager>(true).Single(c => c.name == "Right Controller");
            var xrPanel = guide.AddComponent<XrGuidePanel>();
            xrPanel.Voice = voice;
            xrPanel.Head = mode.XrEye.transform;
            xrPanel.Label = XrGuidePanel.CreateLabel(fonts, right.transform);
        }

        /// <summary>Goal 5: the visit code, for the player's own AI assistant (left controller in XR, top left on PC).</summary>
        static void AddVisitCode(MuseumContent content, VisitSession session, PlayerMode mode, SheetFonts fonts)
        {
            var root = new GameObject("VisitCode");
            var screen = VisitCodeLabel.CreateOnScreen(fonts, root.transform);
            screen.Session = session;
            var hand = Object.FindObjectsByType<LocomotionSettings>(FindObjectsInactive.Include).Single().Hint.transform.parent;
            var controller = VisitCodeLabel.CreateOnController(fonts, hand, mode.XrEye.transform);
            controller.Session = session;
            AddVisitCodePanel(content, session, fonts);
        }

        /// <summary>The hall's sign that explains the visit code, on a post near the start node, clear of the ways out.</summary>
        static void AddVisitCodePanel(MuseumContent content, VisitSession session, SheetFonts fonts)
        {
            var start = Object.FindObjectsByType<NodeAnchor>(FindObjectsInactive.Include)
                .Single(n => n.NodeId == content.Meta.StartNode);
            var hall = start.GetComponentInParent<RoomGeometry>().transform;
            var avoid = hall.GetComponentsInChildren<ExhibitAnchor>(true).Select(a => a.transform.position)
                .Concat(hall.GetComponentsInChildren<NodeAnchor>(true).Select(a => a.transform.position))
                .Concat(content.GetNode(start.NodeId).Links.Select(l => Object.FindObjectsByType<NodeAnchor>(FindObjectsInactive.Include)
                    .Single(n => n.NodeId == l.To).transform.position))   // exits, even in the next room
                .Concat(Object.FindObjectsByType<Transform>(FindObjectsInactive.Include).Where(t => t.name == "slot")
                    .Select(t => t.position))
                .ToList();
            Physics.SyncTransforms();
            var pose = PanelSpot.Choose(Spawn.At(start), avoid)
                       ?? throw new MuseumDataException("visit code panel: no clear spot around the start node");

            var panel = new GameObject("VisitCodePanel");
            panel.transform.SetParent(hall, false);
            panel.transform.SetPositionAndRotation(pose.position, pose.rotation);
            var material = Generated("VisitCodePanel.mat", "Universal Render Pipeline/Unlit");
            material.SetColor("_BaseColor", MuseumStyle.Enamel);   // a dark enamel wayfinding sign
            // A board (seen from both sides) on a post down to the floor; solid, like every room mesh.
            void Part(string name, PrimitiveType type, Vector3 position, Vector3 scale, float yaw)
            {
                var part = GameObject.CreatePrimitive(type);
                Object.DestroyImmediate(part.GetComponent<Collider>());
                part.AddComponent<MeshCollider>().sharedMesh = part.GetComponent<MeshFilter>().sharedMesh;
                part.name = name;
                part.transform.SetParent(panel.transform, false);
                part.transform.localPosition = position;
                part.transform.localRotation = Quaternion.Euler(0, yaw, 0);
                part.transform.localScale = scale;
                part.GetComponent<MeshRenderer>().sharedMaterial = material;
            }
            Part("Board", PrimitiveType.Quad, new Vector3(0, 0, 0.01f), new Vector3(1.2f, 0.9f, 1), 0);
            Part("Back", PrimitiveType.Quad, new Vector3(0, 0, 0.012f), new Vector3(1.2f, 0.9f, 1), 180);
            var postHeight = PanelSpot.EyeHeight - 0.45f;
            Part("Post", PrimitiveType.Cylinder, new Vector3(0, -0.45f - postHeight / 2, 0.03f),
                 new Vector3(0.05f, postHeight / 2, 0.05f), 0);

            var text = new GameObject("Text", typeof(RectTransform)).AddComponent<TextMeshPro>();
            text.transform.SetParent(panel.transform, false);
            text.rectTransform.sizeDelta = new Vector2(1.04f, 0.76f);
            text.font = fonts.Sans;
            text.color = MuseumStyle.Cream;
            text.alignment = TextAlignmentOptions.TopLeft;
            text.lineSpacing = 4;
            text.textWrappingMode = TextWrappingModes.Normal;
            text.enableAutoSizing = true;
            text.fontSizeMin = 0.2f;
            text.fontSizeMax = 0.6f;
            var label = text.gameObject.AddComponent<VisitCodeLabel>();
            label.Label = text;
            label.Kind = VisitCodeLabel.Style.Panel;
            label.Session = session;
            label.Refresh(false, null, ServerSettings.Current);
        }

        static InputActionReference Action(string name) =>
            AssetDatabase.LoadAllAssetsAtPath(InputActionsPath).OfType<InputActionReference>()
                .FirstOrDefault(r => r.action.actionMap.name == "Player" && r.action.name == name)
            ?? throw new MuseumDataException($"{InputActionsPath}: action Player/{name} missing");

        /// <summary>In front of the middle reel and below it: the message line on the cabinet's face.</summary>
        const float MessageForward = 0.17f, MessageDrop = 0.22f;

        /// <summary>Lever on its own layer, probe-lit, with a sphere on the ball and a capsule along the rod; grabbable.</summary>
        static XRSimpleInteractable SetUpLever(Transform lever, Transform ball)
        {
            var layer = ProjectTags.EnsureLayer(SlotMachine.LeverLayer);
            for (var other = 0; other < 32; other++) Physics.IgnoreLayerCollision(layer, other);   // saved in the physics settings
            foreach (var t in lever.GetComponentsInChildren<Transform>(true))
            {
                t.gameObject.layer = layer;
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);
            }
            foreach (var r in lever.GetComponentsInChildren<Renderer>(true))
                r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.BlendProbes;
            var ballCentre = ball.GetComponentInChildren<Renderer>(true).bounds.center;
            var sphere = ball.gameObject.AddComponent<SphereCollider>();
            sphere.center = ball.InverseTransformPoint(ballCentre);
            sphere.radius = 0.07f;
            var rod = new GameObject("Rod").transform;
            rod.SetParent(lever, false);
            rod.gameObject.layer = layer;
            rod.SetPositionAndRotation((lever.position + ballCentre) / 2f,
                Quaternion.FromToRotation(Vector3.up, ballCentre - lever.position));
            var capsule = rod.gameObject.AddComponent<CapsuleCollider>();
            capsule.direction = 1;
            capsule.radius = 0.03f;
            capsule.height = Vector3.Distance(lever.position, ballCentre);
            var grab = lever.gameObject.AddComponent<XRSimpleInteractable>();
            grab.selectMode = InteractableSelectMode.Single;
            return grab;
        }

        /// <summary>Bakes the room lights into lightmaps (all lights are Baked: no realtime light cost on Quest).</summary>
        static void BakeLighting()
        {
            var settings = AssetDatabase.LoadAssetAtPath<LightingSettings>(LightingPath);
            if (settings == null)
            {
                settings = new LightingSettings { name = "Museum" };
                AssetDatabase.CreateAsset(settings, LightingPath);
            }
            settings.bakedGI = true;
            settings.realtimeGI = false;
            settings.lightmapper = LightingSettings.Lightmapper.ProgressiveGPU;
            // MUSEUM_QUICK_BAKE=1: a coarse bake in a minute, to tune the lights.
            var quick = System.Environment.GetEnvironmentVariable("MUSEUM_QUICK_BAKE") == "1";
            settings.lightmapResolution = quick ? 2 : 10;
            settings.lightmapPadding = 4;
            settings.lightmapMaxSize = 2048;
            settings.directionalityMode = LightmapsMode.NonDirectional;
            settings.lightmapCompression = LightmapCompression.NormalQuality;
            settings.directSampleCount = quick ? 8 : 32;
            settings.indirectSampleCount = quick ? 32 : 256;
            settings.environmentSampleCount = 128;
            settings.maxBounces = 2;
            settings.filteringMode = LightingSettings.FilterMode.Auto;
            settings.ao = false;
            EditorUtility.SetDirty(settings);
            Lightmapping.lightingSettings = settings;
            if (!Lightmapping.Bake()) throw new MuseumDataException("lightmap bake failed or was cancelled");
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
            GameObjectUtility.SetStaticEditorFlags(frame, StaticEditorFlags.ContributeGI | StaticEditorFlags.BatchingStatic);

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

        /// <summary>The export gives every glass object (the city balcony pane) a plain material named "glass".</summary>
        static bool IsGlass(Material m) => m != null && m.name.StartsWith("glass", System.StringComparison.OrdinalIgnoreCase);
        static bool IsGlass(GameObject go) =>
            go.TryGetComponent<MeshRenderer>(out var r) && r.sharedMaterials.Any(IsGlass);

        /// <summary>A clear, slightly tinted URP glass, alpha blended.</summary>
        static Material GlassMaterial()
        {
            var material = Generated("Glass.mat", "Universal Render Pipeline/Lit");
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 0f);
            material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
            material.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.SetOverrideTag("RenderType", "Transparent");
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            material.SetColor("_BaseColor", new Color(0.85f, 0.93f, 0.95f, 0.12f));
            material.SetFloat("_Smoothness", 0.95f);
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
