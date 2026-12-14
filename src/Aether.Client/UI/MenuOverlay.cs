using System.Collections.Generic;
using Aether.Runtime.Logging;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Aether.Client.UI
{
    /// <summary>
    /// Draws the menu with its own overlay camera, stacked on whichever camera shows it, so nothing the game draws
    /// (late transparent effects, its own overlays, the player's body) can paint over it. The menu is moved to a layer
    /// the game leaves unnamed and the overlay camera draws only that layer, after the game's camera has finished.
    /// </summary>
    internal sealed class MenuOverlay
    {
        private readonly int _layer = -1;
        private Camera? _overlay;
        private Camera? _base;
        private bool _failed;
        private bool _ready;

        /// <summary>True once the overlay camera is stacked and drawing; until then the menu stays on the default layer.</summary>
        public bool Active => _ready && !_failed && _overlay != null && _overlay.enabled;

        public MenuOverlay()
        {
            for (var i = 31; i >= 8; i--)
                if (string.IsNullOrEmpty(LayerMask.LayerToName(i))) { _layer = i; break; }
            if (_layer < 0) Log.Warn("Menu", "No free layer for the menu overlay; things the game draws late may cover the menu.");
        }

        /// <summary>Puts every object under <paramref name="root"/> on the overlay layer. Call after each rebuild.</summary>
        public void Claim(GameObject root)
        {
            var layer = Active ? _layer : 0;
            if (root.layer != layer || root.transform.childCount > 0) SetLayer(root.transform, layer);
        }

        /// <summary>Stacks the overlay camera on <paramref name="camera"/> (null hides it). Call once per frame while the menu shows.</summary>
        public void Follow(Camera? camera)
        {
            if (_layer < 0 || _failed) return;
            try
            {
                if (camera != _base) Detach();
                if (camera == null) return;

                var baseData = camera.GetUniversalAdditionalCameraData();
                if (baseData == null || baseData.renderType != CameraRenderType.Base) return;

                if (_overlay == null)
                {
                    var go = new GameObject("AetherMenuOverlay");
                    Object.DontDestroyOnLoad(go);
                    _overlay = go.AddComponent<Camera>();
                    _overlay.clearFlags = CameraClearFlags.Depth;
                    _overlay.cullingMask = 1 << _layer;
                    var data = _overlay.GetUniversalAdditionalCameraData();
                    data.renderType = CameraRenderType.Overlay;
                    data.renderPostProcessing = false;
                    data.renderShadows = false;
                }

                var t = _overlay.transform;
                if (t.parent != camera.transform)
                {
                    t.SetParent(camera.transform, false);
                    t.localPosition = Vector3.zero;
                    t.localRotation = Quaternion.identity;
                    t.localScale = Vector3.one;
                }
                _overlay.fieldOfView = camera.fieldOfView;
                _overlay.nearClipPlane = camera.nearClipPlane;
                _overlay.farClipPlane = camera.farClipPlane;
                _overlay.stereoTargetEye = camera.stereoTargetEye;
                _overlay.enabled = true;

                var stack = baseData.cameraStack;
                if (stack != null && !stack.Contains(_overlay)) stack.Add(_overlay);
                _base = camera;
                _ready = true;
            }
            catch (System.Exception ex)
            {
                // URP missing or changed: fall back to drawing the menu with the game's own camera.
                _failed = true;
                if (_overlay != null) _overlay.enabled = false;
                Log.Warn("Menu", "Could not set up the menu overlay camera; the menu draws with the game's camera.", ex);
            }
        }

        public void Hide()
        {
            if (_overlay != null) _overlay.enabled = false;
        }

        public void Dispose()
        {
            Detach();
            if (_overlay != null) Object.Destroy(_overlay.gameObject);
            _overlay = null;
        }

        private void Detach()
        {
            if (_base != null && _overlay != null)
            {
                var data = _base.GetUniversalAdditionalCameraData();
                data?.cameraStack?.Remove(_overlay);
            }
            if (_overlay != null) _overlay.enabled = false;
            _base = null;
        }

        private static readonly List<Transform> Children = new List<Transform>();

        private static void SetLayer(Transform root, int layer)
        {
            root.GetComponentsInChildren(true, Children);
            foreach (var child in Children) child.gameObject.layer = layer;
            Children.Clear();
        }
    }
}
