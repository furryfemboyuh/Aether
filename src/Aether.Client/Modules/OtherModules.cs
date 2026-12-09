using Aether.Client.VR;
using Aether.Client.UI;
using Aether.Runtime.Logging;
using Aether.Runtime.Modules;
using UnityEngine;

namespace Aether.Client.Modules
{
    /// <summary>
    /// Local graphics trade-offs for frame rate. Only Unity quality settings on this machine
    /// are changed; nothing about the game or other players. The previous values are put
    /// back when the module is disabled.
    /// </summary>
    public sealed class GraphicsTunerModule : Module
    {
        private readonly BoolSetting _shadows;
        private readonly FloatSetting _lodBias;
        private readonly ChoiceSetting _antiAliasing;
        private ShadowQuality _oldShadows;
        private float _oldLodBias;
        private int _oldAntiAliasing;
        private bool _saved;

        public GraphicsTunerModule()
        {
            _shadows = Register(new BoolSetting("shadows", "Shadows", true));
            _lodBias = Register(new FloatSetting("lodBias", "Detail distance", 1f, 0.3f, 2f, 0.1f));
            _antiAliasing = Register(new ChoiceSetting("aa", "Anti-aliasing", new[] { "Off", "2x", "4x", "8x" }, "4x"));
            foreach (var setting in Settings) setting.Changed += Apply;
        }

        public override string Name => "Graphics Tuner";
        public override string Description => "Trade shadows, detail distance and anti-aliasing for frame rate.";
        public override Category Category => Category.Performance;

        public override void OnEnable()
        {
            _oldShadows = QualitySettings.shadows;
            _oldLodBias = QualitySettings.lodBias;
            _oldAntiAliasing = QualitySettings.antiAliasing;
            _saved = true;
            Apply();
        }

        public override void OnDisable()
        {
            if (!_saved) return;
            QualitySettings.shadows = _oldShadows;
            QualitySettings.lodBias = _oldLodBias;
            QualitySettings.antiAliasing = _oldAntiAliasing;
            _saved = false;
        }

        private void Apply()
        {
            if (!_saved) return;
            QualitySettings.shadows = _shadows.Value ? _oldShadows == ShadowQuality.Disable ? ShadowQuality.All : _oldShadows : ShadowQuality.Disable;
            QualitySettings.lodBias = _oldLodBias * _lodBias.Value;
            QualitySettings.antiAliasing = _antiAliasing.Index == 0 ? 0 : 1 << _antiAliasing.Index;
        }
    }

    /// <summary>
    /// A coloured trail behind your own hands. It exists only on this machine: it is not a
    /// game cosmetic, is not networked, and other players never see it.
    /// </summary>
    public sealed class HandTrailsModule : Module
    {
        private readonly ColorSetting _color;
        private readonly FloatSetting _length, _width;
        private readonly BoolSetting _useAccent;
        private TrailRenderer? _left, _right;
        private Material? _material;

        public HandTrailsModule()
        {
            _useAccent = Register(new BoolSetting("accent", "Use accent colour", true));
            _color = Register(new ColorSetting("color", "Colour", "#4C8DFF"));
            _length = Register(new FloatSetting("length", "Length (seconds)", 0.35f, 0.1f, 1.5f, 0.05f));
            _width = Register(new FloatSetting("width", "Width (cm)", 2f, 0.5f, 6f, 0.5f));
        }

        public override string Name => "Hand Trails";
        public override string Description => "A soft trail behind your hands that only you can see.";
        public override Category Category => Category.Player;

        public override void OnUpdate(float dt)
        {
            var game = AetherClient.Game;
            if (_left == null && game.LeftHand != null) _left = Create(game.LeftHand);
            if (_right == null && game.RightHand != null) _right = Create(game.RightHand);
            Style(_left); Style(_right);
        }

        public override void OnDisable()
        {
            if (_left != null) Object.Destroy(_left.gameObject);
            if (_right != null) Object.Destroy(_right.gameObject);
            if (_material != null) Object.Destroy(_material);
            _left = _right = null; _material = null;
        }

        private TrailRenderer? Create(Transform hand)
        {
            if (_material == null)
            {
                // The UI shader is always present in the build and honours vertex colour and alpha.
                var source = Canvas.GetDefaultCanvasMaterial();
                if (source == null) { Log.Warn(Name, "No UI material available; trails cannot be drawn."); return null; }
                _material = new Material(source) { hideFlags = HideFlags.HideAndDontSave };
            }
            var go = new GameObject("AetherHandTrail");
            go.transform.SetParent(hand, false);
            var trail = go.AddComponent<TrailRenderer>();
            trail.sharedMaterial = _material;
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            trail.receiveShadows = false;
            trail.minVertexDistance = 0.01f;
            trail.numCapVertices = 4;
            return trail;
        }

        private void Style(TrailRenderer? trail)
        {
            if (trail == null) return;
            var color = _useAccent.Value ? Theme.Accent : Theme.Hex(_color.Value);
            trail.time = _length.Value;
            trail.startWidth = _width.Value * 0.01f;
            trail.endWidth = 0f;
            trail.startColor = Theme.WithAlpha(color, 0.8f);
            trail.endColor = Theme.WithAlpha(color, 0f);
        }
    }

    /// <summary>What AETHER does when the game starts.</summary>
    public sealed class StartupModule : Module
    {
        private readonly BoolSetting _welcome, _openMenu;
        private bool _done;

        public StartupModule()
        {
            _welcome = Register(new BoolSetting("welcome", "Show welcome message", true));
            _openMenu = Register(new BoolSetting("openMenu", "Open the menu on launch", false));
        }

        public override string Name => "Startup";
        public override string Description => "Welcome message and whether the menu opens on launch.";
        public override Category Category => Category.Utility;
        public override bool EnabledByDefault => true;

        public override void OnUpdate(float dt)
        {
            if (_done || AetherClient.Hud == null || AetherClient.Menu == null) return;
            _done = true;
            if (_welcome.Value)
                AetherClient.Notify("AETHER " + AetherClient.Version, UnityEngine.XR.XRSettings.isDeviceActive ? MenuPrefs.HoldToOpen ? "Hold the menu button to keep the menu open." : "Press the menu button to open the menu." : "Press Right Shift to open the menu.");
            if (_openMenu.Value) AetherClient.Menu.Open();
        }
    }
}
