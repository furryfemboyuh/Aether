using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

namespace Aether.Client.VR
{
    /// <summary>One controller's buttons as the game itself reads them.</summary>
    public struct ControllerState
    {
        public bool Primary, Secondary;
        public float Trigger;
        public Vector2 Stick;
    }

    /// <summary>Something that can report controller buttons (Gorilla Tag's own input poller).</summary>
    public interface IControllerSource
    {
        bool TryRead(bool left, out ControllerState state);
    }

    /// <summary>
    /// Reads controller buttons and poses. Buttons come from the game's own input poller when
    /// there is one, because that works on every headset runtime the game supports; Unity's XR
    /// input API is the fallback. Read-only.
    /// </summary>
    public static class XrInput
    {
        /// <summary>Set by the game adapter. Null means only Unity's XR devices are used.</summary>
        public static IControllerSource? Game { get; set; }

        private static bool FromGame(bool left, out ControllerState state)
        {
            state = default;
            return Game != null && Game.TryRead(left, out state);
        }

        public static bool Primary(bool left) => (FromGame(left, out var s) && s.Primary) || Button(left, CommonUsages.primaryButton);
        public static bool Secondary(bool left) => (FromGame(left, out var s) && s.Secondary) || Button(left, CommonUsages.secondaryButton);

        private static readonly List<InputDevice> Scratch = new List<InputDevice>();
        private static InputDevice _left, _right;
        private static float _nextRefresh;

        public static bool Active => XRSettings.isDeviceActive;

        public static InputDevice Device(bool left)
        {
            if (Time.unscaledTime >= _nextRefresh || !(left ? _left : _right).isValid)
            {
                _nextRefresh = Time.unscaledTime + 1f;
                _left = First(XRNode.LeftHand);
                _right = First(XRNode.RightHand);
            }
            return left ? _left : _right;
        }

        private static InputDevice First(XRNode node)
        {
            Scratch.Clear();
            InputDevices.GetDevicesAtXRNode(node, Scratch);
            return Scratch.Count > 0 ? Scratch[0] : default;
        }

        public static bool Button(bool left, InputFeatureUsage<bool> usage)
        {
            var device = Device(left);
            return device.isValid && device.TryGetFeatureValue(usage, out var pressed) && pressed;
        }

        public static bool Trigger(bool left)
        {
            if (FromGame(left, out var game) && game.Trigger > 0.6f) return true;
            var device = Device(left);
            if (!device.isValid) return false;
            if (device.TryGetFeatureValue(CommonUsages.trigger, out var value)) return value > 0.6f;
            return device.TryGetFeatureValue(CommonUsages.triggerButton, out var pressed) && pressed;
        }

        public static Vector2 Stick(bool left)
        {
            if (FromGame(left, out var game) && game.Stick != Vector2.zero) return game.Stick;
            var device = Device(left);
            return device.isValid && device.TryGetFeatureValue(CommonUsages.primary2DAxis, out var axis) ? axis : Vector2.zero;
        }

        /// <summary>Controller pose in tracking space.</summary>
        public static bool TryPose(bool left, out Vector3 position, out Quaternion rotation)
        {
            position = default; rotation = Quaternion.identity;
            var device = Device(left);
            return device.isValid
                   && device.TryGetFeatureValue(CommonUsages.devicePosition, out position)
                   && device.TryGetFeatureValue(CommonUsages.deviceRotation, out rotation);
        }

        public static void Tick(bool left, float amplitude = 0.25f, float seconds = 0.02f)
        {
            var device = Device(left);
            if (device.isValid) device.SendHapticImpulse(0, amplitude, seconds);
        }
    }
}
