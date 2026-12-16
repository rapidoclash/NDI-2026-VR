using System;
using System.Collections.Generic;
using System.Linq;
using Museum.Data;
using Museum.Player;
using Museum.World;
using Unity.XR.CoreUtils;
using UnityEngine;

namespace Museum.Plan
{
    /// <summary>
    /// "Go to node X": fades to black, moves the active player onto the node anchor facing into the room,
    /// fades back. Also tracks the position the player stands on and marks it visited. The plan uses it,
    /// and so will the live visit's <c>move</c> command (goal 5).
    /// </summary>
    public class NodeTravel : MonoBehaviour
    {
        public const float FadeSeconds = 0.25f;

        public PcPlayer Pc;
        public XROrigin Xr;
        public ScreenFade PcFade, XrFade;

        enum Phase { Idle, Out, In }

        MuseumContent content;
        readonly Dictionary<string, NodeAnchor> nodes = new Dictionary<string, NodeAnchor>();
        readonly Dictionary<string, List<ExhibitAnchor>> exhibits = new Dictionary<string, List<ExhibitAnchor>>();
        Phase phase;
        string target;
        Pose? targetPose;

        public VisitedNodes Visited { get; private set; }
        public bool Busy => phase != Phase.Idle;
        public string CurrentNode { get; private set; }
        public event Action<string> Arrived;

        bool XrActive => Xr != null && Xr.gameObject.activeInHierarchy;
        ScreenFade Fade => XrActive ? XrFade : PcFade;

        /// <summary>The eyes of the active player.</summary>
        public Transform Head => XrActive ? Xr.Camera.transform : Pc.Eye.transform;

        public IEnumerable<NodeAnchor> Nodes => nodes.Values;

        public void Init(MuseumContent museum, VisitedNodes visited)
        {
            content = museum;
            Visited = visited;
            nodes.Clear();
            exhibits.Clear();
            foreach (var n in FindObjectsByType<NodeAnchor>(FindObjectsInactive.Include)) nodes[n.NodeId] = n;
            foreach (var e in FindObjectsByType<ExhibitAnchor>(FindObjectsInactive.Include))
            {
                var room = content.GetItem(e.ItemId)?.RoomId;
                if (room == null) continue;
                if (!exhibits.TryGetValue(room, out var list)) exhibits[room] = list = new List<ExhibitAnchor>();
                list.Add(e);
            }
        }

        public MuseumContent Content => content;

        void Awake() => EnsureReady();

        /// <summary>Loads the content and the visited positions unless <see cref="Init"/> did (any Awake order).</summary>
        public void EnsureReady()
        {
            if (content != null) return;
            var museum = MuseumLoader.LoadFromResources();
            Init(museum, new VisitedNodes(museum));
        }

        void Update() => Tick(Time.deltaTime);

        /// <summary>Starts a trip; false (nothing happens) while travelling, for an unknown node or the current one.</summary>
        public bool GoTo(string nodeId)
        {
            if (Busy || nodeId == null || !nodes.ContainsKey(nodeId) || nodeId == CurrentNode) return false;
            target = nodeId;
            targetPose = null;
            phase = Phase.Out;
            return true;
        }

        /// <summary>
        /// Starts a trip to a floor pose (position on the floor, forward = facing); false while travelling.
        /// The slot machine uses it to bring the player in front of it.
        /// </summary>
        public bool GoTo(Pose pose)
        {
            if (Busy) return false;
            target = null;
            targetPose = pose;
            phase = Phase.Out;
            return true;
        }

        /// <summary>Moves the active player onto the node now, without a fade.</summary>
        public void MoveNow(string nodeId)
        {
            if (nodeId == null || !nodes.TryGetValue(nodeId, out var anchor)) return;
            var room = content.GetNode(nodeId).RoomId;
            var facing = ArrivalFacing.For(anchor, exhibits.TryGetValue(room, out var list) ? list : Enumerable.Empty<ExhibitAnchor>());
            MoveNow(new Pose(anchor.transform.position, Quaternion.LookRotation(facing, Vector3.up)));
            CurrentNode = nodeId;
            Visited?.Add(nodeId);
            Arrived?.Invoke(nodeId);
        }

        /// <summary>Moves the active player's head above a floor pose, facing its forward, now and without a fade.</summary>
        public void MoveNow(Pose pose)
        {
            if (XrActive)
            {
                Xr.MatchOriginUpCameraForward(Vector3.up, pose.forward);
                Xr.MoveCameraToWorldLocation(pose.position + Vector3.up * Xr.CameraInOriginSpaceHeight);
                // Auto sync transforms is off: without this the rig's CharacterController would start its
                // next Move from the old physics position and put the player back.
                Physics.SyncTransforms();
            }
            else
            {
                Pc.Teleport(pose);
            }
        }

        /// <summary>Advances the fade and the trip, and updates the current node (called by Update).</summary>
        public void Tick(float deltaTime)
        {
            var step = deltaTime / FadeSeconds;
            if (phase == Phase.Out)
            {
                if (Fade != null) Fade.Alpha += step;
                if (Fade == null || Fade.Alpha >= 1f)
                {
                    if (targetPose.HasValue) MoveNow(targetPose.Value);
                    else MoveNow(target);
                    phase = Phase.In;
                }
                return;
            }
            if (phase == Phase.In)
            {
                if (Fade != null) Fade.Alpha -= step;
                if (Fade == null || Fade.Alpha <= 0f) phase = Phase.Idle;
                return;
            }

            if (Pc == null && Xr == null) return;
            CurrentNode = NodeLocator.Current(Head.position, nodes.Values);
            if (CurrentNode != null) Visited?.Add(CurrentNode);
        }
    }
}
