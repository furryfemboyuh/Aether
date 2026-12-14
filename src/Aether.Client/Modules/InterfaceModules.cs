using Aether.Client.UI;
using Aether.Client.VR;
using Aether.Runtime.Modules;
using UnityEngine;

namespace Aether.Client.Modules
{
    /// <summary>Menu colours, accent, opacity and font. Off means the stock AETHER look.</summary>
    public sealed class ThemeModule : Module
    {
        private readonly ChoiceSetting _palette;
        private readonly ColorSetting _accent;
        private readonly FloatSetting _opacity;
        private readonly ChoiceSetting _font;

        public ThemeModule()
        {
            _palette = Register(new ChoiceSetting("palette", "Theme", Theme.PaletteNames, "Aether"));
            _accent = Register(new ColorSetting("accent", "Accent colour", Theme.DefaultAccent));
            _opacity = Register(new FloatSetting("opacity", "Menu opacity", 0.96f, 0.4f, 1f, 0.02f));
            _font = Register(new ChoiceSetting("font", "Font", Theme.FontChoices, "Clean"));
            foreach (var setting in Settings) setting.Changed += OnChanged;
        }

        public override string Name => "Theme";
        public override string Description => "Menu colours, accent, opacity and font.";
        public override Category Category => Category.Interface;
        public override bool EnabledByDefault => true;

        public override void OnEnable() => Apply();
        public override void OnDisable() => Theme.Apply("Aether", Theme.DefaultAccent, 0.96f, "Clean");

        private void OnChanged() { if (Enabled) Apply(); }

        private void Apply()
        {
            Theme.Apply(_palette.Value, _accent.Value, _opacity.Value, _font.Value);
            if (Runtime != null)
            {
                Runtime.Ui.Theme = _palette.Value;
                Runtime.Ui.AccentHex = _accent.Value;
                Runtime.Ui.Opacity = _opacity.Value;
            }
        }
    }

    /// <summary>Where the menu sits, how big it is and which button opens it.</summary>
    public sealed class MenuLayoutModule : Module
    {
        private readonly FloatSetting _scale, _distance, _tilt, _smoothSpeed;
        private readonly ChoiceSetting _attach, _open;
        private readonly BoolSetting _holdToOpen, _smooth;

        public MenuLayoutModule()
        {
            _scale = Register(new FloatSetting("scale", "Menu scale", 1f, 0.5f, 2f, 0.05f));
            _attach = Register(new ChoiceSetting("attach", "Position", MenuPrefs.AttachOptions, MenuPrefs.AttachLeft));
            _distance = Register(new FloatSetting("distance", "Distance (floating / desktop)", 0.6f, 0.3f, 1.5f, 0.05f));
            _open = Register(new ChoiceSetting("open", "Open button", MenuPrefs.OpenOptions, MenuPrefs.OpenLeftSecondary));
            _holdToOpen = Register(new BoolSetting("holdToOpen", "Hold to open (closes when you let go)", false));
            _tilt = Register(new FloatSetting("tilt", "Pointer angle", 35f, 0f, 70f, 1f));
            _smooth = Register(new BoolSetting("smooth", "Smooth movement (menu glides after you)", true));
            _smoothSpeed = Register(new FloatSetting("smoothSpeed", "Smoothing speed", 12f, 2f, 30f, 1f));
            foreach (var setting in Settings) setting.Changed += OnChanged;
        }

        public override string Name => "Menu Layout";
        public override string Description => "Menu size, hand attachment, distance and open button.";
        public override Category Category => Category.Interface;
        public override bool EnabledByDefault => true;

        public override void OnEnable() => Apply();
        public override void OnDisable() => MenuPrefs.Reset();

        private void OnChanged() { if (Enabled) Apply(); }

        private void Apply()
        {
            MenuPrefs.Scale = _scale.Value;
            MenuPrefs.Attach = _attach.Value;
            MenuPrefs.Distance = _distance.Value;
            MenuPrefs.OpenButton = _open.Value;
            MenuPrefs.HoldToOpen = _holdToOpen.Value;
            MenuPrefs.PointerTilt = _tilt.Value;
            MenuPrefs.Smooth = _smooth.Value;
            MenuPrefs.SmoothSpeed = _smoothSpeed.Value;
            if (Runtime != null)
            {
                Runtime.Ui.Scale = _scale.Value;
                Runtime.Ui.Distance = _distance.Value;
                Runtime.Ui.Attach = _attach.Value;
            }
        }
    }

