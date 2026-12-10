using System;
using System.Collections.Generic;
using System.Reflection;
using Aether.Runtime.Logging;
using Aether.Runtime.Modules;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Aether.Client.Modules
{
    /// <summary>
    /// Left-click an in-game button on your monitor to press it, the way a hand would. A ray goes
    /// from the camera through the cursor; the nearest button within reach is pressed through the
    /// game's own Click method, so its usual checks and cooldowns still apply. Solid walls block the ray.
    /// </summary>
    public sealed class ButtonClickerModule : Aether.Runtime.Modules.Module
    {
        private static readonly Dictionary<Type, MethodInfo?> ClickMethods = new Dictionary<Type, MethodInfo?>();
        private readonly FloatSetting _reach;
        private readonly RaycastHit[] _hits = new RaycastHit[32];
        private bool _warned;

        public ButtonClickerModule() => _reach = Register(new FloatSetting("reach", "Reach (metres)", 5f, 1f, 10f, 0.5f));

        public override string Name => "PC Button Clicker";
        public override string Description => "Left-click in-game buttons with your mouse.";
        public override Category Category => Category.Misc;

        public override void OnEnable() => _warned = false;

        public override void OnUpdate(float dt)
        {
            var mouse = Mouse.current;
            if (mouse == null || !mouse.leftButton.wasPressedThisFrame) return;
            if (AetherClient.Menu != null && AetherClient.Menu.IsOpen) return;

            var camera = FlatCamera();
            if (camera == null)
            {
                if (!_warned) { _warned = true; Log.Warn(Name, "No camera to click through yet."); }
                return;
            }

            var ray = camera.ScreenPointToRay(mouse.position.ReadValue());
            var count = Physics.RaycastNonAlloc(ray, _hits, _reach.Value, ~0, QueryTriggerInteraction.Collide);
            Array.Sort(_hits, 0, count, HitDistance.Instance);
            var self = AetherClient.Game.Body?.Root;

            for (var i = 0; i < count; i++)
            {
                var collider = _hits[i].collider;
                if (collider == null) continue;
                if (self != null && collider.transform.IsChildOf(self)) continue;
                if (TryPress(collider)) return;
                if (!collider.isTrigger) return; // a wall or floor in the way
            }
        }

        private static Camera? FlatCamera()
        {
            var game = AetherClient.Game;
            var camera = game.DesktopCamera;
            if (camera != null) return camera;
            var head = game.Head;
            camera = head != null ? head.GetComponent<Camera>() : null;
            return camera != null ? camera : Camera.main;
        }

        private bool TryPress(Collider collider)
        {
            foreach (var behaviour in collider.GetComponentsInParent<MonoBehaviour>())
            {
                if (behaviour == null) continue;
                var type = behaviour.GetType();
                if (!ClickMethods.TryGetValue(type, out var click))
                    ClickMethods[type] = click = ClickTarget.ClickMethod(type);
                if (click == null) continue;
                try
                {
                    click.Invoke(behaviour, new object[] { false });
                }
                catch (TargetInvocationException ex)
                {
                    Log.Error(Name, $"Pressing {type.Name} on '{behaviour.name}' failed.", ex.InnerException ?? ex);
                    AetherClient.Notify(Name, "That button could not be pressed. See the log.");
                }
                return true;
            }
            return false;
        }

        private sealed class HitDistance : IComparer<RaycastHit>
        {
            public static readonly HitDistance Instance = new HitDistance();
            public int Compare(RaycastHit a, RaycastHit b) => a.distance.CompareTo(b.distance);
        }
    }
}
