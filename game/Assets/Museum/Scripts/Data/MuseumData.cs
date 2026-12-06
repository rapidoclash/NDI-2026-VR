using System.Collections.Generic;

// Shape of the museum content, as in src/data/schema.ts (museum.json and rooms/<id>.json).
// Only MuseumLoader creates these objects; nothing else reads the JSON files.
namespace Museum.Data
{
    public class Meta
    {
        public string Title { get; set; }
        public string Subtitle { get; set; }
        public string StartNode { get; set; }
    }

    public class MuseumIndex
    {
        public Meta Meta { get; set; }
        public List<string> Rooms { get; set; } = new List<string>();
    }

    public class PlanPoint
    {
        public float X { get; set; }
        public float Y { get; set; }
    }

    /// <summary>Direction in degrees: yaw 0 = top of the plan, clockwise; pitch 0 = horizon.</summary>
    public class Angle
    {
        public float Yaw { get; set; }
        public float Pitch { get; set; }
    }

    public class Link
    {
        public string To { get; set; }
        public float? Yaw { get; set; }
        public float Pitch { get; set; } = -5f;
    }

    public class Marker
    {
        public string Item { get; set; }
        public float Yaw { get; set; }
        public float Pitch { get; set; }
    }

    public class Node
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Panorama { get; set; }
        public PlanPoint Plan { get; set; }
        public List<Link> Links { get; set; } = new List<Link>();
        public List<Marker> Markers { get; set; } = new List<Marker>();
        public List<Marker> Visible { get; set; } = new List<Marker>();
        public Angle SlotMachine { get; set; }
        /// <summary>Set by the loader: the room file the node came from.</summary>
        public string RoomId { get; set; }
    }

    public class Item
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public int Year { get; set; }
        public string Authors { get; set; }
        public string Summary { get; set; }
        public string Anecdote { get; set; }
        /// <summary>Site path such as /images/energie/x.webp, or null when there is no picture.</summary>
        public string Image { get; set; }
        /// <summary>Internal ("reel" or "fiction"): never displayed.</summary>
        public string Source { get; set; }
        /// <summary>Set by the loader: the room file the item came from.</summary>
        public string RoomId { get; set; }
    }

    public class Room
    {
        public string Id { get; set; }
        public string Kind { get; set; }
        public string Name { get; set; }
        public string Tagline { get; set; }
        public string Color { get; set; }
        public string EntryNode { get; set; }
        public List<Node> Nodes { get; set; } = new List<Node>();
        public List<Item> Items { get; set; } = new List<Item>();
    }
}
