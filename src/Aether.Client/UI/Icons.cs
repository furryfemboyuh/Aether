using System;
using UnityEngine;

namespace Aether.Client.UI
{
    /// <summary>Small monochrome icons drawn in code, so the client ships no image assets and needs no icon font.</summary>
    public static class Icons
    {
        private static Sprite? _star, _cross, _search, _diamond, _chevron;

        public static Sprite Star => _star != null ? _star : _star = Draw(48, (x, y) => InStar(x, y, 0.5f, 0.52f, 0.48f, 0.2f));
        public static Sprite Cross => _cross != null ? _cross : _cross = Draw(48, (x, y) =>
            Segment(x, y, 0.24f, 0.24f, 0.76f, 0.76f) < 0.055f || Segment(x, y, 0.24f, 0.76f, 0.76f, 0.24f) < 0.055f);
        public static Sprite Search => _search != null ? _search : _search = Draw(48, (x, y) =>
        {
            var d = Mathf.Sqrt((x - 0.42f) * (x - 0.42f) + (y - 0.58f) * (y - 0.58f));
            return (d < 0.3f && d > 0.2f) || Segment(x, y, 0.62f, 0.38f, 0.86f, 0.14f) < 0.055f;
        });
        /// <summary>The AETHER mark: a diamond with a smaller diamond cut out below centre.</summary>
        public static Sprite Diamond => _diamond != null ? _diamond : _diamond = Draw(64, (x, y) =>
        {
            var outer = Mathf.Abs(x - 0.5f) + Mathf.Abs(y - 0.5f) < 0.48f;
            var inner = Mathf.Abs(x - 0.5f) + Mathf.Abs(y - 0.36f) < 0.2f;
            return outer && !inner;
        });
        public static Sprite Chevron => _chevron != null ? _chevron : _chevron = Draw(48, (x, y) =>
            Segment(x, y, 0.38f, 0.22f, 0.66f, 0.5f) < 0.055f || Segment(x, y, 0.66f, 0.5f, 0.38f, 0.78f) < 0.055f);

        /// <summary>Rasterises a shape given as a predicate over 0..1 coordinates (y up), with 4x4 supersampling.</summary>
        private static Sprite Draw(int size, Func<float, float, bool> inside)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
            var px = new Color32[size * size];
            const int ss = 4;
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var hits = 0;
                for (var sy = 0; sy < ss; sy++)
                for (var sx = 0; sx < ss; sx++)
                    if (inside((x + (sx + 0.5f) / ss) / size, (y + (sy + 0.5f) / ss) / size)) hits++;
                px[y * size + x] = new Color32(255, 255, 255, (byte)(255 * hits / (ss * ss)));
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private static float Segment(float px, float py, float ax, float ay, float bx, float by)
        {
            var dx = bx - ax; var dy = by - ay;
            var t = Mathf.Clamp01(((px - ax) * dx + (py - ay) * dy) / (dx * dx + dy * dy));
            var cx = ax + t * dx - px; var cy = ay + t * dy - py;
            return Mathf.Sqrt(cx * cx + cy * cy);
        }

        private static bool InStar(float x, float y, float cx, float cy, float outer, float inner)
        {
            // Even-odd test against the ten-vertex star polygon.
            var insideShape = false;
            for (int i = 0, j = 9; i < 10; j = i++)
            {
                Vertex(i, cx, cy, outer, inner, out var xi, out var yi);
                Vertex(j, cx, cy, outer, inner, out var xj, out var yj);
                if ((yi > y) != (yj > y) && x < (xj - xi) * (y - yi) / (yj - yi) + xi) insideShape = !insideShape;
            }
            return insideShape;
        }

        private static void Vertex(int i, float cx, float cy, float outer, float inner, out float x, out float y)
        {
            var angle = Mathf.PI / 2f + i * Mathf.PI / 5f;
            var r = i % 2 == 0 ? outer : inner;
            x = cx + Mathf.Cos(angle) * r;
            y = cy + Mathf.Sin(angle) * r;
        }
    }
}
