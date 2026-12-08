using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace Museum.Data
{
    public class MuseumDataException : Exception
    {
        public MuseumDataException(string message, Exception inner = null) : base(message, inner) { }
    }

    /// <summary>The whole museum: rooms in museum.json order, with lookups by id.</summary>
    public class MuseumContent
    {
        readonly Dictionary<string, Room> rooms;
        readonly Dictionary<string, Node> nodes;
        readonly Dictionary<string, Item> items;

        public Meta Meta { get; }
        public IReadOnlyList<Room> Rooms { get; }

        public MuseumContent(Meta meta, List<Room> rooms)
        {
            Meta = meta;
            Rooms = rooms;
            this.rooms = rooms.ToDictionary(r => r.Id);
            nodes = rooms.SelectMany(r => r.Nodes).ToDictionary(n => n.Id);
            items = rooms.SelectMany(r => r.Items).ToDictionary(i => i.Id);
        }

        public Room GetRoom(string id) => id != null && rooms.TryGetValue(id, out var r) ? r : null;
        public Node GetNode(string id) => id != null && nodes.TryGetValue(id, out var n) ? n : null;
        public Item GetItem(string id) => id != null && items.TryGetValue(id, out var i) ? i : null;
    }

    /// <summary>Only reader of the museum JSON (copied from src/data by the Blender export).</summary>
    public static class MuseumLoader
    {
        static readonly JsonSerializerSettings Settings = new JsonSerializerSettings
        {
            MissingMemberHandling = MissingMemberHandling.Ignore,
            NullValueHandling = NullValueHandling.Include,
        };

        /// <param name="readText">Returns the JSON of "museum" or "rooms/&lt;id&gt;", or null when missing.</param>
        public static MuseumContent Load(Func<string, string> readText)
        {
            var index = Parse<MuseumIndex>(readText, "museum");
            if (index.Meta == null || index.Rooms.Count == 0)
                throw new MuseumDataException("museum: meta or rooms missing");

            var rooms = new List<Room>();
            foreach (var id in index.Rooms)
            {
                var room = Parse<Room>(readText, "rooms/" + id);
                if (room.Id != id)
                    throw new MuseumDataException($"rooms/{id}: the file describes room \"{room.Id}\"");
                foreach (var node in room.Nodes) node.RoomId = id;
                foreach (var item in room.Items) item.RoomId = id;
                rooms.Add(room);
            }

            try
            {
                return new MuseumContent(index.Meta, rooms);
            }
            catch (ArgumentException e)
            {
                throw new MuseumDataException("duplicate room, node or item id", e);
            }
        }

        public static MuseumContent LoadFromResources() =>
            Load(name => Resources.Load<TextAsset>("Data/" + name)?.text);

        static T Parse<T>(Func<string, string> readText, string name)
        {
            var text = readText(name);
            if (text == null)
                throw new MuseumDataException($"{name}: file missing");
            try
            {
                return JsonConvert.DeserializeObject<T>(text, Settings)
                       ?? throw new MuseumDataException($"{name}: empty file");
            }
            catch (JsonException e)
            {
                throw new MuseumDataException($"{name}: {e.Message}", e);
            }
        }
    }
}
