using System;
using System.Globalization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Museum.Live
{
    /// <summary>An order of the visit's channel: <c>move</c>, <c>open</c> or <c>slot</c> (ids as in the museum data).</summary>
    public class GuideCommand
    {
        public string Type;
        public string Node;
        public string Item;
        public string Room;
        /// <summary>The <c>lookAt.yaw</c> of the order, in the data's frame; null when the order has none.</summary>
        public float? LookYaw;
    }

    /// <summary>JSON of the live visit API (docs/server.md).</summary>
    public static class LiveMessages
    {
        /// <summary>The command of a <c>command</c> event; null for an unknown type or malformed JSON.</summary>
        public static GuideCommand ParseCommand(string json)
        {
            var o = Parse(json);
            var type = (string)o?["type"];
            if (type != "move" && type != "open" && type != "slot") return null;
            var look = o["lookAt"] as JObject;
            return new GuideCommand
            {
                Type = type,
                Node = (string)o["node"],
                Item = (string)o["item"],
                Room = (string)o["room"],
                LookYaw = look?["yaw"] != null ? (float?)look["yaw"] : null,
            };
        }

        /// <summary>Body of <c>PUT /api/visits/:code/view</c>; yaw clamped to [-180, 180] and rounded to 0.1.</summary>
        public static string ViewJson(string node, string item, float? yaw)
        {
            var y = yaw.HasValue
                ? (Math.Round(Mathf.Clamp(yaw.Value, -180f, 180f), 1)).ToString("0.0", CultureInfo.InvariantCulture)
                : "null";
            return $"{{\"node\":{JsonConvert.ToString(node)},\"item\":{(item == null ? "null" : JsonConvert.ToString(item))},\"yaw\":{y}}}";
        }

        /// <summary>The code of a visit from <c>POST /api/visits</c> or <c>GET /api/visits/:code</c>; null if absent.</summary>
        public static string CreatedCode(string json) => (string)Parse(json)?["code"];

        static JObject Parse(string json)
        {
            try { return JObject.Parse(json); }
            catch (JsonException) { return null; }
        }
    }
}
