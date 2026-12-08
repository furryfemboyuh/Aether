using System;
using Aether.Client.UI;
using Aether.Client.VR;
using Aether.Runtime.Modules;
using UnityEngine;

namespace Aether.Client.Modules
{
    /// <summary>Base for modules that contribute one line to the HUD read-out, refreshed a few times a second.</summary>
    public abstract class HudLineModule : Module
    {
        private float _timer;
        protected abstract int Order { get; }
        protected virtual float Interval => 0.25f;
        protected abstract string Text();
        /// <summary>Called every frame, before the interval check, for modules that need to sample.</summary>
        protected virtual void Sample(float dt) { }

        public override void OnEnable() => _timer = 0f;
        public override void OnDisable() => AetherClient.Hud?.RemoveLine(Name);

        public override void OnUpdate(float dt)
        {
            Sample(dt);
            _timer -= dt;
            if (_timer > 0f) return;
            _timer = Interval;
            AetherClient.Hud?.SetLine(Name, Order, Text());
        }
    }

    public sealed class FpsModule : HudLineModule
    {
        private readonly BoolSetting _showFrameTime;
        private int _frames;
        private float _elapsed;
        private float _fps;

        public FpsModule() => _showFrameTime = Register(new BoolSetting("frameTime", "Show frame time", false));

        public override string Name => "FPS Counter";
        public override string Description => "Shows your frames per second on the HUD.";
        public override Category Category => Category.Visuals;
        public override string DefaultKeybind => "F3";
        public override bool EnabledByDefault => true;
        protected override int Order => 10;
        protected override float Interval => 0.5f;

        protected override void Sample(float dt)
        {
            _frames++;
            _elapsed += Time.unscaledDeltaTime;
            if (_elapsed < 0.5f) return;
            _fps = _frames / _elapsed;
            _frames = 0; _elapsed = 0f;
        }

        protected override string Text()
        {
            var fps = Mathf.RoundToInt(_fps);
            return _showFrameTime.Value && _fps > 0f ? $"{fps} FPS  {1000f / _fps:0.0} ms" : $"{fps} FPS";
        }
    }

    public sealed class PerfStatsModule : HudLineModule
    {
        private float _worst;
        private float _shownWorst;
        private int _lastGc = -1, _gcDelta;

        public override string Name => "Performance Stats";
        public override string Description => "Worst frame time, memory in use and garbage collections.";
        public override Category Category => Category.Performance;
        protected override int Order => 20;
        protected override float Interval => 1f;

        protected override void Sample(float dt) => _worst = Mathf.Max(_worst, Time.unscaledDeltaTime);

        protected override string Text()
        {
            _shownWorst = _worst; _worst = 0f;
            var gc = GC.CollectionCount(0);
            _gcDelta = _lastGc < 0 ? 0 : gc - _lastGc;
            _lastGc = gc;
            var megabytes = GC.GetTotalMemory(false) / (1024f * 1024f);
            return $"Worst {_shownWorst * 1000f:0.0} ms   Mem {megabytes:0} MB   GC {_gcDelta}/s";
        }
    }

    public sealed class ClockModule : HudLineModule
    {
        private readonly BoolSetting _twentyFour;
        public ClockModule() => _twentyFour = Register(new BoolSetting("24h", "24-hour clock", true));

        public override string Name => "Clock";
        public override string Description => "Shows the real-world time on the HUD.";
        public override Category Category => Category.Utility;
        protected override int Order => 30;
        protected override float Interval => 1f;
        protected override string Text() => DateTime.Now.ToString(_twentyFour.Value ? "HH:mm" : "h:mm tt");
    }

    public sealed class SessionTimerModule : HudLineModule
    {
        private float _start;
        public override string Name => "Session Timer";
        public override string Description => "How long you have been playing this session.";
        public override Category Category => Category.Utility;
        protected override int Order => 40;
        protected override float Interval => 1f;
        public override void OnInit() => _start = Time.realtimeSinceStartup;

        protected override string Text()
        {
            var span = TimeSpan.FromSeconds(Time.realtimeSinceStartup - _start);
            return span.TotalHours >= 1 ? $"Session {(int)span.TotalHours}:{span.Minutes:00}:{span.Seconds:00}" : $"Session {span.Minutes}:{span.Seconds:00}";
        }
    }

    public sealed class RoomInfoModule : HudLineModule
    {
        public override string Name => "Room Info";
        public override string Description => "Shows the room you are in and how many players it has.";
        public override Category Category => Category.Utility;
        protected override int Order => 50;
        protected override float Interval => 1f;

        protected override string Text()
        {
            var game = AetherClient.Game;
            if (!game.InRoom) return "Not in a room";
            return $"{(game.RoomIsPrivate ? "Private" : "Public")} {game.RoomName}  ({game.RoomPlayerCount})";
        }
    }

    /// <summary>A centre dot for desktop play. Hidden in VR, where a head-locked dot is only a distraction.</summary>
    public sealed class CrosshairModule : Module
    {
        private readonly FloatSetting _size;
        private readonly ColorSetting _color;

        public CrosshairModule()
        {
            _size = Register(new FloatSetting("size", "Size", 6f, 2f, 20f, 1f));
            _color = Register(new ColorSetting("color", "Colour", "#FFFFFF"));
        }

        public override string Name => "Crosshair";
        public override string Description => "A centre dot for desktop play. Hidden in VR.";
        public override Category Category => Category.Visuals;

        public override void OnUpdate(float dt)
            => AetherClient.Hud?.SetCrosshair(XrInput.Active ? (float?)null : _size.Value, Theme.Hex(_color.Value));

        public override void OnDisable() => AetherClient.Hud?.SetCrosshair(null, Color.white);
    }
}
