using System;

namespace Aether.Client.Modules
{
    public enum MovementState { Active, PublicRoom }

    /// <summary>
    /// When the movement modules may act: alone, or in a private room. In a public room they
    /// stop, because moving in ways other players cannot is an unfair advantage over strangers.
    /// </summary>
    public static class MovementRules
    {
        public static MovementState Check(bool inRoom, bool roomIsPrivate)
            => inRoom && !roomIsPrivate ? MovementState.PublicRoom : MovementState.Active;

        public static string Explain(MovementState state)
            => state == MovementState.PublicRoom ? "Paused in public rooms. It works offline and in private rooms." : "";
    }

    public static class MovementMath
    {
        /// <summary>Upward acceleration to add for a gravity mode. "Zero" cancels gravity exactly.</summary>
        public static float GravityLift(string mode, float gravity)
        {
            switch (mode)
            {
                case "Low": return 6.66f;
                case "Zero": return gravity;
                case "High": return -7.77f;
                default: return 0f;
            }
        }

        /// <summary>Scaled jump limits. A factor below 1 is treated as 1: this module never slows you down.</summary>
        public static (float maxSpeed, float multiplier) Boost(float baseMaxSpeed, float baseMultiplier, float factor)
        {
            factor = MathF.Max(1f, factor);
            return (baseMaxSpeed * factor, baseMultiplier * factor);
        }

        public static float LimitFall(float verticalSpeed, float maxFallSpeed) => MathF.Max(verticalSpeed, -MathF.Abs(maxFallSpeed));
    }

    /// <summary>Turns a held button into one event per press.</summary>
    public sealed class Edge
    {
        private bool _was;
        public bool Pressed(bool held)
        {
            var pressed = held && !_was;
            _was = held;
            return pressed;
        }
    }

    public sealed class Cooldown
    {
        private float _readyAt = float.NegativeInfinity;
        public bool TryUse(float now, float seconds)
        {
            if (now < _readyAt) return false;
            _readyAt = now + seconds;
            return true;
        }
    }

    /// <summary>A fixed-size record of recent values, read back newest first. The oldest is dropped when full.</summary>
    public sealed class History<T>
    {
        private readonly T[] _items;
        private int _next, _count;

        public History(int capacity) => _items = new T[Math.Max(1, capacity)];
        public int Count => _count;

        public void Push(T value)
        {
            _items[_next] = value;
            _next = (_next + 1) % _items.Length;
            if (_count < _items.Length) _count++;
        }

        public bool TryPop(out T value)
        {
            if (_count == 0) { value = default!; return false; }
            _next = (_next - 1 + _items.Length) % _items.Length;
            value = _items[_next];
            _items[_next] = default!;
            _count--;
            return true;
        }

        public void Clear() { Array.Clear(_items, 0, _items.Length); _next = 0; _count = 0; }
    }
}
