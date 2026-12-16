using System.Collections.Generic;
using System.Linq;
using Museum.Data;
using Museum.Plan;
using Museum.Player;
using Museum.Sheets;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Museum.Slot
{
    /// <summary>
    /// The hall's slot machine: three drums built at start from the themed rooms, a lever pulled on PC (E or
    /// click) or grabbed in XR, a message line, and the trip to the room drawn. <see cref="Play"/> is the entry
    /// point of the live visit's <c>slot</c> command (goal 5). The lever's layer collides with nothing (set by
    /// the scene builder in the physics settings), so it never blocks a player; rays still hit it.
    /// </summary>
    [DefaultExecutionOrder(-10)]   // suspends the exhibits before ExhibitInteractor reads the same press
    public class SlotMachine : MonoBehaviour
    {
        public const string LeverLayer = "SlotLever";
        public const string HintText = "E ou clic : tirer le levier";
        /// <summary>Label box on a face, in metres (the face is 0.15 wide, 0.078 high with 12 faces).</summary>
        public static readonly Vector2 LabelSize = new Vector2(0.13f, 0.06f);

        public NodeTravel Travel;
        public PcPlayer Pc;
        public ExhibitInteractor Exhibits;
        /// <summary>The slot anchor (machine front, on the floor), the lever (origin at its hinge) and its anchor.</summary>
        public Transform Slot, Lever, LeverAnchor;
        /// <summary>One empty per reel anchor, left to right for a player facing the machine: the drums.</summary>
        public Transform[] Reels;
        /// <summary>Horizontal direction the machine faces (into the room), from the slot anchor's yaw.</summary>
        public Vector3 Facing;
        public TextMeshPro Message;
        /// <summary>PC screen hint (<see cref="HintText"/>).</summary>
        public GameObject Hint;
        public SheetFonts Fonts;
        /// <summary>URP Lit material the drums copy, with the strip texture.</summary>
        public Material DrumMaterial;
        public XRSimpleInteractable LeverGrab;

        /// <summary>The player must be this close (horizontally) to the play spot, or <see cref="Play"/> walks them there.</summary>
        const float NearPlaySpot = 1f;
        /// <summary>Within this distance of the machine, a running game holds the exhibits (no sheet from the same press).</summary>
        const float HoldExhibits = 3f;

        enum LeverState { Rest, Down, Back, Held }

        IReadOnlyList<Room> faces;
        IReadOnlyList<Room> themed;
        float[] angles;
        Quaternion reelRest;
        ReelSpin[] spins;
        float spinTime;
        bool spinning;
        bool approaching;
        string pendingRoom;

        LeverState lever;
        float leverTime, backFrom;
        Vector3 hinge, hingeAxis, restDirection, leverAxisSelf;
        Quaternion leverRest;
        IXRSelectInteractor holder;

        /// <summary>The game: room drawn, spin and countdown timing, status text.</summary>
        public SlotGame Game { get; private set; }

        /// <summary>How far the lever is pulled: 0 at rest, 1 fully down.</summary>
        public float LeverTravel { get; private set; }

        /// <summary>+1 or -1: the turn about the hinge axis that brings the ball down towards the room.</summary>
        public float LeverSign { get; private set; }

        /// <summary>PC: the eye aims at the lever this frame.</summary>
        public bool Aimed { get; private set; }

        /// <summary>The rooms on each drum, face by face (themed rooms repeated to at least 8 faces).</summary>
        public IReadOnlyList<Room> Faces => faces;

        /// <summary>Current angle of each drum, in degrees (see <see cref="ReelSpin"/>).</summary>
        public IReadOnlyList<float> Angles => angles;

        /// <summary>Face of reel <paramref name="reel"/> in its window.</summary>
        public int ShownFace(int reel) => ReelSpin.FaceAt(angles[reel], faces.Count);

        /// <summary>Where a player stands to play (floor pose facing the middle reel).</summary>
        public Pose PlaySpot => SlotLayout.PlaySpot(Slot.position, Facing, Lever.position, Reels[1].position);

        void Awake() => Build();

        /// <summary>Builds the drums from the data (once; Awake calls it).</summary>
        public void Build()
        {
            if (faces != null) return;
            Travel.EnsureReady();
            faces = ReelFaces.From(Travel.Content);

            themed = ReelFaces.Themed(Travel.Content);
            Game = new SlotGame(themed, Travel.GoTo, new System.Random());
            Game.Started += OnStarted;
            spins = new ReelSpin[Reels.Length];
            SetUpLever();

            var mesh = DrumMesh.Build(faces.Count);
            var material = new Material(DrumMaterial) { name = "Drum", mainTexture = DrumMesh.Strip(faces) };
            reelRest = Quaternion.LookRotation(Facing, Vector3.up);
            angles = new float[Reels.Length];
            foreach (var reel in Reels)
            {
                reel.rotation = reelRest;
                reel.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = reel.gameObject.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.BlendProbes;
                AddLabels(reel);
            }
        }

        SphereCollider ball;

        /// <summary>World centre of the lever's ball, where it is now.</summary>
        Vector3 BallPosition => ball.transform.TransformPoint(ball.center);

        void SetUpLever()
        {
            var sphere = ball = Lever.GetComponentInChildren<SphereCollider>(true);
            hinge = Lever.position;
            hingeAxis = Vector3.Cross(Vector3.up, Facing).normalized;   // along the machine's front
            restDirection = sphere.transform.TransformPoint(sphere.center) - hinge;
            var turned = Quaternion.AngleAxis(10f, hingeAxis) * restDirection;
            LeverSign = Vector3.Dot(turned - restDirection, Facing) > 0f ? 1f : -1f;
            leverRest = Lever.localRotation;
            leverAxisSelf = Quaternion.Inverse(Lever.rotation) * hingeAxis;
            if (LeverGrab == null) return;
            LeverGrab.selectEntered.AddListener(e => { holder = e.interactorObject; lever = LeverState.Held; });
            LeverGrab.selectExited.AddListener(e =>
            {
                if (e.interactorObject == holder) ReleaseLever(LeverTravel);
            });
        }

        void AddLabels(Transform reel)
        {
            var labels = new TextMeshPro[faces.Count];
            var step = 360f / faces.Count;
            var apothem = DrumMesh.Radius * Mathf.Cos(Mathf.PI / faces.Count);
            for (var k = 0; k < faces.Count; k++)
            {
                var turn = Quaternion.AngleAxis(k * step, Vector3.right);
                var normal = turn * Vector3.forward;
                var label = new GameObject($"Face {k}", typeof(RectTransform)).AddComponent<TextMeshPro>();
                label.transform.SetParent(reel, false);
                label.transform.localPosition = normal * (apothem + 0.001f);
                // A TextMeshPro reads from its -Z side: it looks into the drum, its up along the face.
                label.transform.localRotation = Quaternion.LookRotation(-normal, turn * Vector3.up);
                label.rectTransform.sizeDelta = LabelSize;
                label.font = Fonts.SansBold;
                label.text = faces[k].Name;
                label.color = MuseumStyle.Cream;
                MuseumStyle.Caps(label);
                label.alignment = TextAlignmentOptions.Center;
                label.textWrappingMode = TextWrappingModes.NoWrap;
                label.enableAutoSizing = true;
                label.fontSizeMin = 0.05f;
                label.fontSizeMax = 0.45f;
                label.margin = Vector4.zero;
                label.ForceMeshUpdate();
                labels[k] = label;
            }
            // One size for every name: the size that fits the longest one.
            var size = labels.Min(l => l.fontSize);
            foreach (var label in labels)
            {
                label.enableAutoSizing = false;
                label.fontSize = size;
            }
        }

        void Update() => Tick(Time.deltaTime);

        /// <summary>The active player's eyes.</summary>
        Vector3 Head => Travel.Head.position;

        bool PcActive => Travel.Xr == null || !Travel.Xr.gameObject.activeInHierarchy;

        bool Locked => Game.Busy || approaching;

        /// <summary>
        /// The site's <c>slotMachine.play</c>: stops the reels on <paramref name="roomId"/>. False if the room is not on
        /// the reels, a game or a trip is running. A player far from the machine is first taken to it (with a fade).
        /// </summary>
        public bool Play(string roomId)
        {
            Build();
            if (Locked || Travel.Busy || themed.All(r => r.Id != roomId)) return false;
            if (Flat(Head - PlaySpot.position).magnitude <= NearPlaySpot) return StartGame(roomId, true);
            if (!Travel.GoTo(PlaySpot)) return false;
            approaching = true;
            pendingRoom = roomId;
            return true;
        }

        /// <summary>A player's pull (PC press): a room drawn at random. False while locked or while the plan is open.</summary>
        public bool Pull()
        {
            Build();
            if (Locked || (PcActive && Pc != null && Pc.Frozen)) return false;
            return StartGame(null, true);
        }

        /// <summary>XR: the lever let go at <paramref name="travel"/>; past <see cref="LeverDrag.PullThreshold"/> it plays.</summary>
        public void ReleaseLever(float travel)
        {
            Build();
            holder = null;
            LeverTravel = travel;
            if (LeverDrag.Plays(travel) && !Locked) StartGame(null, false);
            SpringBack();
        }

        bool StartGame(string roomId, bool animateLever)
        {
            if (!Game.Start(roomId, Head)) return false;
            if (animateLever)
            {
                lever = LeverState.Down;
                leverTime = 0f;
            }
            return true;
        }

        void SpringBack()
        {
            lever = LeverState.Back;
            leverTime = 0f;
            backFrom = LeverTravel;
        }

        void OnStarted(Room room)
        {
            for (var i = 0; i < Reels.Length; i++)
                spins[i] = ReelSpin.Plan(angles[i], faces, room.Id, SlotGame.SpinSeconds[i]);
            spinTime = 0f;
            spinning = true;
        }

        /// <summary>One frame of the machine (Update calls it): approach, lever, drums, game, message, input.</summary>
        public void Tick(float deltaTime)
        {
            Build();
            if (approaching && !Travel.Busy)
            {
                approaching = false;
                StartGame(pendingRoom, true);
            }
            TickLever(deltaTime);
            if (spinning)
            {
                spinTime += deltaTime;
                spinning = false;
                for (var i = 0; i < Reels.Length; i++)
                {
                    SetAngle(i, spins[i].AngleAt(spinTime));
                    spinning |= !spins[i].Done(spinTime);
                }
            }
            Game.Tick(deltaTime, Head);
            Message.text = Game.Status;

            Aimed = PcActive && Pc != null && !Pc.Frozen && AimsAtLever();
            if (Aimed && !Locked && PcPressed()) Pull();
            if (Hint != null) Hint.SetActive(Aimed && !Locked);
            if (LeverGrab != null) LeverGrab.enabled = !Locked || lever == LeverState.Held;
            if (Exhibits != null)
                Exhibits.Suspend(this, Aimed || (Locked && Flat(Head - Slot.position).magnitude < HoldExhibits));
        }

        void TickLever(float deltaTime)
        {
            leverTime += deltaTime;
            switch (lever)
            {
                case LeverState.Down:
                    LeverTravel = LeverMotion.Down(leverTime);
                    if (leverTime >= LeverMotion.DownSeconds) SpringBack();
                    break;
                case LeverState.Back:
                    LeverTravel = backFrom * LeverMotion.Back(leverTime);
                    if (leverTime >= LeverMotion.BackSeconds) lever = LeverState.Rest;
                    break;
                case LeverState.Held:
                    if (holder != null)
                        LeverTravel = LeverDrag.Travel(hinge, hingeAxis * LeverSign, restDirection,
                                                       holder.GetAttachTransform(LeverGrab).position);
                    break;
                default:
                    LeverTravel = 0f;
                    break;
            }
            Lever.localRotation = LeverDrag.Pose(leverRest, leverAxisSelf, LeverTravel, LeverSign);
        }

        bool AimsAtLever()
        {
            var eye = Pc.Eye.transform;
            if (LeverAim.Aims(eye.position, eye.forward, Lever.position, BallPosition, ExhibitInteractor.PcPickDistance))
                return true;
            return Physics.Raycast(eye.position, eye.forward, out var hit, ExhibitInteractor.PcPickDistance,
                                   Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                   && hit.transform.IsChildOf(Lever);
        }

        static bool PcPressed()
        {
            var keyboard = Keyboard.current;
            var mouse = Mouse.current;
            return (keyboard != null && keyboard.eKey.wasPressedThisFrame) ||
                   (mouse != null && mouse.leftButton.wasPressedThisFrame);
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        /// <summary>Turns drum <paramref name="reel"/> to <paramref name="angle"/> (front surface up as it grows).</summary>
        void SetAngle(int reel, float angle)
        {
            angles[reel] = angle;
            Reels[reel].rotation = reelRest * Quaternion.AngleAxis(-angle, Vector3.right);
        }
    }
}