    /// <summary>Open/close, switch and toast animations. Turn off for instant transitions.</summary>
    public sealed class AnimationsModule : Module
    {
        public override string Name => "Animations";
        public override string Description => "Smooth menu, switch and notification transitions.";
        public override Category Category => Category.Interface;
        public override bool EnabledByDefault => true;

        public override void OnEnable() { Theme.SetAnimations(true); if (Runtime != null) Runtime.Ui.Animations = true; }
        public override void OnDisable() { Theme.SetAnimations(false); if (Runtime != null) Runtime.Ui.Animations = false; }
    }

    /// <summary>Corner, size and background of the HUD read-out.</summary>
    public sealed class HudLayoutModule : Module
    {
        private readonly ChoiceSetting _corner;
        private readonly FloatSetting _scale, _opacity;

        public HudLayoutModule()
        {
            _corner = Register(new ChoiceSetting("corner", "Corner", HudPrefs.Corners, "Top left"));
            _scale = Register(new FloatSetting("scale", "Text size", 1f, 0.5f, 2f, 0.05f));
            _opacity = Register(new FloatSetting("opacity", "Background opacity", 0.85f, 0f, 1f, 0.05f));
            foreach (var setting in Settings) setting.Changed += OnChanged;
        }

        public override string Name => "HUD Layout";
        public override string Description => "Corner, text size and background of the HUD.";
        public override Category Category => Category.Interface;
        public override bool EnabledByDefault => true;

        public override void OnEnable() => Apply();
        public override void OnDisable() { HudPrefs.Reset(); HudPrefs.RaiseChanged(); }

        private void OnChanged() { if (Enabled) Apply(); }

        private void Apply()
        {
            HudPrefs.Corner = _corner.Value;
            HudPrefs.Scale = _scale.Value;
            HudPrefs.Opacity = _opacity.Value;
            HudPrefs.RaiseChanged();
        }
    }

    /// <summary>Toasts for module changes, profile switches and problems.</summary>
    public sealed class NotificationsModule : Module
    {
        private readonly FloatSetting _seconds;
        private readonly BoolSetting _onToggle;
        private System.IDisposable? _toggled, _faulted;

        public NotificationsModule()
        {
            _seconds = Register(new FloatSetting("seconds", "Stay on screen (seconds)", 3.5f, 1f, 10f, 0.5f));
            _onToggle = Register(new BoolSetting("onToggle", "Announce module changes", true));
            _seconds.Changed += () => { if (Enabled) Apply(); };
        }

        public override string Name => "Notifications";
        public override string Description => "Small pop-ups for module changes, profiles and errors.";
        public override Category Category => Category.Interface;
        public override bool EnabledByDefault => true;

        public override void OnEnable()
        {
            Apply();
            if (Runtime == null) return;
            _toggled = Runtime.Events.Subscribe<Aether.Runtime.Events.ModuleToggled>(e =>
            {
                if (_onToggle.Value && e.Module != this && !e.Module.Hidden && !e.Module.IsAction) // buttons report their own result
                    AetherClient.Hud?.Toast(e.Module.Name, e.Module.Enabled ? "Enabled" : "Disabled");
            });
            _faulted = Runtime.Events.Subscribe<Aether.Runtime.Events.ModuleFaultedEvent>(e =>
                AetherClient.Hud?.Toast(e.Module.Name + " stopped", "It hit an error and was turned off. See the log."));
        }

        public override void OnDisable()
        {
            _toggled?.Dispose(); _toggled = null;
            _faulted?.Dispose(); _faulted = null;
            if (AetherClient.Hud != null) AetherClient.Hud.ToastsEnabled = false;
        }

        public override void OnUpdate(float dt)
        {
            // The HUD is created after the game's camera exists, which can be after this module is enabled.
            var hud = AetherClient.Hud;
            if (hud != null && (!hud.ToastsEnabled || !Mathf.Approximately(hud.ToastSeconds, _seconds.Value))) Apply();
        }

        private void Apply()
        {
            var hud = AetherClient.Hud;
            if (hud == null) return;
            hud.ToastsEnabled = true;
            hud.ToastSeconds = _seconds.Value;
        }
    }
}
