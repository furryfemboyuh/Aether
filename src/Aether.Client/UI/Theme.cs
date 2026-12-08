using System;
using System.Collections.Generic;
using System.Globalization;
using Aether.Runtime.Logging;
using TMPro;
using UnityEngine;

namespace Aether.Client.UI
{
    /// <summary>A named colour palette. Accent comes from the user's accent colour on top.</summary>
    public sealed class Palette
    {
        public string Name = "";
        public Color Background, Panel, PanelHigh, Stroke, Text, TextDim;
    }

    /// <summary>Current look of every AETHER surface. UI code reads from here and rebuilds on <see cref="Changed"/>.</summary>
    public static class Theme
    {
        public static readonly Palette[] Palettes =
        {
            new Palette { Name = "Aether",   Background = Hex("#14151A"), Panel = Hex("#1C1D25"), PanelHigh = Hex("#262833"), Stroke = Hex("#31333F"), Text = Hex("#ECEDF3"), TextDim = Hex("#8E91A3") },
            new Palette { Name = "Midnight", Background = Hex("#0B0E17"), Panel = Hex("#121726"), PanelHigh = Hex("#1B2236"), Stroke = Hex("#27304A"), Text = Hex("#E6EBFA"), TextDim = Hex("#7F8AAB") },
            new Palette { Name = "Graphite", Background = Hex("#1B1B1D"), Panel = Hex("#252527"), PanelHigh = Hex("#303033"), Stroke = Hex("#3D3D41"), Text = Hex("#F1F1F2"), TextDim = Hex("#9A9AA0") },
            new Palette { Name = "Canopy",   Background = Hex("#101814"), Panel = Hex("#17221C"), PanelHigh = Hex("#213028"), Stroke = Hex("#2C4034"), Text = Hex("#E8F3EC"), TextDim = Hex("#84A090") },
        };

        public const string DefaultAccent = "#7C6CFF";
        public static readonly string[] AccentPresets = { "#7C6CFF", "#4C8DFF", "#3FD0C9", "#5BD67A", "#F2B544", "#FF7A59", "#FF5C8A", "#C77DFF" };
        public static readonly string[] FontChoices = { "Clean", "Gorilla" };

        public static Palette Current { get; private set; } = Palettes[0];
        public static Color Accent { get; private set; } = Hex(DefaultAccent);
        /// <summary>Second gradient stop: the accent shifted toward blue.</summary>
        public static Color Accent2 { get; private set; } = Hex("#4C8DFF");
        public static float Opacity { get; private set; } = 0.96f;
        public static bool Animations { get; private set; } = true;
        public static string FontChoice { get; private set; } = "Clean";

        public static event Action? Changed;

        public static string[] PaletteNames
        {
            get
            {
                var names = new string[Palettes.Length];
                for (var i = 0; i < names.Length; i++) names[i] = Palettes[i].Name;
                return names;
            }
        }

        public static void Apply(string paletteName, string accentHex, float opacity, string fontChoice)
        {
            var palette = Palettes[0];
            foreach (var p in Palettes) if (p.Name == paletteName) palette = p;
            Current = palette;
            Accent = TryHex(accentHex, out var accent) ? accent : Hex(DefaultAccent);
            Color.RGBToHSV(Accent, out var h, out var s, out var v);
            Accent2 = Color.HSVToRGB(Mathf.Repeat(h - 0.09f, 1f), Mathf.Clamp01(s * 0.95f), Mathf.Clamp01(v * 1.02f));
            Opacity = Mathf.Clamp(opacity, 0.4f, 1f);
            if (FontChoice != fontChoice) { FontChoice = fontChoice; _font = null; }
            Changed?.Invoke();
        }

        public static void SetAnimations(bool enabled)
        {
            if (Animations == enabled) return;
            Animations = enabled;
            Changed?.Invoke();
        }

        public static Color WithAlpha(Color c, float a) => new Color(c.r, c.g, c.b, a);

        public static Color Hex(string hex) => TryHex(hex, out var c) ? c : Color.magenta;

        public static bool TryHex(string? hex, out Color color)
        {
            color = Color.white;
            if (hex == null || hex.Length != 7 || hex[0] != '#') return false;
            if (!int.TryParse(hex.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb)) return false;
            color = new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, 1f);
            return true;
        }

        // ---- font -------------------------------------------------------------------------

        private static TMP_FontAsset? _font;
        private static TMP_FontAsset? _clean;
        private static bool _cleanTried;
        private static bool _noFontReported;

        /// <summary>
        /// The UI font. "Clean" builds a font asset from a system sans-serif (nothing is
        /// bundled, so there is no licence to ship); "Gorilla" uses the game's own font.
        /// Falls back to the game's font if no system font can be loaded.
        /// </summary>
        public static TMP_FontAsset? Font
        {
            get
            {
                if (_font != null) return _font;
                if (FontChoice == "Clean") _font = CleanFont();
                if (_font == null) _font = GameFont();
                return _font;
            }
        }

        private static TMP_FontAsset? GameFont()
        {
            // TMP_Settings.defaultFontAsset dereferences the settings asset without a null check,
            // so a build with no TextMeshPro settings throws here instead of returning null.
            TMP_FontAsset? font = null;
            try { font = TMP_Settings.defaultFontAsset; }
            catch (NullReferenceException) { }
            if (font != null) return font;
            var all = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
            if (all.Length > 0) return all[0];
            if (!_noFontReported)
            {
                _noFontReported = true;
                Log.Error("Theme", "No TextMeshPro font is loaded in the game; AETHER text cannot be drawn.");
            }
            return null;
        }

        private static TMP_FontAsset? CleanFont()
        {
            if (_cleanTried) return _clean;
            _cleanTried = true;
            var installed = new HashSet<string>(UnityEngine.Font.GetOSInstalledFontNames(), StringComparer.OrdinalIgnoreCase);
            foreach (var family in new[] { "Inter", "Segoe UI", "Roboto", "Noto Sans", "Arial", "Liberation Sans", "Tahoma", "DejaVu Sans", "Verdana" })
            {
                if (!installed.Contains(family)) continue;
                try
                {
                    var asset = TMP_FontAsset.CreateFontAsset(family, "Regular", 72);
                    if (asset == null) continue;
                    var game = GameFont();
                    // The mobile SDF shader the factory picks may not be in this build; borrow the game's.
                    if (game != null && (asset.material.shader == null || !asset.material.shader.isSupported))
                        asset.material.shader = game.material.shader;
                    asset.hideFlags = HideFlags.HideAndDontSave;
                    Log.Info("Theme", $"Using system font '{family}'.");
                    return _clean = asset;
                }
                catch (Exception ex)
                {
                    Log.Warn("Theme", $"System font '{family}' could not be turned into a font asset.", ex);
                }
            }
            Log.Warn("Theme", "No usable system sans-serif font found; using the game's font.");
            return null;
        }
    }
}
