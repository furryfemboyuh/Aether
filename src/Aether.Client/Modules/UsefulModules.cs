using System;
using System.Globalization;
using System.IO;
using Aether.Client.VR;
using Aether.Runtime.Logging;
using Aether.Runtime.Modules;
using Aether.Shared;
using UnityEngine;
using UnityEngine.XR;

namespace Aether.Client.Modules
{
    // Everything here is local to this machine: read-outs about yourself and your own hardware,
    // and settings of your own window and sound. Nothing is sent to or changed for other players.

    public sealed class SpeedometerModule : HudLineModule
    {
        private readonly ChoiceSetting _unit;
        private readonly BoolSetting _showTop;
        private readonly SpeedMeter _meter = new SpeedMeter();
        private Vector3 _last;
        private bool _hasLast;

        public SpeedometerModule()
        {
            _unit = Register(new ChoiceSetting("unit", "Unit", new[] { "m/s", "km/h", "mph" }, "m/s"));
            _showTop = Register(new BoolSetting("top", "Show top speed", true));
        }

        public override string Name => "Speedometer";
        public override string Description => "Your own speed on the HUD, with your top speed this session.";
        public override Category Category => Category.Player;
        protected override int Order => 60;
        protected override float Interval => 0.2f;

        public override void OnEnable() { base.OnEnable(); _meter.Reset(); _hasLast = false; }

        protected override void Sample(float dt)
        {
            var head = AetherClient.Game.Head;
            if (head == null) { _hasLast = false; return; }
            var position = head.position;
            if (_hasLast) _meter.Add(Vector3.Distance(position, _last), Time.unscaledDeltaTime);
            _last = position; _hasLast = true;
        }

        protected override string Text()
        {
            var text = "Speed " + SpeedMeter.Format(_meter.Speed, _unit.Value);
            return _showTop.Value ? $"{text}  (top {SpeedMeter.Convert(_meter.Top, _unit.Value).ToString("0.0", CultureInfo.InvariantCulture)})" : text;
        }
    }

    public sealed class BatteryModule : HudLineModule
    {
        private readonly BoolSetting _warn;
        private readonly FloatSetting _threshold;
        private bool _warned;

        public BatteryModule()
        {
            _warn = Register(new BoolSetting("warn", "Warn when low", true));
            _threshold = Register(new FloatSetting("threshold", "Low at (%)", 15f, 5f, 40f, 5f));
        }

        public override string Name => "Battery";
        public override string Description => "Controller and headset battery on the HUD, with a low warning.";
        public override Category Category => Category.Utility;
        protected override int Order => 70;
        protected override float Interval => 5f;

        public override void OnEnable() { base.OnEnable(); _warned = false; }

        protected override string Text()
        {
            if (!XrInput.Active) return "Battery: no headset";
            float? left = XrInput.Battery(XRNode.LeftHand), right = XrInput.Battery(XRNode.RightHand), head = XrInput.Battery(XRNode.Head);
            var low = BatteryText.AnyLow(left, right, head, _threshold.Value / 100f);
            if (low && !_warned && _warn.Value) AetherClient.Notify("Battery low", BatteryText.Format(left, right, head));
            _warned = low;
            return BatteryText.Format(left, right, head);
        }
    }

    public sealed class PositionModule : HudLineModule
    {
        public override string Name => "Position";
        public override string Description => "Your coordinates and the direction you are facing.";
        public override Category Category => Category.Utility;
        protected override int Order => 80;

        protected override string Text()
        {
            var head = AetherClient.Game.Head;
            if (head == null) return "Position: unknown";
            var p = head.position;
            return string.Format(CultureInfo.InvariantCulture, "X {0:0.0}  Y {1:0.0}  Z {2:0.0}  {3}", p.x, p.y, p.z, Compass.Point(head.eulerAngles.y));
        }
    }

    public sealed class StopwatchModule : HudLineModule
    {
        private float _elapsed;

        public override string Name => "Stopwatch";
        public override string Description => "Times from when it is switched on. Bind a key to start and stop.";
        public override Category Category => Category.Utility;
        protected override int Order => 45;
        protected override float Interval => 0.1f;

        public override void OnEnable() { base.OnEnable(); _elapsed = 0f; }
        public override void OnDisable()
        {
            base.OnDisable();
            if (_elapsed > 0f) AetherClient.Notify(Name, "Stopped at " + TimeText.Stopwatch(_elapsed));
        }

        protected override void Sample(float dt) => _elapsed += Time.unscaledDeltaTime;
        protected override string Text() => "Stopwatch " + TimeText.Stopwatch(_elapsed);
    }

