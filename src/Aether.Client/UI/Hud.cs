using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Aether.Client.UI
{
    /// <summary>HUD placement preferences. Written by the HUD Layout module.</summary>
    public static class HudPrefs
    {
        public static readonly string[] Corners = { "Top left", "Top right", "Bottom left", "Bottom right" };
        public static string Corner = "Top left";
        public static float Scale = 1f;
        public static float Opacity = 0.85f;
        public static event Action? Changed;
        public static void Reset() { Corner = "Top left"; Scale = 1f; Opacity = 0.85f; }
        public static void RaiseChanged() => Changed?.Invoke();
    }

    /// <summary>
    /// A head-locked overlay for text read-outs, the crosshair and notifications.
    /// Modules add a line with <see cref="SetLine"/> and remove it when disabled.
    /// </summary>
    public sealed class Hud
    {
        private const float VrWidth = 800f, VrHeight = 500f, DesktopHeight = 900f, Margin = 24f;
        private float Width = VrWidth, Height = VrHeight;

        private sealed class Line { public int Order; public string Text = ""; }
        private sealed class ToastItem { public RectTransform Rect = null!; public CanvasGroup Group = null!; public float Age, Life; }

        private readonly SortedDictionary<string, Line> _lines = new SortedDictionary<string, Line>(StringComparer.Ordinal);
        private readonly List<ToastItem> _toasts = new List<ToastItem>();
        private readonly StringBuilder _builder = new StringBuilder(256);
        private readonly GameObject _root;
        private readonly RectTransform _canvas;
        private Image? _panel;
        private TextMeshProUGUI? _text;
        private Image? _crosshair;
        private bool _dirty = true;
        private Transform? _head;

        public float ToastSeconds = 3.5f;
        public bool ToastsEnabled = true;

        public Hud()
        {
            _root = new GameObject("AetherHud", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            UnityEngine.Object.DontDestroyOnLoad(_root);
            var canvas = _root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 5000;
            _canvas = (RectTransform)_root.transform;
            _canvas.sizeDelta = new Vector2(Width, Height);
            Theme.Changed += MarkDirty;
            HudPrefs.Changed += MarkDirty;
        }

        public void Dispose()
        {
            Theme.Changed -= MarkDirty;
            HudPrefs.Changed -= MarkDirty;
            if (_root != null) UnityEngine.Object.Destroy(_root);
        }

        private void MarkDirty() { _rebuild = true; _dirty = true; }
        private bool _rebuild = true;

        /// <summary>Adds or updates a read-out line. Lower <paramref name="order"/> is higher up.</summary>
        public void SetLine(string id, int order, string text)
        {
            if (_lines.TryGetValue(id, out var line))
            {
                if (line.Text == text) return;
                line.Text = text;
            }
            else _lines[id] = new Line { Order = order, Text = text };
            _dirty = true;
        }

        public void RemoveLine(string id)
        {
            if (_lines.Remove(id)) _dirty = true;
        }

        /// <summary>Shows or hides a centre dot. Size in HUD units; null hides it.</summary>
        public void SetCrosshair(float? size, Color color)
        {
            if (size == null)
            {
                if (_crosshair != null) _crosshair.gameObject.SetActive(false);
                return;
            }
            if (_crosshair == null) _crosshair = UiKit.Icon(_canvas, "crosshair", UiKit.Circle, 0, 0, 8, 8, color);
            _crosshair.gameObject.SetActive(true);
            _crosshair.color = color;
            UiKit.Place(_crosshair.rectTransform, (Width - size.Value) / 2f, (Height - size.Value) / 2f, size.Value, size.Value);
        }

        public void Toast(string title, string body)
        {
            if (!ToastsEnabled) return;
            const float w = 340f, h = 64f;
            var panel = UiKit.Panel(_canvas, "toast", (Width - w) / 2f, Margin, w, h, Theme.WithAlpha(Theme.Current.Panel, 0.96f), 12f);
            UiKit.Panel(panel.transform, "accent", 10, 12, 4, h - 24, Theme.Accent, 2f);
            UiKit.Label(panel.transform, title, 24, 8, w - 36, 24, 18, Theme.Current.Text, TextAlignmentOptions.MidlineLeft, true);
            UiKit.Label(panel.transform, body, 24, 32, w - 36, 22, 15, Theme.Current.TextDim);
            var group = panel.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            _toasts.Insert(0, new ToastItem { Rect = panel.rectTransform, Group = group, Life = Mathf.Max(1f, ToastSeconds) });
            while (_toasts.Count > 4)
            {
                var oldest = _toasts[_toasts.Count - 1];
                _toasts.RemoveAt(_toasts.Count - 1);
                if (oldest.Rect != null) UnityEngine.Object.Destroy(oldest.Rect.gameObject);
            }
        }

        public void Tick(Transform? head, float dt)
        {
            if (head == null) { _root.SetActive(false); return; }
            if (!_root.activeSelf) _root.SetActive(true);
            if (_head != head)
            {
                _head = head;
                _canvas.SetParent(head, false);
                _root.layer = head.gameObject.layer == 0 ? 0 : _root.layer;
            }
            const float distance = 0.75f;
            var camera = VR.XrInput.Active ? null : head.GetComponent<Camera>();
            float width, height, scale;
            if (camera != null)
            {
                // Flat screen: cover the whole window so the corners are the window's corners.
                height = DesktopHeight;
                width = DesktopHeight * Mathf.Max(1f, camera.aspect);
                scale = 2f * distance * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad) / height;
            }
            else
            {
                // Headset: the central 45 degrees or so of view, at a comfortable focus distance.
                width = VrWidth; height = VrHeight; scale = 0.0009f;
            }
            if (!Mathf.Approximately(width, Width) || !Mathf.Approximately(height, Height))
            {
                Width = width; Height = height;
                _canvas.sizeDelta = new Vector2(Width, Height);
                MarkDirty();
            }
            _canvas.localPosition = new Vector3(0f, 0f, distance);
            _canvas.localRotation = Quaternion.identity;
            _canvas.localScale = Vector3.one * scale;

            if (_rebuild) Rebuild();
            if (_dirty) Redraw();
            TickToasts(dt);
        }

        private void Rebuild()
        {
            _rebuild = false;
            if (_panel != null) UnityEngine.Object.Destroy(_panel.gameObject);
            _panel = UiKit.Panel(_canvas, "readout", 0, 0, 10, 10, Color.clear, 10f);
            _panel.transform.SetAsFirstSibling();
            _text = UiKit.Label(_panel.transform, "", 12, 8, 400, 200, 18, Theme.Current.Text, TextAlignmentOptions.TopLeft);
            _text.textWrappingMode = TextWrappingModes.NoWrap;
            _text.overflowMode = TextOverflowModes.Overflow;
            _dirty = true;
        }

        private void Redraw()
        {
            _dirty = false;
            if (_panel == null || _text == null) return;
            if (_lines.Count == 0) { _panel.gameObject.SetActive(false); return; }
            _panel.gameObject.SetActive(true);

            var ordered = new List<Line>(_lines.Values);
            ordered.Sort((a, b) => a.Order.CompareTo(b.Order));
            _builder.Length = 0;
            foreach (var line in ordered)
            {
                if (_builder.Length > 0) _builder.Append('\n');
                _builder.Append(line.Text);
            }
            var scale = Mathf.Clamp(HudPrefs.Scale, 0.5f, 2f);
            _text.fontSize = 18f * scale;
            _text.color = Theme.Current.Text;
            _text.text = _builder.ToString();
            var size = _text.GetPreferredValues(_text.text);
            var w = size.x + 24f;
            var h = size.y + 16f;
            _text.rectTransform.sizeDelta = new Vector2(size.x + 2f, size.y + 2f);
            _panel.color = Theme.WithAlpha(Theme.Current.Background, Mathf.Clamp01(HudPrefs.Opacity));
            var right = HudPrefs.Corner.EndsWith("right", StringComparison.Ordinal);
            var bottom = HudPrefs.Corner.StartsWith("Bottom", StringComparison.Ordinal);
            UiKit.Place(_panel.rectTransform, right ? Width - Margin - w : Margin, bottom ? Height - Margin - h : Margin, w, h);
        }

        private void TickToasts(float dt)
        {
            var y = Margin;
            for (var i = 0; i < _toasts.Count; i++)
            {
                var toast = _toasts[i];
                if (toast.Rect == null) { _toasts.RemoveAt(i--); continue; }
                toast.Age += dt;
                var fadeIn = Theme.Animations ? Mathf.Clamp01(toast.Age / 0.18f) : 1f;
                var fadeOut = Theme.Animations ? Mathf.Clamp01((toast.Life - toast.Age) / 0.3f) : 1f;
                toast.Group.alpha = Mathf.Min(fadeIn, fadeOut);
                var target = new Vector2(toast.Rect.anchoredPosition.x, -y);
                toast.Rect.anchoredPosition = Theme.Animations ? Vector2.Lerp(toast.Rect.anchoredPosition, target, 1f - Mathf.Exp(-14f * dt)) : target;
                y += toast.Rect.sizeDelta.y + 8f;
                if (toast.Age < toast.Life) continue;
                UnityEngine.Object.Destroy(toast.Rect.gameObject);
                _toasts.RemoveAt(i--);
            }
        }
    }
}
