using System.Collections.Generic;
using System.Linq;
using Museum.Plan;
using Museum.Sheets;
using Museum.World;
using UnityEngine;

namespace Museum.Live
{
    /// <summary>
    /// Tells the server what the player sees (<c>PUT /api/visits/:code/view</c>): the current node, the open sheet and
    /// the view yaw in the data's frame, so the guide knows what "this" is. Sent when the node or the sheet changes and
    /// when the view settles after turning; identical views are skipped, one request at a time.
    /// </summary>
    public class ViewReporter : MonoBehaviour
    {
        /// <summary>The view must stay within <see cref="StillDegrees"/> this long to count as settled.</summary>
        public const float SettleSeconds = 0.5f, StillDegrees = 5f, TurnDegrees = 10f;

        public VisitSession Session;
        public NodeTravel Travel;
        public ExhibitInteractor Exhibits;

        readonly Dictionary<string, YawFrame> frames = new Dictionary<string, YawFrame>();
        Dictionary<string, Vector3> exhibitPositions;
        Vector3 stillDirection, settledDirection;
        float stillSince;
        string lastSent;
        bool sending;
        float retryAt;

        public static bool Differs(string sent, string view) => sent != view;

        void Start()
        {
            if (Session != null) Session.Connected += () => lastSent = null;
        }

        void Update()
        {
            if (Session == null || !Session.Online || sending || Time.unscaledTime < retryAt || Travel == null || Travel.Content == null) return;
            var node = Travel.CurrentNode ?? Travel.Content.Meta.StartNode;
            var head = Travel.Head;
            if (head == null || node == null) return;

            var direction = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (direction.sqrMagnitude < 1e-4f) return;
            if (Vector3.Angle(direction, stillDirection) > StillDegrees)
            {
                stillDirection = direction;
                stillSince = Time.unscaledTime;
            }
            if (settledDirection == Vector3.zero ||
                (Time.unscaledTime - stillSince >= SettleSeconds && Vector3.Angle(stillDirection, settledDirection) > TurnDegrees))
                settledDirection = stillDirection;

            var item = Exhibits != null && Exhibits.Panel != null ? Exhibits.Panel.ShownItemId : null;
            var view = LiveMessages.ViewJson(node, item, FrameOf(node).ToData(settledDirection));
            if (!Differs(lastSent, view)) return;
            sending = true;
            StartCoroutine(Session.Send("PUT", "/view", view, status =>
            {
                sending = false;
                if (status == 204) lastSent = view;
                else if (status == 404) Session.RestartAfterNotFound();
                else retryAt = Time.unscaledTime + Backoff.First;
            }));
        }

        YawFrame FrameOf(string nodeId)
        {
            if (frames.TryGetValue(nodeId, out var frame)) return frame;
            exhibitPositions ??= FindObjectsByType<ExhibitAnchor>(FindObjectsInactive.Include)
                .ToDictionary(a => a.ItemId, a => a.transform.position);
            var anchor = Travel.Nodes.FirstOrDefault(n => n.NodeId == nodeId);
            var node = Travel.Content.GetNode(nodeId);
            frame = anchor != null && node != null ? YawFrame.For(node, anchor.transform.position, exhibitPositions) : new YawFrame();
            frames[nodeId] = frame;
            return frame;
        }
    }
}
