using System;
using System.Collections.Generic;
using System.Globalization;

namespace Aether.Client.Modules
{
    // The parts of the utility modules that are plain arithmetic and text, kept free of Unity so they can be tested.

    public static class TimeText
    {
        /// <summary>"1:05.3" or "1:02:03.5". Truncates, so it never shows a time that has not been reached.</summary>
        public static string Stopwatch(float seconds)
        {
            var tenths = (long)Math.Floor(Math.Max(0f, seconds) * 10.0);
            long hours = tenths / 36000, minutes = tenths / 600 % 60, secs = tenths / 10 % 60, tenth = tenths % 10;
            return hours > 0 ? $"{hours}:{minutes:00}:{secs:00}.{tenth}" : $"{minutes}:{secs:00}.{tenth}";
        }

        public static string Played(float seconds)
        {
            var minutes = (int)(seconds / 60f);
            return minutes >= 60 ? $"{minutes / 60} h {minutes % 60} min" : $"{minutes} min";
        }
    }

    /// <summary>Smoothed speed from per-frame movement. A jump too fast to be movement (a respawn) is ignored.</summary>
    public sealed class SpeedMeter
    {
        public const float TeleportSpeed = 40f;
        private const float SmoothingSeconds = 0.2f;
        public float Speed { get; private set; }
        public float Top { get; private set; }

        public void Add(float distance, float dt)
        {
            if (dt <= 0f) return;
            var speed = distance / dt;
            if (speed > TeleportSpeed) return;
            Speed += (speed - Speed) * (1f - MathF.Exp(-dt / SmoothingSeconds));
            if (Speed > Top) Top = Speed;
        }

        public void Reset() { Speed = 0f; Top = 0f; }

        public static float Convert(float metresPerSecond, string unit)
            => unit == "km/h" ? metresPerSecond * 3.6f : unit == "mph" ? metresPerSecond * 2.23694f : metresPerSecond;

        public static string Format(float metresPerSecond, string unit)
            => Convert(metresPerSecond, unit).ToString("0.0", CultureInfo.InvariantCulture) + " " + unit;
    }

    public static class Compass
    {
        private static readonly string[] Points = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
        public static string Point(float yawDegrees)
        {
            var yaw = yawDegrees % 360f;
            if (yaw < 0f) yaw += 360f;
            return Points[(int)MathF.Round(yaw / 45f) % 8];
        }
    }

    public sealed class BreakTimer
    {
        private float _sinceReminder;
        public float PlayedSeconds { get; private set; }

        /// <summary>True on the frame a reminder is due.</summary>
        public bool Tick(float dt, float intervalSeconds)
        {
            PlayedSeconds += dt; _sinceReminder += dt;
            if (_sinceReminder < intervalSeconds) return false;
            _sinceReminder = 0f;
            return true;
        }
    }

    /// <summary>Turns changes in the room into one-line messages. The state at the first look is not news.</summary>
    public sealed class RoomWatcher
    {
        private bool _started, _inRoom;
        private string? _name;
        private int _count;

        public string? Update(bool inRoom, string? name, bool isPrivate, int count)
        {
            string? message = null;
            if (_started)
            {
                if (inRoom && (!_inRoom || name != _name)) message = $"Joined {(isPrivate ? "private" : "public")} room {name} ({Players(count)})";
                else if (!inRoom && _inRoom) message = $"Left room {_name}";
                else if (inRoom && count != _count)
                {
                    var change = Math.Abs(count - _count);
                    var verb = count > _count ? "joined" : "left";
                    message = (change == 1 ? "A player " : change + " players ") + verb + $" ({Players(count)})";
                }
            }
            _started = true; _inRoom = inRoom; _name = inRoom ? name : null; _count = inRoom ? count : 0;
            return message;
        }

        private static string Players(int count) => count == 1 ? "1 player" : count + " players";
    }

    public static class BatteryText
    {
        public static string Format(float? left, float? right, float? headset)
        {
            var parts = new List<string>(3);
            if (left.HasValue) parts.Add("L " + Percent(left.Value));
            if (right.HasValue) parts.Add("R " + Percent(right.Value));
            if (headset.HasValue) parts.Add("Headset " + Percent(headset.Value));
            return parts.Count == 0 ? "Battery: not reported" : string.Join("  ", parts);
        }

        public static bool AnyLow(float? left, float? right, float? headset, float threshold)
            => left <= threshold || right <= threshold || headset <= threshold;

        private static string Percent(float level) => (int)MathF.Round(Math.Clamp(level, 0f, 1f) * 100f) + "%";
    }

    public static class ScreenshotName
    {
        public static string For(DateTime when, Func<string, bool> exists)
        {
            var stem = "aether-" + when.ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture);
            var name = stem + ".png";
            for (var n = 2; exists(name); n++) name = $"{stem}-{n}.png";
            return name;
        }
    }
}
