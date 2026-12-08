using Museum.Data;
using UnityEngine;

namespace Museum.World
{
    /// <summary>
    /// Blender world (metres, Z up, as in anchors.json) to Unity world, as the room GLBs are
    /// imported: the Blender glTF exporter turns (x, y, z) into (x, z, -y), glTFast then
    /// mirrors X. Yaw follows the museum data: degrees, 0 = top of the plan, clockwise.
    /// </summary>
    public static class Coordinates
    {
        public static Vector3 FromBlender(float[] p) => new Vector3(-p[0], p[2], -p[1]);

        /// <summary>Horizontal unit direction of a yaw of the data.</summary>
        public static Vector3 YawDirection(float yawDeg)
        {
            var r = yawDeg * Mathf.Deg2Rad;
            return FromBlender(new[] { Mathf.Sin(r), Mathf.Cos(r), 0f });
        }

        /// <summary>Resources path of an item picture ("Images/&lt;room&gt;/&lt;item&gt;"), or null.</summary>
        public static string PictureResource(Item item)
        {
            if (string.IsNullOrEmpty(item.Image)) return null;
            var path = item.Image.TrimStart('/');
            path = path.Substring("images/".Length);
            var dot = path.LastIndexOf('.');
            return "Images/" + (dot < 0 ? path : path.Substring(0, dot));
        }
    }
}