    /// <summary>Master volume of the game on this machine. The previous volume comes back when it is switched off.</summary>
    public sealed class VolumeModule : Module
    {
        private readonly FloatSetting _volume;
        private readonly BoolSetting _mute;
        private float _original;
        private bool _saved;

        public VolumeModule()
        {
            _volume = Register(new FloatSetting("volume", "Volume (%)", 100f, 0f, 100f, 5f));
            _mute = Register(new BoolSetting("mute", "Mute", false));
        }

        public override string Name => "Volume";
        public override string Description => "Game volume and mute. Bind a key for a quick mute.";
        public override Category Category => Category.Utility;

        public override void OnEnable() { _original = AudioListener.volume; _saved = true; }
        public override void OnUpdate(float dt) => AudioListener.volume = _mute.Value ? 0f : _volume.Value / 100f;
        public override void OnDisable()
        {
            if (_saved) AudioListener.volume = _original;
            _saved = false;
        }
    }

    /// <summary>
    /// A button: counts down, hides the menu, then takes one picture of the game window.
    /// The countdown shows on the HUD and is cleared two frames before the picture so it is not in it.
    /// </summary>
    public sealed class ScreenshotModule : Module
    {
        private const string HudLine = "screenshot-countdown";
        private const int ClearFrames = 2;
        private readonly ChoiceSetting _scale;
        private readonly FloatSetting _delay;
        private readonly BoolSetting _hideMenu;
        private Countdown? _countdown;
        private int _clearFrames;
        private string? _pending;
        private float _wait;

        public ScreenshotModule()
        {
            _delay = Register(new FloatSetting("delay", "Timer (seconds)", 3f, 0f, 10f, 1f));
            _hideMenu = Register(new BoolSetting("hideMenu", "Close the menu first", true));
            _scale = Register(new ChoiceSetting("scale", "Size", new[] { "1x", "2x", "4x" }, "1x"));
        }

        public override string Name => "Screenshot";
        public override string Description => "Saves a picture of the game window, after an optional timer.";
        public override Category Category => Category.Utility;
        public override string DefaultKeybind => "F12";
        public override bool IsAction => true;

        public static string Folder => Path.Combine(PlatformPaths.ConfigRoot, "screenshots");

        public override void OnEnable()
        {
            _pending = null;
            _countdown = new Countdown(_delay.Value);
            _clearFrames = ClearFrames;
            ShowCountdown();
        }

        public override void OnUpdate(float dt)
        {
            if (_pending != null) { WaitForFile(); return; }
            if (_countdown != null && !_countdown.Done)
            {
                if (_countdown.Tick(Time.unscaledDeltaTime, out _)) ShowCountdown();
                if (!_countdown.Done) return;
            }
            if (_clearFrames == ClearFrames)
            {
                AetherClient.Hud?.RemoveLine(HudLine);
                if (_hideMenu.Value) AetherClient.Menu?.Close();
            }
            if (_clearFrames-- > 0) return;
            Capture();
        }

        public override void OnDisable()
        {
            AetherClient.Hud?.RemoveLine(HudLine);
            _countdown = null;
            _pending = null;
        }

        private void ShowCountdown()
        {
            if (_countdown == null || _countdown.Done) return;
            AetherClient.Hud?.SetLine(HudLine, -100, "Screenshot in " + _countdown.Remaining + "...");
        }

        private void Capture()
        {
            Directory.CreateDirectory(Folder);
            _pending = Path.Combine(Folder, ScreenshotName.For(DateTime.Now, name => File.Exists(Path.Combine(Folder, name))));
            _wait = 2f;
            ScreenCapture.CaptureScreenshot(_pending, 1 << _scale.Index);
        }

        private void WaitForFile()
        {
            // Unity writes the file at the end of a frame and reports nothing, so look for it.
            var saved = File.Exists(_pending);
            _wait -= Time.unscaledDeltaTime;
            if (!saved && _wait > 0f) return;
            if (saved) AetherClient.Notify(Name, "Saved " + Path.GetFileName(_pending));
            else
            {
                Log.Error(Name, $"The screenshot was not written to {_pending}.");
                AetherClient.Notify(Name, "Could not save the screenshot. See the log.");
            }
            Finish();
        }
    }

    /// <summary>A button that closes the game. It asks for a second press first, so a stray click cannot quit.</summary>
    public sealed class QuitGameModule : Module
    {
        private const float Window = 3f;
        private readonly ConfirmPress _confirm = new ConfirmPress(Window);

