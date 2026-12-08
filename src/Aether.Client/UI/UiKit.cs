using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Aether.Client.UI
{
    /// <summary>
    /// An interactive rectangle. AETHER does its own hit-testing against these instead of
    /// using Unity's EventSystem, so the same code serves the VR ray, the fingertip and the
    /// desktop mouse, and the game's own input handling is left untouched.
    /// </summary>
    public sealed class Hitbox : MonoBehaviour
    {
        public Action? Click;
        public Action<bool>? Hover;
        /// <summary>Called while pressed, with the pointer's horizontal position across the rect (0..1).</summary>
        public Action<float>? Drag;
        /// <summary>If set, the hitbox only reacts where this rect also contains the pointer (scroll views).</summary>
        public RectTransform? Clip;
        public RectTransform Rect => (RectTransform)transform;
    }

    /// <summary>Time-based tweens driven by the host's Update. Respects the "animations" preference.</summary>
    public static class Anim
    {
        private sealed class Tween { public object Key = null!; public float Elapsed, Duration; public Action<float> Step = null!; }
        private static readonly List<Tween> Active = new List<Tween>();

        /// <summary>Runs <paramref name="step"/> with an eased 0..1 value. A new tween with the same key replaces the old one.</summary>
        public static void Run(object key, float duration, Action<float> step)
        {
            Active.RemoveAll(t => ReferenceEquals(t.Key, key) || Equals(t.Key, key));
            if (!Theme.Animations || duration <= 0f) { step(1f); return; }
            step(0f);
            Active.Add(new Tween { Key = key, Duration = duration, Step = step });
        }

        public static void Tick(float dt)
        {
            for (var i = Active.Count - 1; i >= 0; i--)
            {
                var t = Active[i];
                t.Elapsed += dt;
                var x = Mathf.Clamp01(t.Elapsed / t.Duration);
                var done = x >= 1f;
                if (done) Active.RemoveAt(i);
                // The target may have been destroyed by a rebuild; a tween must never break the frame.
                // A destroyed Unity object throws MissingReferenceException in the editor but a plain
                // NullReferenceException in a player build, so both mean "target gone": drop the tween.
                try { t.Step(1f - Mathf.Pow(1f - x, 3f)); }
                catch (Exception ex)
                {
                    if (!done) Active.Remove(t);
                    if (!(ex is MissingReferenceException) && !(ex is NullReferenceException))
                        Aether.Runtime.Logging.Log.Error("Anim", "An animation step failed and was dropped.", ex);
                }
            }
        }

        public static void Clear() => Active.Clear();
    }

    /// <summary>Builds UI elements in code. Layout is absolute, measured from the parent's top-left corner.</summary>
    public static class UiKit
    {
        private const int CornerPixels = 24;
        private static Sprite? _rounded, _circle, _gradient, _hue, _glow;

        /// <summary>A white rounded rectangle, 9-sliced so any size keeps crisp corners.</summary>
        public static Sprite Rounded => _rounded != null ? _rounded : _rounded = MakeRounded();
        public static Sprite Circle => _circle != null ? _circle : _circle = MakeCircle();
        /// <summary>White on the left fading to transparent-white weighting on the right; tint two stacked images for a gradient.</summary>
        public static Sprite FadeRight => _gradient != null ? _gradient : _gradient = MakeFade();
        public static Sprite Hue => _hue != null ? _hue : _hue = MakeHue();
        public static Sprite Glow => _glow != null ? _glow : _glow = MakeGlow();

        private static Texture2D NewTexture(int w, int h)
            => new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };

        private static Sprite MakeRounded()
        {
            const int size = CornerPixels * 2 + 4;
            var tex = NewTexture(size, size);
            var px = new Color32[size * size];
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var cx = Mathf.Clamp(x + 0.5f, CornerPixels, size - CornerPixels);
                var cy = Mathf.Clamp(y + 0.5f, CornerPixels, size - CornerPixels);
                var d = Mathf.Sqrt((x + 0.5f - cx) * (x + 0.5f - cx) + (y + 0.5f - cy) * (y + 0.5f - cy));
                var a = Mathf.Clamp01(CornerPixels - d);
                px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
            tex.SetPixels32(px); tex.Apply(false, true);
            var b = CornerPixels;
            return UnityEngine.Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(b, b, b, b));
        }

        private static Sprite MakeCircle()
        {
            const int size = 64;
            var tex = NewTexture(size, size);
            var px = new Color32[size * size];
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(size / 2f, size / 2f));
                px[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(size / 2f - d) * 255f));
            }
            tex.SetPixels32(px); tex.Apply(false, true);
            return UnityEngine.Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite MakeGlow()
        {
            const int size = 64;
            var tex = NewTexture(size, size);
            var px = new Color32[size * size];
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(size / 2f, size / 2f)) / (size / 2f);
                var a = Mathf.Clamp01(1f - d);
                px[y * size + x] = new Color32(255, 255, 255, (byte)(a * a * 255f));
            }
            tex.SetPixels32(px); tex.Apply(false, true);
            return UnityEngine.Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite MakeFade()
        {
            const int w = 64;
            var tex = NewTexture(w, 1);
            var px = new Color32[w];
            for (var x = 0; x < w; x++) px[x] = new Color32(255, 255, 255, (byte)(255f * x / (w - 1)));
            tex.SetPixels32(px); tex.Apply(false, true);
            return UnityEngine.Sprite.Create(tex, new Rect(0, 0, w, 1), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite MakeHue()
        {
            const int w = 128;
            var tex = NewTexture(w, 1);
            var px = new Color32[w];
            for (var x = 0; x < w; x++) px[x] = Color.HSVToRGB(x / (float)(w - 1), 0.62f, 1f);
            tex.SetPixels32(px); tex.Apply(false, true);
            return UnityEngine.Sprite.Create(tex, new Rect(0, 0, w, 1), new Vector2(0.5f, 0.5f), 100f);
        }

        /// <summary>An empty rect placed at (x, y) from the parent's top-left, y growing downward.</summary>
        public static RectTransform Box(Transform parent, string name, float x, float y, float w, float h)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            Place(rt, x, y, w, h);
            return rt;
        }

        public static void Place(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
            rt.localRotation = Quaternion.identity;
            rt.localScale = Vector3.one;
        }

        public static Image Panel(Transform parent, string name, float x, float y, float w, float h, Color color, float radius = 12f)
        {
            var rt = Box(parent, name, x, y, w, h);
            var image = rt.gameObject.AddComponent<Image>();
            image.raycastTarget = false;
            image.color = color;
            if (radius > 0f)
            {
                image.sprite = Rounded;
                image.type = Image.Type.Sliced;
                image.pixelsPerUnitMultiplier = CornerPixels / Mathf.Min(radius, Mathf.Min(w, h) / 2f);
            }
            return image;
        }

        public static Image Icon(Transform parent, string name, Sprite sprite, float x, float y, float w, float h, Color color)
        {
            var rt = Box(parent, name, x, y, w, h);
            var image = rt.gameObject.AddComponent<Image>();
            image.raycastTarget = false;
            image.sprite = sprite;
            image.color = color;
            return image;
        }

        /// <summary>A horizontal two-colour gradient bar (base colour with a fading overlay).</summary>
        public static RectTransform Gradient(Transform parent, string name, float x, float y, float w, float h, Color from, Color to, float radius = 0f)
        {
            var baseImage = Panel(parent, name, x, y, w, h, from, radius);
            if (radius > 0f) baseImage.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            var overlay = Icon(baseImage.transform, "to", FadeRight, 0, 0, w, h, to);
            overlay.type = Image.Type.Simple;
            return baseImage.rectTransform;
        }

        public static TextMeshProUGUI Label(Transform parent, string text, float x, float y, float w, float h, float size, Color color,
            TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft, bool bold = false, bool wrap = false)
        {
            var rt = Box(parent, "label", x, y, w, h);
            var tmp = rt.gameObject.AddComponent<TextMeshProUGUI>();
            var font = Theme.Font;
            if (font != null) tmp.font = font;
            tmp.raycastTarget = false;
            tmp.richText = false;
            tmp.fontSize = size;
            tmp.color = color;
            tmp.alignment = align;
            tmp.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
            tmp.textWrappingMode = wrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            tmp.overflowMode = wrap ? TextOverflowModes.Truncate : TextOverflowModes.Ellipsis;
            tmp.text = text;
            return tmp;
        }

        public static Hitbox Hit(Component target, Action? click = null, RectTransform? clip = null)
        {
            var hit = target.gameObject.AddComponent<Hitbox>();
            hit.Click = click;
            hit.Clip = clip;
            return hit;
        }

        /// <summary>A rounded button with a label. Brightens on hover.</summary>
        public static Hitbox Button(Transform parent, string text, float x, float y, float w, float h, Action click, Color? fill = null, Color? textColor = null, float size = 20f, RectTransform? clip = null)
        {
            var normal = fill ?? Theme.Current.PanelHigh;
            var image = Panel(parent, "button", x, y, w, h, normal, Mathf.Min(10f, h / 2f));
            Label(image.transform, text, 0, 0, w, h, size, textColor ?? Theme.Current.Text, TextAlignmentOptions.Center);
            var hit = Hit(image, click, clip);
            hit.Hover = over => { if (image != null) image.color = over ? Color.Lerp(normal, Color.white, 0.12f) : normal; };
            return hit;
        }

        /// <summary>A pill switch. Returns a setter that animates it to a state.</summary>
        public static Action<bool> Switch(Transform parent, float x, float y, bool on, Action click, RectTransform? clip = null)
        {
            const float w = 46f, h = 26f;
            var track = Panel(parent, "switch", x, y, w, h, on ? Theme.Accent : Theme.Current.Stroke, h / 2f);
            var knob = Icon(track.transform, "knob", Circle, on ? w - h + 3f : 3f, 3f, h - 6f, h - 6f, Color.white);
            Hit(track, click, clip);
            var state = on;
            return value =>
            {
                if (track == null || knob == null || value == state) return;
                state = value;
                var fromX = knob.rectTransform.anchoredPosition.x;
                var toX = value ? w - h + 3f : 3f;
                var fromColor = track.color;
                var toColor = value ? Theme.Accent : Theme.Current.Stroke;
                Anim.Run(track, 0.14f, t =>
                {
                    knob.rectTransform.anchoredPosition = new Vector2(Mathf.Lerp(fromX, toX, t), -3f);
                    track.color = Color.Lerp(fromColor, toColor, t);
                });
            };
        }

        /// <summary>A draggable slider. <paramref name="changed"/> receives 0..1 while dragging; the returned setter moves it.</summary>
        public static Action<float> Slider(Transform parent, float x, float y, float w, float value01, Action<float> changed, RectTransform? clip = null, Sprite? trackSprite = null)
        {
            const float h = 28f, bar = 6f;
            var area = Box(parent, "slider", x, y, w, h);
            Image track;
            if (trackSprite != null) track = Icon(area, "track", trackSprite, 0, (h - bar) / 2f, w, bar, Color.white);
            else track = Panel(area, "track", 0, (h - bar) / 2f, w, bar, Theme.Current.Stroke, bar / 2f);
            var fill = trackSprite != null ? null : Panel(area, "fill", 0, (h - bar) / 2f, Mathf.Max(bar, w * value01), bar, Theme.Accent, bar / 2f);
            var knob = Icon(area, "knob", Circle, 0, (h - 18f) / 2f, 18f, 18f, Color.white);
            Action<float> set = v =>
            {
                if (knob == null) return;
                v = Mathf.Clamp01(v);
                knob.rectTransform.anchoredPosition = new Vector2(v * (w - 18f), -(h - 18f) / 2f);
                if (fill != null) fill.rectTransform.sizeDelta = new Vector2(Mathf.Max(bar, v * w), bar);
            };
            set(value01);
            var hit = Hit(area, null, clip);
            hit.Drag = v => { set(v); changed(Mathf.Clamp01(v)); };
            _ = track;
            return set;
        }

        public static void Clear(Transform parent)
        {
            for (var i = parent.childCount - 1; i >= 0; i--)
            {
                var child = parent.GetChild(i).gameObject;
                child.SetActive(false);
                UnityEngine.Object.Destroy(child);
            }
        }
    }
}
