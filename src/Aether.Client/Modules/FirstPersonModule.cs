using System.Collections.Generic;
using Aether.Runtime.Logging;
using Aether.Runtime.Modules;
using UnityEngine;

namespace Aether.Client.Modules
{
    /// <summary>
    /// Shows your own view on the monitor instead of the third-person camera. Cinemachine and the game's camera
    /// follow script on the third-person rig are switched off and its camera is parented to your head, using the head
    /// camera's near clip and layers so your own head does not block the picture. Everything is put
    /// back when the module is switched off. Only the picture on this monitor changes.
    /// </summary>
    public sealed class FirstPersonModule : Aether.Runtime.Modules.Module
    {
        private readonly List<Behaviour> _disabled = new List<Behaviour>();
        private Camera? _camera;
        private Transform? _parent;
        private Vector3 _localPosition;
        private Quaternion _localRotation;
        private float _near;
        private int _mask;
        private float _fieldOfView;
        private readonly FloatSetting _fov;
        private bool _waitingLogged;

        public FirstPersonModule() => _fov = Register(new FloatSetting("fov", "Field of view", 90f, 30f, 140f, 1f));

        public override string Name => "First Person";
        public override string Description => "Your monitor shows what you see, not the third-person camera.";
        public override Category Category => Category.Visuals;

        public override void OnEnable() => _waitingLogged = false;

        public override void OnUpdate(float dt)
        {
            var game = AetherClient.Game;
            var head = game.Head;
            var rig = game.DesktopCameraRig;
            var headCamera = head != null ? head.GetComponent<Camera>() : null;

            // The player was rebuilt (or never there): forget a camera that no longer exists.
            if (_camera == null && _disabled.Count > 0) _disabled.Clear();

            if (_camera == null)
            {
                var camera = game.DesktopCamera;
                if (head == null || rig == null || camera == null || headCamera == null)
                {
                    if (!_waitingLogged) { _waitingLogged = true; Log.Info(Name, "Waiting for the game's cameras."); }
                    return;
                }
                Take(camera, head, headCamera);
            }

            // Keep Cinemachine off and the camera on the head, in case the game turns them back.
            SwitchOffCinemachine(rig);
            var t = _camera!.transform;
            if (head != null && t.parent != head) Attach(t, head);
            if (headCamera != null)
            {
                _camera.nearClipPlane = headCamera.nearClipPlane;
                _camera.cullingMask = headCamera.cullingMask;
            }
            _camera.fieldOfView = _fov.Value;
        }

        public override void OnDisable() => Release();
        public override void OnCleanup() => Release();

        private void Take(Camera camera, Transform head, Camera headCamera)
        {
            _camera = camera;
            var t = camera.transform;
            _parent = t.parent;
            _localPosition = t.localPosition;
            _localRotation = t.localRotation;
            _near = camera.nearClipPlane;
            _mask = camera.cullingMask;
            _fieldOfView = camera.fieldOfView;

            camera.nearClipPlane = headCamera.nearClipPlane;
            camera.cullingMask = headCamera.cullingMask;
            Attach(t, head);
            Log.Info(Name, "The monitor camera now follows your head.");
        }

        private static void Attach(Transform camera, Transform head)
        {
            camera.SetParent(head, false);
            camera.localPosition = Vector3.zero;
            camera.localRotation = Quaternion.identity;
        }

        private void SwitchOffCinemachine(Transform? rig)
        {
            if (rig != null) SwitchOff(rig.GetComponentsInChildren<Behaviour>(true));
            if (_camera != null) SwitchOff(_camera.GetComponents<Behaviour>());
        }

        private void SwitchOff(Behaviour[] behaviours)
        {
            foreach (var b in behaviours)
            {
                if (b == null || !b.enabled || !FirstPersonLogic.ShouldSwitchOff(b.GetType())) continue;
                b.enabled = false;
                if (!_disabled.Contains(b)) _disabled.Add(b);
            }
        }

        private void Release()
        {
            foreach (var b in _disabled)
                if (b != null) b.enabled = true;
            _disabled.Clear();

            if (_camera != null)
            {
                var t = _camera.transform;
                t.SetParent(_parent, false);
                t.localPosition = _localPosition;
                t.localRotation = _localRotation;
                _camera.nearClipPlane = _near;
                _camera.cullingMask = _mask;
                _camera.fieldOfView = _fieldOfView;
            }
            _camera = null;
            _parent = null;
        }
    }
}
