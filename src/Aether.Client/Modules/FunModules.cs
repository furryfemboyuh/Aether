#if HAVE_GAME
using System;
using System.Runtime.CompilerServices;
using Aether.Runtime.Modules;
using GorillaLocomotion;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Aether.Client.Modules
{
    /// <summary>Base for local fun/visual mods ported from iiMenu Fun. They only affect the local player.</summary>
    public abstract class FunModule : Module
    {
        public sealed override Category Category => Category.Fun;

        public sealed override void OnUpdate(float dt)
        {
            try { Tick(dt); }
            catch { /* game type missing or not ready; fail soft */ }
        }

        protected virtual void Tick(float dt) { }

        [MethodImpl(MethodImplOptions.NoInlining)]
        protected static VRRig? LocalRig() => VRRig.LocalRig;

        [MethodImpl(MethodImplOptions.NoInlining)]
        protected static GorillaTagger? Tagger() => GorillaTagger.hasInstance ? GorillaTagger.Instance : null;

        [MethodImpl(MethodImplOptions.NoInlining)]
        protected static GTPlayer? Player() => GTPlayer.hasInstance ? GTPlayer.Instance : null;

        [MethodImpl(MethodImplOptions.NoInlining)]
        protected static bool RigReady() => LocalRig() != null && LocalRig()!.enabled;
    }

    // ---- Head mods ----

    public sealed class FixHeadModule : FunModule
    {
        public override string Name => "Fix Head";
        public override string Description => "Resets your head tracking offset to normal.";
        protected override void Tick(float dt)
        {
            var rig = LocalRig(); if (rig == null) return;
            rig.head.trackingRotationOffset = Vector3.zero;
        }
    }

    public sealed class UpsideDownHeadModule : FunModule
    {
        public override string Name => "Upside Down Head";
        public override string Description => "Flips your head upside down.";
        protected override void Tick(float dt)
        {
            var rig = LocalRig(); if (rig == null) return;
            rig.head.trackingRotationOffset.z = 180f;
        }
    }

    public sealed class BrokenNeckModule : FunModule
    {
        public override string Name => "Broken Neck";
        public override string Description => "Tilts your head sideways like a broken neck.";
        protected override void Tick(float dt)
        {
            var rig = LocalRig(); if (rig == null) return;
            rig.head.trackingRotationOffset.z = 90f;
        }
    }

    public sealed class BackwardsHeadModule : FunModule
    {
        public override string Name => "Backwards Head";
        public override string Description => "Turns your head around backwards.";
        protected override void Tick(float dt)
        {
            var rig = LocalRig(); if (rig == null) return;
            rig.head.trackingRotationOffset.y = 180f;
        }
    }

    public sealed class SidewaysHeadModule : FunModule
    {
        public override string Name => "Sideways Head";
        public override string Description => "Turns your head to the side.";
        protected override void Tick(float dt)
        {
            var rig = LocalRig(); if (rig == null) return;
            rig.head.trackingRotationOffset.y = 90f;
        }
    }

    public sealed class HeadBangModule : FunModule
    {
        private float _lastBangTime;
        private const float Bpm = 159f;
        public override string Name => "Head Bang";
        public override string Description => "Makes your head bang to the beat.";
        protected override void Tick(float dt)
        {
            var rig = LocalRig(); if (rig == null) return;
            if (Time.time > _lastBangTime)
            {
                rig.head.trackingRotationOffset.x = 50f;
                _lastBangTime = Time.time + 60f / Bpm;
            }
            else
                rig.head.trackingRotationOffset.x = Mathf.Lerp(rig.head.trackingRotationOffset.x, 0f, 0.1f);
        }
    }

    public abstract class SpinHeadModule : FunModule
    {
        private readonly FloatSetting _speed;
        private readonly char _axis;
        protected SpinHeadModule(string axisName, char axis)
        {
            _axis = axis;
            _speed = Register(new FloatSetting("speed", "Spin speed", 10f, 1f, 200f, 1f));
        }
        public override string Description => $"Spins your head around the {_axis} axis.";
        protected override void Tick(float dt)
        {
            var rig = LocalRig(); if (rig == null) return;
            float add = _speed.Value;
            if (rig.enabled)
            {
                var off = rig.head.trackingRotationOffset;
                switch (_axis)
                {
                    case 'x': off.x += add; break;
                    case 'y': off.y += add; break;
                    case 'z': off.z += add; break;
                }
                rig.head.trackingRotationOffset = off;
            }
            else
            {
                var t = rig.head.rigTarget.transform;
                Vector3 e = t.rotation.eulerAngles;
                switch (_axis)
                {
                    case 'x': e.x += add; break;
                    case 'y': e.y += add; break;
                    case 'z': e.z += add; break;
                }
                t.rotation = Quaternion.Euler(e);
            }
        }
    }

    public sealed class SpinHeadXModule : SpinHeadModule
    {
        public SpinHeadXModule() : base("X", 'x') { }
        public override string Name => "Spin Head X";
    }

    public sealed class SpinHeadYModule : SpinHeadModule
    {
        public SpinHeadYModule() : base("Y", 'y') { }
        public override string Name => "Spin Head Y";
    }

    public sealed class SpinHeadZModule : SpinHeadModule
    {
        public SpinHeadZModule() : base("Z", 'z') { }
        public override string Name => "Spin Head Z";
    }

    public abstract class SpazHeadModule : FunModule
    {
        private readonly char _axis;
        protected SpazHeadModule(string axisName, char axis) { _axis = axis; }
        public override string Description => $"Randomly snaps your head rotation on the {_axis} axis.";
        protected override void Tick(float dt)
        {
            var rig = LocalRig(); if (rig == null) return;
            int offset = UnityEngine.Random.Range(0, 360);
            var v = rig.head.trackingRotationOffset;
            switch (_axis)
            {
                case 'x': v.x = offset; break;
                case 'y': v.y = offset; break;
                case 'z': v.z = offset; break;
            }
            rig.head.trackingRotationOffset = v;
        }
    }

    public sealed class SpazHeadXModule : SpazHeadModule
    {
        public SpazHeadXModule() : base("X", 'x') { }
        public override string Name => "Spaz Head X";
    }

    public sealed class SpazHeadYModule : SpazHeadModule
    {
        public SpazHeadYModule() : base("Y", 'y') { }
        public override string Name => "Spaz Head Y";
    }

    public sealed class SpazHeadZModule : SpazHeadModule
    {
        public SpazHeadZModule() : base("Z", 'z') { }
        public override string Name => "Spaz Head Z";
    }

    // ---- Hands / input ----

    public sealed class FlipHandsModule : FunModule
    {
        public override string Name => "Flip Hands";
        public override string Description => "Swaps your left and right hand positions and rotations.";
        protected override void Tick(float dt)
        {
            var tagger = Tagger(); var player = Player();
            if (tagger == null || player == null) return;
            Vector3 lh = tagger.leftHandTransform.position;
            Vector3 rh = tagger.rightHandTransform.position;
            Quaternion lhr = tagger.leftHandTransform.rotation;
            Quaternion rhr = tagger.rightHandTransform.rotation;
            player.GetControllerTransform(false).transform.position = lh;
            player.GetControllerTransform(true).transform.position = rh;
            player.GetControllerTransform(false).transform.rotation = lhr;
            player.GetControllerTransform(true).transform.rotation = rhr;
        }
    }

    public sealed class AutoClickerModule : FunModule
    {
        private bool _state;
        public override string Name => "Auto Clicker";
        public override string Description => "Rapidly toggles your trigger click while holding trigger.";
        protected override void Tick(float dt)
        {
            var poller = ControllerInputPoller.instance; var rig = LocalRig();
            if (poller == null || rig == null) return;
            _state = !_state;
            float v = _state ? 1f : 0f;
            if (poller.leftControllerIndexFloat > 0.5f)
            {
                poller.leftControllerIndexFloat = v;
                rig.leftHand.calcT = v;
                rig.leftHand.MapMyFinger(1f);
            }
            if (poller.rightControllerIndexFloat > 0.5f)
            {
                poller.rightControllerIndexFloat = v;
                rig.rightHand.calcT = v;
                rig.rightHand.MapMyFinger(1f);
            }
        }
    }

    // ---- Camera mods ----

    public abstract class FreeCamStyleModule : FunModule
    {
        protected GameObject? CamObject;
        protected Camera? Cam;

        protected void EnsureCamera()
        {
            var tagger = Tagger(); if (tagger == null) return;
            if (CamObject == null)
            {
                CamObject = new GameObject("Aether_CameraObj");
                CamObject.transform.position = tagger.headCollider.transform.position;
                Cam = CamObject.AddComponent<Camera>();
                Cam.nearClipPlane = 0.01f;
                Cam.cameraType = CameraType.Game;
            }
        }

        public override void OnDisable()
        {
            if (CamObject != null)
            {
                if (Cam != null) Object.Destroy(Cam);
                Object.Destroy(CamObject);
                CamObject = null;
                Cam = null;
            }
        }
    }

    public sealed class ThirdPersonCameraModule : FreeCamStyleModule
    {
        public override string Name => "Third Person Camera";
        public override string Description => "Shows a third person camera view.";
        protected override void Tick(float dt)
        {
            var tagger = Tagger(); if (tagger == null) return;
            EnsureCamera(); if (CamObject == null) return;
            CamObject.transform.position = tagger.bodyCollider.transform.TransformPoint(new Vector3(0f, 0.5f, -1.5f));
            CamObject.transform.rotation = tagger.headCollider.transform.rotation;
        }
    }

    public sealed class FlipCameraModule : FreeCamStyleModule
    {
        public override string Name => "Flip Camera";
        public override string Description => "Flips your camera view 180 degrees.";
        protected override void Tick(float dt)
        {
            var tagger = Tagger(); if (tagger == null) return;
            EnsureCamera(); if (CamObject == null) return;
            CamObject.transform.position = tagger.headCollider.transform.position;
            CamObject.transform.rotation = tagger.headCollider.transform.rotation * Quaternion.Euler(0f, 180f, 0f);
        }
    }

    public sealed class NauseaModule : FreeCamStyleModule
    {
        public override string Name => "Nausea";
        public override string Description => "Applies a wobbly nausea camera effect.";
        protected override void Tick(float dt)
        {
            var tagger = Tagger(); if (tagger == null) return;
            EnsureCamera(); if (CamObject == null) return;
            float intensity = 15f;
            CamObject.transform.position = tagger.headCollider.transform.position;
            CamObject.transform.rotation = tagger.headCollider.transform.rotation * Quaternion.Euler(
                Mathf.Sin(Time.time) * intensity,
                Mathf.Cos(Time.time * 0.7f) * intensity,
                Mathf.Sin(Time.time * 1.3f) * intensity);
        }
    }

    public sealed class FreecamModule : FreeCamStyleModule
    {
        private readonly FloatSetting _speed;
        private Vector3 _velocity;
        public FreecamModule()
        {
            _speed = Register(new FloatSetting("speed", "Speed", 5f, 1f, 30f, 0.5f));
        }
        public override string Name => "Freecam";
        public override string Description => "Fly a free camera with your left stick / right stick vertical.";
        protected override void Tick(float dt)
        {
            var tagger = Tagger(); var player = Player();
            if (tagger == null || player == null) return;
            EnsureCamera(); if (CamObject == null) return;

            Vector2 leftStick = Vector2.zero;
            Vector2 rightStick = Vector2.zero;
            var poller = ControllerInputPoller.instance;
            if (poller != null)
            {
                leftStick = poller.leftControllerPrimary2DAxis;
                rightStick = poller.rightControllerPrimary2DAxis;
            }

            Vector3 inputDirection = new Vector3(leftStick.x, rightStick.y, leftStick.y);
            Vector3 playerForward = player.bodyCollider.transform.forward;
            playerForward.y = 0f; playerForward.Normalize();
            Vector3 playerRight = player.bodyCollider.transform.right;
            playerRight.y = 0f; playerRight.Normalize();

            Vector3 velocity = inputDirection.x * playerRight + inputDirection.y * Vector3.up + inputDirection.z * playerForward;
            velocity *= _speed.Value;
            _velocity = Vector3.Lerp(_velocity, velocity, 0.12875f);
            CamObject.transform.position += _velocity * Time.unscaledDeltaTime;
            CamObject.transform.rotation = tagger.headCollider.transform.rotation;
        }
    }

    public sealed class CameraFovModule : FreeCamStyleModule
    {
        private readonly FloatSetting _fov;
        public CameraFovModule()
        {
            _fov = Register(new FloatSetting("fov", "FOV", 90f, 30f, 170f, 1f));
        }
        public override string Name => "Camera FOV";
        public override string Description => "Changes your camera field of view.";
        protected override void Tick(float dt)
        {
            var tagger = Tagger(); if (tagger == null) return;
            EnsureCamera(); if (CamObject == null || Cam == null) return;
            CamObject.transform.position = tagger.headCollider.transform.position;
            CamObject.transform.rotation = tagger.headCollider.transform.rotation;
            Cam.fieldOfView = _fov.Value;
        }
        public override void OnDisable()
        {
            base.OnDisable();
            var cam = Camera.main;
            if (cam != null) cam.fieldOfView = 60f;
        }
    }

    public sealed class FixCameraFovModule : FunModule
    {
        public override string Name => "Fix Camera FOV";
        public override string Description => "Resets camera field of view to the default (60).";
        protected override void Tick(float dt)
        {
            var cam = Camera.main;
            if (cam != null) cam.fieldOfView = 60f;
        }
    }
}
#endif
