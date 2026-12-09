using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

namespace Aether.Client.VR
{
    /// <summary>One controller's buttons as the game itself reads them.</summary>
    public struct ControllerState
    {
        public bool Primary, Secondary;
        public float Trigger, Grip;
        public Vector2 Stick;
    }

    /// <summary>Something that can report controller buttons (Gorilla Tag's own input poller).</summary>
    public interface IControllerSource
    {
        bool TryRead(bool left, out ControllerState state);
    }

    /// <summary>
    /// Controller input. Buttons, trigger and stick come straight from the game's own input
    /// poller; Unity's XR devices are used only for the controller pose and haptics. Read-only.
    /// </summary>
    public static class XrInput
    {
        /// <summary>Set by the game adapter. Without it no button reads as pressed.</summary>
        public static IControllerSource? Game { get; set; }

        private static ControllerState Read(bool left)
            => Game != null && Game.TryRead(left, out var state) ? state : default;

        public static bool Primary(bool left) => Read(left).Primary;
        public static bool Secondary(bool left) => Read(left).Secondary;
        public static bool Trigger(bool left) => Read(left).Trigger > 0.6f;
        public static bool Grip(bool left) => Read(left).Grip > 0.6f;
        public static Vector2 Stick(bool left) => Read(left).Stick;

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

        /// <summary>Battery level 0..1 of the device at a node, or null when the runtime does not report one.</summary>
        public static float? Battery(XRNode node)
        {
            var device = node == XRNode.LeftHand ? Device(true) : node == XRNode.RightHand ? Device(false) : First(node);
            return device.isValid && device.TryGetFeatureValue(CommonUsages.batteryLevel, out var level) ? level : (float?)null;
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