        public override string Name => "Quit Game";
        public override string Description => "Closes Gorilla Tag. Press twice to confirm.";
        public override Category Category => Category.Misc;
        public override bool IsAction => true;

        public override void OnEnable()
        {
            if (_confirm.Press(Time.unscaledTime))
            {
                Log.Info(Name, "Quitting the game.");
                Application.Quit();
            }
            else AetherClient.Notify(Name, "Press it again within 3 seconds to close the game.");
            Finish();
        }
    }

    public sealed class BreakReminderModule : Module
    {
        private readonly FloatSetting _minutes;
        private BreakTimer _timer = new BreakTimer();

        public BreakReminderModule() => _minutes = Register(new FloatSetting("minutes", "Remind every (minutes)", 30f, 10f, 120f, 5f));

        public override string Name => "Break Reminder";
        public override string Description => "A nudge to rest your eyes and arms every so often.";
        public override Category Category => Category.Utility;

        public override void OnEnable() => _timer = new BreakTimer();

        public override void OnUpdate(float dt)
        {
            if (_timer.Tick(Time.unscaledDeltaTime, _minutes.Value * 60f))
                AetherClient.Notify("Time for a break", "You have been playing for " + TimeText.Played(_timer.PlayedSeconds) + ".");
        }
    }

    /// <summary>
    /// Field of view of the picture on your monitor: the spectator camera while a headset is on,
    /// the main camera when playing at a desk. The view inside the headset is never changed.
    /// </summary>
    public sealed class DesktopFovModule : Module
    {
        private readonly FloatSetting _fov;
        private Camera? _camera;
        private float _original;

        public DesktopFovModule() => _fov = Register(new FloatSetting("fov", "Field of view", 90f, 50f, 120f, 1f));

        public override string Name => "Desktop FOV";
        public override string Description => "Field of view of the picture on your monitor.";
        public override Category Category => Category.Visuals;

        public override void OnUpdate(float dt)
        {
            // First Person has its own field of view for the same camera; let it win while it is on.
            if (Runtime?.Modules.Find("First Person")?.Enabled == true) return;
            var game = AetherClient.Game;
            var head = game.Head;
            var target = XrInput.Active ? game.DesktopCamera : head != null ? head.GetComponent<Camera>() : null;
            if (target != _camera)
            {
                Restore();
                _camera = target;
                if (_camera != null) _original = _camera.fieldOfView;
            }
            if (_camera != null) _camera.fieldOfView = _fov.Value;
        }

        public override void OnDisable() => Restore();

        private void Restore()
        {
            if (_camera != null) _camera.fieldOfView = _original;
            _camera = null;
        }
    }

    /// <summary>Caps the frame rate at a desk to keep the PC cool and quiet. Left alone in VR, where the headset sets the pace.</summary>
    public sealed class FrameLimitModule : Module
    {
        private readonly FloatSetting _fps;
        private int _oldTarget, _oldVSync;
        private bool _applied;

        public FrameLimitModule() => _fps = Register(new FloatSetting("fps", "Frames per second", 60f, 30f, 240f, 10f));

        public override string Name => "Frame Limit";
        public override string Description => "Caps the frame rate when playing at a desk. Ignored in VR.";
        public override Category Category => Category.Performance;

        public override void OnUpdate(float dt)
        {
            if (XrInput.Active) { Restore(); return; }
            if (!_applied)
            {
                _oldTarget = Application.targetFrameRate; _oldVSync = QualitySettings.vSyncCount;
                _applied = true;
            }
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = (int)_fps.Value;
        }

        public override void OnDisable() => Restore();

        private void Restore()
        {
            if (!_applied) return;
            Application.targetFrameRate = _oldTarget; QualitySettings.vSyncCount = _oldVSync;
            _applied = false;
        }
    }

    public sealed class RoomAlertsModule : Module
    {
        private RoomWatcher _watcher = new RoomWatcher();
        private float _timer;

        public override string Name => "Room Alerts";
        public override string Description => "Tells you when you change rooms or players come and go.";
        public override Category Category => Category.Utility;

        public override void OnEnable() { _watcher = new RoomWatcher(); _timer = 0f; }

        public override void OnUpdate(float dt)
        {
            _timer -= Time.unscaledDeltaTime;
            if (_timer > 0f) return;
            _timer = 0.5f;
            var game = AetherClient.Game;
            var message = _watcher.Update(game.InRoom, game.RoomName, game.RoomIsPrivate, game.RoomPlayerCount);
            if (message != null) AetherClient.Notify("Room", message);
        }
    }
}
