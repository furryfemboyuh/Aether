using Aether.Client.Game;
using UnityEngine;

namespace Aether.Client.VR
{
    /// <summary>Decides where the menu sits: above the off hand, floating where it was opened, or in front of the camera on desktop.</summary>
    public sealed class MenuAnchor
    {
        private Vector3 _floatLocalPosition;
        private Quaternion _floatLocalRotation = Quaternion.identity;
        private bool _floatPlaced;
        private Vector3 _position;
        private Quaternion _rotation = Quaternion.identity;
        private bool _hasPose;

        /// <summary>Call when the menu opens so a floating menu is placed in front of the player again.</summary>
        public void Reset() { _floatPlaced = false; _hasPose = false; }

        /// <param name="vr">False to lock the menu in front of a flat-screen camera.</param>
        /// <param name="flatView">That camera's transform; the head camera is used when null.</param>
        /// <param name="halfHeight">Half the menu's world height, so it sits above the hand rather than through it.</param>
        public bool TryGetPose(IGameAdapter game, bool vr, float halfHeight, float dt, out Vector3 position, out Quaternion rotation, Transform? flatView = null)
        {
            position = _position; rotation = _rotation;
            // On a flat screen the menu belongs to whichever camera draws that screen.
            var head = !vr && flatView != null ? flatView : game.Head;
            if (head == null) return false;

            Vector3 targetPosition; Quaternion targetRotation;
            var hand = MenuPrefs.Attach == MenuPrefs.AttachLeft ? game.LeftHand : MenuPrefs.Attach == MenuPrefs.AttachRight ? game.RightHand : null;

            if (!vr)
            {
                // Desktop: locked in front of the camera so the mouse can always reach it.
                targetPosition = head.position + head.forward * Mathf.Max(0.45f, MenuPrefs.Distance);
                targetRotation = head.rotation;
                _hasPose = false; // no smoothing; a head-locked panel must not lag
            }
            else if (hand != null)
            {
                // Above the hand with a gap, tilted to face the eyes; never intersects the hand.
                var toHead = (head.position - hand.position).normalized;
                targetPosition = hand.position + Vector3.up * (halfHeight + 0.07f) + toHead * 0.03f;
                targetRotation = Quaternion.LookRotation(targetPosition - head.position, Vector3.up);
            }
            else
            {
                var rig = head.parent;
                if (!_floatPlaced)
                {
                    var flatForward = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
                    if (flatForward.sqrMagnitude < 0.01f) flatForward = head.forward;
                    var worldPosition = head.position + flatForward * Mathf.Max(0.35f, MenuPrefs.Distance) + Vector3.down * 0.05f;
                    var worldRotation = Quaternion.LookRotation(worldPosition - head.position, Vector3.up);
                    _floatLocalPosition = rig != null ? rig.InverseTransformPoint(worldPosition) : worldPosition;
                    _floatLocalRotation = rig != null ? Quaternion.Inverse(rig.rotation) * worldRotation : worldRotation;
                    _floatPlaced = true;
                    _hasPose = false;
                }
                // Stored relative to the play space so it travels with the player.
                targetPosition = rig != null ? rig.TransformPoint(_floatLocalPosition) : _floatLocalPosition;
                targetRotation = rig != null ? rig.rotation * _floatLocalRotation : _floatLocalRotation;
            }

            if (!_hasPose || !vr)
            {
                _position = targetPosition; _rotation = targetRotation; _hasPose = true;
            }
            else
            {
                // Light smoothing removes controller jitter without feeling laggy.
                var k = 1f - Mathf.Exp(-22f * dt);
                _position = Vector3.Lerp(_position, targetPosition, k);
                _rotation = Quaternion.Slerp(_rotation, targetRotation, k);
            }
            position = _position; rotation = _rotation;
            return true;
        }
    }
}
