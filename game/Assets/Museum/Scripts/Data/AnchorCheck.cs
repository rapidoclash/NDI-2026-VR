using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace Museum.Data
{
    /// <summary>One named empty of a room GLB: item:&lt;id&gt;, node:&lt;id&gt; or slot.</summary>
    public class Anchor
    {
        public string Kind { get; set; }
        public string Id { get; set; }
        public string Room { get; set; }
        /// <summary>Blender world coordinates: metres, Z up.</summary>
        public float[] Position { get; set; }
        /// <summary>Degrees, 0 = top of the plan, clockwise.</summary>
        public float Yaw { get; set; }
    }

    public class RoomAnchors
    {
        public List<Anchor> Anchors { get; set; } = new List<Anchor>();
        /// <summary>Items the generator found no room for.</summary>
        public List<string> Skipped { get; set; } = new List<string>();
    }

    /// <summary>Rooms/anchors.json, written by blender/export_game.py.</summary>
    public class AnchorsFile
    {
        public Dictionary<string, RoomAnchors> Rooms { get; set; } = new Dictionary<string, RoomAnchors>();

        public static AnchorsFile Parse(string json) => JsonConvert.DeserializeObject<AnchorsFile>(json);

        /// <summary>Editor only: reads Assets/Museum/Rooms/anchors.json.</summary>
        public static AnchorsFile LoadFromAssets() =>
            Parse(File.ReadAllText(Path.Combine(Application.dataPath, "Museum", "Rooms", "anchors.json")));
    }

    /// <summary>Compares the exported anchors with the museum content.</summary>
    public static class AnchorCheck
    {
        /// <summary>Moving parts of the slot machine, exported as slot:&lt;part&gt; beside the slot anchor.</summary>
        public static readonly IReadOnlyList<string> SlotParts = new[] { "lever", "reel-0", "reel-1", "reel-2" };

        public static IReadOnlyList<string> Problems(MuseumContent content, AnchorsFile anchors)
        {
            var problems = new List<string>();
            foreach (var room in content.Rooms)
            {
                if (!anchors.Rooms.TryGetValue(room.Id, out var exported))
                {
                    problems.Add($"room \"{room.Id}\" was not exported");
                    continue;
                }
                var ids = new HashSet<(string, string)>(exported.Anchors.Select(a => (a.Kind, a.Id)));

                foreach (var node in room.Nodes.Where(n => !ids.Contains(("node", n.Id))))
                    problems.Add($"node \"{node.Id}\" has no anchor");

                foreach (var item in room.Items.Where(i => !ids.Contains(("item", i.Id))))
                    problems.Add(exported.Skipped.Contains(item.Id)
                        ? $"item \"{item.Id}\" has no anchor (skipped by the export)"
                        : $"item \"{item.Id}\" has no anchor");

                foreach (var a in exported.Anchors)
                {
                    if (a.Kind == "item" && !room.Items.Any(i => i.Id == a.Id))
                        problems.Add($"anchor item:\"{a.Id}\" has no item in the data");
                    else if (a.Kind == "node" && !room.Nodes.Any(n => n.Id == a.Id))
                        problems.Add($"anchor node:\"{a.Id}\" has no node in the data");
                }

                if (room.Nodes.Any(n => n.SlotMachine != null) && !ids.Contains(("slot", null)))
                    problems.Add($"room \"{room.Id}\" has no slot anchor");

                // Slot machine parts: if the room has a slot anchor, it must have all four parts
                if (ids.Contains(("slot", null)))
                {
                    foreach (var part in SlotParts)
                    {
                        if (!ids.Contains(("slot", part)))
                            problems.Add($"room \"{room.Id}\" has a slot but no slot:{part} anchor");
                    }
                }
                // Orphan slot parts in a room without a slot anchor
                foreach (var a in exported.Anchors)
                {
                    if (a.Kind == "slot" && a.Id != null && !ids.Contains(("slot", null)))
                        problems.Add($"anchor slot:\"{a.Id}\" has no slot");
                }
            }

            foreach (var id in anchors.Rooms.Keys.Where(id => content.GetRoom(id) == null))
                problems.Add($"room \"{id}\" was exported but is not in the data");
            return problems;
        }
    }
}
