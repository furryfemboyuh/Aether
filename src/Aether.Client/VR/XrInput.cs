using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

namespace Aether.Client.VR
{
    /// <summary>Reads controller buttons and poses through Unity's XR input API. Read-only.</summary>
    public static class XrInput
    {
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
            var device = Device(left);
            if (!device.isValid) return false;
            if (device.TryGetFeatureValue(CommonUsages.trigger, out var value)) return value > 0.6f;
            return device.TryGetFeatureValue(CommonUsages.triggerButton, out var pressed) && pressed;
        }

        public static Vector2 Stick(bool left)
        {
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
