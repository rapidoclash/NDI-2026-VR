using UnityEngine;

namespace Museum.Plan
{
    /// <summary>Disc, ring and arrow sprites of the plan, drawn once at run time (no image asset).</summary>
    static class PlanShapes
    {
        const int Size = 128;
        static Sprite disc, ring, arrow;

        public static Sprite Disc => disc != null ? disc : disc = Make("PlanDisc", (x, y) => Coverage(Mathf.Sqrt(x * x + y * y), 0, 1));
        /// <summary>A ring whose stroke is 0.2 of its radius (outer edge at the sprite's edge).</summary>
        public static Sprite Ring => ring != null ? ring : ring = Make("PlanRing", (x, y) => Coverage(Mathf.Sqrt(x * x + y * y), 0.8f, 1));
        /// <summary>A triangle pointing up.</summary>
        public static Sprite Arrow => arrow != null ? arrow : arrow = Make("PlanArrow", (x, y) =>
            y >= -0.8f && y <= 0.9f && Mathf.Abs(x) <= (0.9f - y) * 0.45f ? 1 : 0);

        static float Coverage(float r, float inner, float outer)
        {
            const float soft = 2f / Size;
            return Mathf.Clamp01((outer - r) / soft) * Mathf.Clamp01((r - inner) / soft + (inner <= 0 ? 1 : 0));
        }

        static Sprite Make(string name, System.Func<float, float, float> alpha)
        {
            var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false)
                { name = name, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            var pixels = new Color32[Size * Size];
            for (var j = 0; j < Size; j++)
            for (var i = 0; i < Size; i++)
            {
                var x = (i + 0.5f) / Size * 2 - 1;
                var y = (j + 0.5f) / Size * 2 - 1;
                pixels[j * Size + i] = new Color32(255, 255, 255, (byte)(alpha(x, y) * 255));
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            var sprite = Sprite.Create(texture, new Rect(0, 0, Size, Size), new Vector2(0.5f, 0.5f), Size);
            sprite.name = name;
            sprite.hideFlags = HideFlags.DontSave;
            return sprite;
        }
    }
}
