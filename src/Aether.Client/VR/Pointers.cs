using Aether.Client.Game;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Aether.Client.VR
{
    /// <summary>Where the user is pointing on the menu plane this frame.</summary>
    public struct PointerState
    {
        /// <summary>False when nothing points at the plane.</summary>
        public bool Valid;
        public Vector3 World;
        public bool Pressed;
        /// <summary>Scroll input, positive = content moves up.</summary>
        public float Scroll;
        /// <summary>Ray start, for drawing the beam. Unused for the mouse and fingertip.</summary>
        public Vector3 Origin;
        public bool ShowBeam;
    }

    /// <summary>Preferences for how the menu is held and pointed at. Written by the Menu Layout module.</summary>
    public static class MenuPrefs
    {
        public const string AttachLeft = "Left hand", AttachRight = "Right hand", AttachFloating = "Floating";
        public const string AttachHandheldLeft = "Handheld left", AttachHandheldRight = "Handheld right";
        public static readonly string[] AttachOptions = { AttachLeft, AttachRight, AttachFloating, AttachHandheldLeft, AttachHandheldRight };
        public const string OpenLeftSecondary = "Left Y / B", OpenRightSecondary = "Right B", OpenLeftPrimary = "Left X / A";
        public static readonly string[] OpenOptions = { OpenLeftSecondary, OpenRightSecondary, OpenLeftPrimary };

        public static float Scale = 1f;
        public static float Distance = 0.6f;
        public static string Attach = AttachLeft;
        public static float PointerTilt = 35f;
        public static string OpenButton = OpenLeftSecondary;
        public static string DesktopKey = "RightShift";
        /// <summary>When on, the menu stays open only while the open button is held.</summary>
        public static bool HoldToOpen;
        /// <summary>When on, the menu glides after its target instead of snapping to it.</summary>
        public static bool Smooth = true;
        /// <summary>How quickly a smoothed menu catches up: higher is snappier.</summary>
        public static float SmoothSpeed = 12f;

        public static void Reset()
        {
            Scale = 1f; Distance = 0.6f; Attach = AttachLeft; PointerTilt = 35f; OpenButton = OpenLeftSecondary; DesktopKey = "RightShift"; HoldToOpen = false;
            Smooth = true; SmoothSpeed = 12f;
        }

        /// <summary>The hand that points: the one not holding the menu.</summary>
        public static bool PointerIsLeft => Attach == AttachRight || Attach == AttachHandheldRight;

        /// <summary>The menu lies in the palm and moves rigidly with the hand.</summary>
        public static bool Handheld => Attach == AttachHandheldLeft || Attach == AttachHandheldRight;

        /// <summary>The hand the menu belongs to: true for left, false for right, null when floating.</summary>
        public static bool? MenuHandIsLeft =>
            Attach == AttachLeft || Attach == AttachHandheldLeft ? true :
            Attach == AttachRight || Attach == AttachHandheldRight ? false : (bool?)null;
    }

    /// <summary>Mouse pointer for desktop testing: a ray from the camera through the cursor.</summary>
    public sealed class DesktopPointer
    {
        /// <param name="view">The camera the mouse is pointing through; the head camera when null.</param>
        public PointerState Read(IGameAdapter game, Plane plane, Camera? view = null)
        {
            var state = new PointerState();
            var mouse = Mouse.current;
            if (mouse == null) return state;
            var camera = view;
            if (camera == null)
            {
                var head = game.Head;
                if (head == null) return state;
                camera = head.GetComponent<Camera>();
                if (camera == null) camera = Camera.main;
            }
            if (camera == null) return state;

            var ray = camera.ScreenPointToRay(mouse.position.ReadValue());
            if (!plane.Raycast(ray, out var distance)) return state;
            state.Valid = true;
            state.World = ray.GetPoint(distance);
            state.Pressed = mouse.leftButton.isPressed;
            state.Scroll = Mathf.Clamp(mouse.scroll.ReadValue().y, -1f, 1f) * 60f;
            return state;
        }
    }

    /// <summary>
    /// Controller pointer. Close to the panel it is a fingertip: hover near the surface and
    /// push through to press, the way Gorilla Tag's own buttons work. Further away it is a
    /// ray with the trigger as click.
    /// </summary>
    public sealed class VrPointer
    {
        private const float TouchRange = 0.07f;
        private const float PressDepth = 0.012f;
        private bool _touchPressed;

        public PointerState Read(IGameAdapter game, Plane plane, float dt)
        {
            var state = new PointerState();
            var left = MenuPrefs.PointerIsLeft;
            if (!TryHandPose(game, left, out var position, out var rotation)) return state;

            // Fingertip: signed distance in front of the panel (the plane normal faces the user).
            var depth = plane.GetDistanceToPoint(position);
            if (depth < TouchRange && depth > -0.05f)
            {
                state.Valid = true;
                state.World = plane.ClosestPointOnPlane(position);
                // Hysteresis so a hand resting at the surface does not chatter.
                if (!_touchPressed && depth < PressDepth) _touchPressed = true;
                else if (_touchPressed && depth > PressDepth * 2.5f) _touchPressed = false;
                state.Pressed = _touchPressed || XrInput.Trigger(left);
                state.Scroll = XrInput.Stick(left).y * 600f * dt;
                return state;
            }
            _touchPressed = false;

            var direction = rotation * Quaternion.Euler(MenuPrefs.PointerTilt, 0f, 0f) * Vector3.forward;
            var ray = new Ray(position, direction);
            if (!plane.Raycast(ray, out var distance) || distance > 5f) return state;
            state.Valid = true;
            state.World = ray.GetPoint(distance);
            state.Origin = position;
            state.ShowBeam = true;
            state.Pressed = XrInput.Trigger(left);
            state.Scroll = XrInput.Stick(left).y * 600f * dt;
            return state;
        }

        private static bool TryHandPose(IGameAdapter game, bool left, out Vector3 position, out Quaternion rotation)
        {
            position = default; rotation = Quaternion.identity;
            var head = game.Head;
            var rig = head != null ? head.parent : null;
            var hand = left ? game.LeftHand : game.RightHand;

            if (XrInput.TryPose(left, out var localPosition, out var localRotation))
            {
                position = rig != null ? rig.TransformPoint(localPosition) : localPosition;
                rotation = rig != null ? rig.rotation * localRotation : localRotation;
                // The game's hand object is where the player sees their hand; prefer it for touch.
                if (hand != null) position = hand.position;
                return true;
            }
            if (hand == null) return false;
            position = hand.position;
            rotation = hand.rotation;
            return true;
        }
    }
}
