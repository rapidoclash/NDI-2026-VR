using System.Collections.Generic;
using System.Linq;
using Museum.Data;
using Museum.Plan;
using Museum.Player;
using Museum.Sheets;
using TMPro;
using UnityEngine;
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

        IReadOnlyList<Room> faces;
        float[] angles;
        Quaternion reelRest;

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
                label.font = Fonts.Bold;
                label.text = faces[k].Name;
                label.color = Color.white;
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

        /// <summary>Turns drum <paramref name="reel"/> to <paramref name="angle"/> (front surface up as it grows).</summary>
        void SetAngle(int reel, float angle)
        {
            angles[reel] = angle;
            Reels[reel].rotation = reelRest * Quaternion.AngleAxis(-angle, Vector3.right);
        }
    }
}
