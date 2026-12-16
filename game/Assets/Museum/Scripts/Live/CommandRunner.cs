using System.Linq;
using Museum.Plan;
using Museum.Sheets;
using Museum.Slot;
using Museum.World;
using UnityEngine;

namespace Museum.Live
{
    /// <summary>
    /// Carries out the guide's orders with the game's own pieces: <c>move</c> travels to the node (then faces
    /// <c>lookAt</c>), <c>open</c> travels and opens the item's sheet, <c>slot</c> plays the machine on the drawn room.
    /// One order waits at most (a new one replaces it) while a trip or a slot game runs; unknown ids are dropped.
    /// </summary>
    public class CommandRunner : MonoBehaviour
    {
        public NodeTravel Travel;
        public ExhibitInteractor Exhibits;
        public SlotMachine Slot;
        public VisitSession Session;

        GuideCommand pending;
        bool travelling;

        void Start()
        {
            if (Session != null) Session.Command += Run;
        }

        void Update() => Tick();

        /// <summary>Takes an order; it starts at the next <see cref="Tick"/> when nothing is running.</summary>
        public void Run(GuideCommand command)
        {
            if (command == null) return;
            Travel.EnsureReady();
            var content = Travel.Content;
            var known = command.Type switch
            {
                "move" => Travel.Nodes.Any(n => n.NodeId == command.Node),
                "open" => Travel.Nodes.Any(n => n.NodeId == command.Node) && content.GetItem(command.Item) != null,
                "slot" => Slot != null && Slot.Faces.Any(r => r.Id == command.Room),
                _ => false,
            };
            if (!known)
            {
                Debug.LogWarning($"[museum] unknown {command.Type} order: node {command.Node}, item {command.Item}, room {command.Room}");
                return;
            }
            pending = command;
            travelling = false;
        }

        public void Tick()
        {
            if (pending == null || Travel.Busy || (Slot != null && Slot.Game != null && Slot.Game.Busy)) return;
            var c = pending;
            if (c.Type == "slot")
            {
                pending = null;
                if (!Slot.Play(c.Room)) Debug.LogWarning($"[museum] the slot machine refused room {c.Room}");
                return;
            }
            if (Travel.CurrentNode != c.Node && !travelling)
            {
                travelling = Travel.GoTo(c.Node);
                if (!travelling) pending = null;
                return;
            }
            pending = null;
            travelling = false;
            var anchor = Travel.Nodes.First(n => n.NodeId == c.Node);
            if (c.LookYaw.HasValue)
            {
                var positions = FindObjectsByType<ExhibitAnchor>(FindObjectsInactive.Include).ToDictionary(a => a.ItemId, a => a.transform.position);
                var frame = YawFrame.For(Travel.Content.GetNode(c.Node), anchor.transform.position, positions);
                Travel.MoveNow(new Pose(anchor.transform.position, Quaternion.LookRotation(frame.ToWorld(c.LookYaw.Value), Vector3.up)));
            }
            if (c.Type == "open") Exhibits.Open(c.Item, Travel.Head.position);
        }
    }
}
