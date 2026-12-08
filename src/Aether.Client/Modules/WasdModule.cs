using System;
using Aether.Client.VR;
using Aether.Runtime.Modules;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Aether.Client.Modules
{
    public enum WasdState { Active, PublicRoom, Headset }

    /// <summary>
    /// When keyboard movement is allowed. It is for playing at a desk without a headset, and it
    /// stops in public rooms: there, moving without swinging your arms would be an advantage
    /// over everyone else.
    /// </summary>
    public static class WasdRules
    {
        public static WasdState Check(bool headset, bool inRoom, bool roomIsPrivate)
        {
            if (inRoom && !roomIsPrivate) return WasdState.PublicRoom;
            return headset ? WasdState.Headset : WasdState.Active;
        }

        public static string Explain(WasdState state)
        {
            switch (state)
            {
                case WasdState.PublicRoom: return "Paused in public rooms. It works offline and in private rooms.";
                case WasdState.Headset: return "Paused while a headset is on. It is for playing at a desk.";
                default: return "";
            }
        }
    }

    /// <summary>The arithmetic of keyboard movement, kept apart from Unity so it can be tested.</summary>
    public static class WasdMath
    {
        /// <summary>The longest frame counted as movement, so a hitch cannot fling the camera.</summary>
        public const float MaxStepSeconds = 0.1f;
        public const float MaxPitch = 85f;

        /// <summary>Ground movement for one frame. Yaw 0 faces +z; <paramref name="forward"/> and <paramref name="right"/> are -1, 0 or 1.</summary>
        public static (float x, float z) Step(float yawDegrees, float forward, float right, float speed, float dt)
        {
            var length = MathF.Sqrt(forward * forward + right * right);
            if (length < 1e-5f) return (0f, 0f);
            forward /= length; right /= length;
            var yaw = yawDegrees * MathF.PI / 180f;
            float sin = MathF.Sin(yaw), cos = MathF.Cos(yaw);
            var distance = speed * MathF.Min(MathF.Max(dt, 0f), MaxStepSeconds);
            return ((forward * sin + right * cos) * distance, (forward * cos - right * sin) * distance);
        }

        /// <summary>New pitch after a mouse movement. Accepts Unity's 0..360 form and never passes straight up or down.</summary>
        public static float Pitch(float pitchDegrees, float delta)
        {
            if (pitchDegrees > 180f) pitchDegrees -= 360f;
            return MathF.Min(MathF.Max(pitchDegrees + delta, -MaxPitch), MaxPitch);
        }
    }

    /// <summary>
    /// Walk with W, A, S and D when playing without a headset. It moves the game's main camera
    /// (your head), never the third-person camera. See <see cref="WasdRules"/> for when it stops.
    /// </summary>
    public sealed class WasdModule : Module
    {
        private readonly FloatSetting _speed, _sensitivity;
        private readonly BoolSetting _mouseLook;
        private WasdState _state = WasdState.Active;

        public WasdModule()
        {
            _speed = Register(new FloatSetting("speed", "Speed (m/s)", 3f, 1f, 5f, 0.5f));
            _mouseLook = Register(new BoolSetting("mouseLook", "Hold right mouse to look", true));
            _sensitivity = Register(new FloatSetting("sensitivity", "Look sensitivity", 1f, 0.2f, 3f, 0.1f));
        }

        public override string Name => "WASD";
        public override string Description => "Walk with W, A, S, D at a desk. Off in public rooms.";
        public override Category Category => Category.Movement;

        public override void OnEnable() => _state = WasdState.Active;

        public override void OnUpdate(float dt)
        {
            var game = AetherClient.Game;
            var state = WasdRules.Check(XrInput.Active, game.InRoom, game.RoomIsPrivate);
            if (state != _state)
            {
                _state = state;
                if (state != WasdState.Active) AetherClient.Notify(Name, WasdRules.Explain(state));
            }
            if (state != WasdState.Active) return;

            var head = game.Head;
            var keyboard = Keyboard.current;
            if (head == null || keyboard == null) return;
            if (AetherClient.Menu != null && AetherClient.Menu.IsTyping) return; // letters go to the search box

            if (_mouseLook.Value && Mouse.current != null && Mouse.current.rightButton.isPressed)
            {
                var move = Mouse.current.delta.ReadValue() * (0.12f * _sensitivity.Value);
                var angles = head.eulerAngles;
                head.rotation = Quaternion.Euler(WasdMath.Pitch(angles.x, -move.y), angles.y + move.x, 0f);
            }

            float forward = (keyboard.wKey.isPressed ? 1f : 0f) - (keyboard.sKey.isPressed ? 1f : 0f);
            float right = (keyboard.dKey.isPressed ? 1f : 0f) - (keyboard.aKey.isPressed ? 1f : 0f);
            var (x, z) = WasdMath.Step(head.eulerAngles.y, forward, right, _speed.Value, dt);
            if (x != 0f || z != 0f) head.position += new Vector3(x, 0f, z);
        }
    }
}
