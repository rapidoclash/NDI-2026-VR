using System;
using System.Collections.Generic;
using System.Linq;
using Museum.Data;
using UnityEngine;

namespace Museum.Plan
{
    /// <summary>A position of the museum on the plan (plan units: 0-100, y down).</summary>
    public class PlanDot
    {
        public string NodeId { get; }
        public string RoomId { get; }
        public Vector2 Position { get; }
        public Color Color { get; }
        public PlanDot(string nodeId, string roomId, Vector2 position, Color color) =>
            (NodeId, RoomId, Position, Color) = (nodeId, roomId, position, color);
    }

    /// <summary>A passage between two positions, drawn once whichever way the data lists it.</summary>
    public class PlanLine
    {
        public string From { get; }
        public string To { get; }
        public Vector2 A { get; }
        public Vector2 B { get; }
        public Color Color { get; }
        public bool BetweenRooms { get; }
        public PlanLine(string from, string to, Vector2 a, Vector2 b, Color color, bool betweenRooms) =>
            (From, To, A, B, Color, BetweenRooms) = (from, to, a, b, color, betweenRooms);
    }

    /// <summary>A room name; <see cref="Alignment"/> says which side of <see cref="Position"/> the text sits on.</summary>
    public class PlanLabel
    {
        public string RoomId { get; }
        public string Text { get; }
        public Vector2 Position { get; }
        public TextAnchor Alignment { get; }
        public Color Color { get; }
        public PlanLabel(string roomId, string text, Vector2 position, TextAnchor alignment, Color color) =>
            (RoomId, Text, Position, Alignment, Color) = (roomId, text, position, alignment, color);
    }

    /// <summary>The soft area of a room: a disc around a single position, or a thick line through its positions.</summary>
    public class PlanArea
    {
        public string RoomId { get; }
        public IReadOnlyList<Vector2> Points { get; }
        public float Radius { get; }
        public Color Color { get; }
        public PlanArea(string roomId, IReadOnlyList<Vector2> points, float radius, Color color) =>
            (RoomId, Points, Radius, Color) = (roomId, points, radius, color);
    }

    /// <summary>
    /// What the museum plan shows, from the data only, laid out as the site's plan (src/ui/plan.ts):
    /// rooms as soft areas, passages, room names pushed out of the ring, one dot per position.
    /// </summary>
    public class PlanModel
    {
        /// <summary>Drawing area in plan units, as the site's view box "-12 -2 124 104".</summary>
        public static readonly Rect ViewBox = new Rect(-12, -2, 124, 104);
        public static readonly Vector2 Centre = new Vector2(50, 50);
        public static readonly Color DoorColor = new Color32(0x9a, 0x93, 0x89, 0xff);
        const float LabelSpread = 1.42f, SideLabelGap = 4.5f, HallLabelDrop = 6.5f;
        const float HallRadius = 9f, RoomRadius = 5f, RoomStroke = 10f;

        readonly MuseumContent content;
        public IReadOnlyList<PlanDot> Dots { get; }
        public IReadOnlyList<PlanLine> Lines { get; }
        public IReadOnlyList<PlanLabel> Labels { get; }
        public IReadOnlyList<PlanArea> Areas { get; }

        PlanModel(MuseumContent content, List<PlanDot> dots, List<PlanLine> lines, List<PlanLabel> labels, List<PlanArea> areas)
        {
            this.content = content;
            (Dots, Lines, Labels, Areas) = (dots, lines, labels, areas);
        }

        public static PlanModel From(MuseumContent content)
        {
            var dots = new List<PlanDot>();
            var areas = new List<PlanArea>();
            var labels = new List<PlanLabel>();
            foreach (var room in content.Rooms)
            {
                var color = ColorOf(room);
                var points = room.Nodes.Select(At).ToList();
                dots.AddRange(room.Nodes.Select(n => new PlanDot(n.Id, room.Id, At(n), color)));
                var single = points.Count == 1;
                areas.Add(new PlanArea(room.Id, points,
                    single ? (room.Kind == "hall" ? HallRadius : RoomRadius) : RoomStroke / 2, color));
                labels.Add(Label(room, points, color));
            }

            var lines = new List<PlanLine>();
            var drawn = new HashSet<string>();
            foreach (var node in content.Rooms.SelectMany(r => r.Nodes))
            foreach (var link in node.Links)
            {
                var target = content.GetNode(link.To);
                var key = string.CompareOrdinal(node.Id, link.To) < 0 ? node.Id + "|" + link.To : link.To + "|" + node.Id;
                if (target == null || !drawn.Add(key)) continue;
                var between = target.RoomId != node.RoomId;
                lines.Add(new PlanLine(node.Id, target.Id, At(node), At(target),
                    between ? DoorColor : ColorOf(content.GetRoom(node.RoomId)), between));
            }
            return new PlanModel(content, dots, lines, labels, areas);
        }

        /// <summary>"&lt;room&gt; · &lt;position&gt;" for a node, empty for none or an unknown one.</summary>
        public string Caption(string nodeId)
        {
            var node = content.GetNode(nodeId);
            return node == null ? "" : $"{content.GetRoom(node.RoomId).Name} · {node.Name}";
        }

        static PlanLabel Label(Room room, List<Vector2> points, Color color)
        {
            var c = points.Aggregate(Vector2.zero, (s, p) => s + p) / points.Count;
            var distance = Vector2.Distance(c, Centre);
            if (distance < 5) return new PlanLabel(room.Id, room.Name, new Vector2(c.x, c.y + HallLabelDrop), TextAnchor.MiddleCenter, color);
            var side = (c.x - Centre.x) / distance;
            if (side < -0.8f)
                return new PlanLabel(room.Id, room.Name, new Vector2(points.Min(p => p.x) - SideLabelGap, c.y), TextAnchor.MiddleRight, color);
            if (side > 0.8f)
                return new PlanLabel(room.Id, room.Name, new Vector2(points.Max(p => p.x) + SideLabelGap, c.y), TextAnchor.MiddleLeft, color);
            return new PlanLabel(room.Id, room.Name, Centre + (c - Centre) * LabelSpread, TextAnchor.MiddleCenter, color);
        }

        static Vector2 At(Node node) => new Vector2(node.Plan.X, node.Plan.Y);

        static Color ColorOf(Room room) =>
            ColorUtility.TryParseHtmlString(room.Color, out var c)
                ? c
                : throw new MuseumDataException($"room \"{room.Id}\": colour \"{room.Color}\" is not a colour");
    }
}
