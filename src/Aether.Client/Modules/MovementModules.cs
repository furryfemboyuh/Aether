using Aether.Client.Game;
using Aether.Client.UI;
using Aether.Client.VR;
using Aether.Runtime.Logging;
using Aether.Runtime.Modules;
using UnityEngine;

namespace Aether.Client.Modules
{
    /// <summary>
    /// Base for modules that change how you move. Each one acts only on your own body, and only
    /// while <see cref="MovementRules"/> allows it: entering a public room undoes what the module
    /// changed and pauses it until you leave. No game code is patched and nothing is sent to
    /// other players beyond the position the game always sends.
    /// </summary>
    public abstract class MovementModule : Module
    {
        private MovementState _state = MovementState.Active;
        private bool _warnedNoBody;

        public sealed override Category Category => Category.Movement;

        public sealed override void OnEnable() { _state = MovementState.Active; _warnedNoBody = false; }

        public sealed override void OnUpdate(float dt)
        {
            var game = AetherClient.Game;
            var state = MovementRules.Check(game.InRoom, game.RoomIsPrivate);
            if (state != _state)
            {
                _state = state;
                if (state != MovementState.Active)
                {
                    Release(game.Body);
                    AetherClient.Notify(Name, MovementRules.Explain(state));
                }
            }
            if (state != MovementState.Active) return;

            var body = game.Body;
            if (body == null)
            {
                if (!_warnedNoBody) { _warnedNoBody = true; Log.Warn(Name, "The game's player is not available yet, so this module is waiting."); }
                return;
            }
            Move(game, body, Time.unscaledDeltaTime);
        }

        public sealed override void OnDisable() => Release(AetherClient.Game.Body);

        protected abstract void Move(IGameAdapter game, IPlayerBody body, float dt);
        /// <summary>Put back everything this module changed. The body is null if the game's player is gone.</summary>
        protected virtual void Release(IPlayerBody? body) { }

        private static Material? _material;
        /// <summary>A plain coloured object that only exists on this machine.</summary>
        protected static GameObject Shape(PrimitiveType type, Vector3 scale, Color color, bool solid)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = "AetherMovement";
            go.transform.localScale = scale;
            if (!solid) Object.Destroy(go.GetComponent<Collider>());
            var renderer = go.GetComponent<Renderer>();
            if (_material == null)
            {
                var source = Canvas.GetDefaultCanvasMaterial();
                if (source != null) _material = new Material(source) { hideFlags = HideFlags.HideAndDontSave };
            }
            if (_material != null) renderer.material = _material;
            renderer.material.color = color;
            return go;
        }

        protected static void Remove(ref GameObject? go)
        {
            if (go != null) Object.Destroy(go);
            go = null;
        }
    }

    public sealed class FlyModule : MovementModule
    {
        private readonly FloatSetting _speed;
        private readonly ChoiceSetting _control, _steer;

        public FlyModule()
        {
            _speed = Register(new FloatSetting("speed", "Speed (m/s)", 8f, 2f, 20f, 1f));
            _control = Register(new ChoiceSetting("control", "Control", new[] { "Hold right A", "Hold right trigger", "Left stick" }, "Hold right A"));
            _steer = Register(new ChoiceSetting("steer", "Steer with", new[] { "Head", "Right hand" }, "Head"));
        }

        public override string Name => "Fly";
        public override string Description => "Fly where you look. Hold the button, or use the left stick.";

        protected override void Move(IGameAdapter game, IPlayerBody body, float dt)
        {
            var aim = _steer.Index == 1 && game.RightHand != null ? game.RightHand : game.Head;
            var root = body.Root; var rb = body.Rigidbody;
            if (aim == null || root == null || rb == null) return;

            Vector3 direction;
            if (_control.Index == 2)
            {
                var stick = XrInput.Stick(true);
                if (stick.sqrMagnitude < 0.09f) return;
                direction = aim.forward * stick.y + aim.right * stick.x;
            }
            else
            {
                if (!(_control.Index == 0 ? XrInput.Primary(false) : XrInput.Trigger(false))) return;
                direction = aim.forward;
            }
            root.position += direction * (_speed.Value * dt);
            rb.linearVelocity = Vector3.zero;
        }
    }

    public sealed class PlatformsModule : MovementModule
    {
        private readonly ChoiceSetting _shape;
        private readonly BoolSetting _visible;
        private GameObject? _left, _right;

        public PlatformsModule()
        {
            _shape = Register(new ChoiceSetting("shape", "Shape", new[] { "Flat", "Small", "Ball" }, "Flat"));
            _visible = Register(new BoolSetting("visible", "Visible", true));
        }

        public override string Name => "Platforms";
        public override string Description => "Hold grip to put a platform under that hand.";

        protected override void Move(IGameAdapter game, IPlayerBody body, float dt)
        {
            Hand(ref _left, game.LeftHand, XrInput.Grip(true));
            Hand(ref _right, game.RightHand, XrInput.Grip(false));
        }

        private void Hand(ref GameObject? platform, Transform? hand, bool held)
        {
            if (!held || hand == null) { Remove(ref platform); return; }
            if (platform != null) return;
            var ball = _shape.Index == 2;
            var scale = ball ? Vector3.one * 0.3f : _shape.Index == 1 ? new Vector3(0.025f, 0.15f, 0.2f) : new Vector3(0.025f, 0.3f, 0.4f);
            platform = Shape(ball ? PrimitiveType.Sphere : PrimitiveType.Cube, scale, Theme.WithAlpha(Theme.Accent, 0.7f), solid: true);
            platform.GetComponent<Renderer>().enabled = _visible.Value;
            platform.transform.SetPositionAndRotation(hand.position, hand.rotation);
        }

        protected override void Release(IPlayerBody? body) { Remove(ref _left); Remove(ref _right); }
    }

    public sealed class SpeedBoostModule : MovementModule
    {
        private readonly FloatSetting _factor;
        private float _baseMax, _baseMultiplier;
        private bool _saved;

        public SpeedBoostModule() => _factor = Register(new FloatSetting("factor", "Boost (x)", 1.3f, 1f, 2f, 0.05f));

        public override string Name => "Speed Boost";
        public override string Description => "Raises how fast your arms can throw you.";

        protected override void Move(IGameAdapter game, IPlayerBody body, float dt)
        {
            if (!_saved) { _baseMax = body.MaxJumpSpeed; _baseMultiplier = body.JumpMultiplier; _saved = true; }
            var (max, multiplier) = MovementMath.Boost(_baseMax, _baseMultiplier, _factor.Value);
            body.MaxJumpSpeed = max; body.JumpMultiplier = multiplier;
        }

        protected override void Release(IPlayerBody? body)
        {
            if (_saved && body != null) { body.MaxJumpSpeed = _baseMax; body.JumpMultiplier = _baseMultiplier; }
            _saved = false;
        }
    }

    public sealed class GravityModule : MovementModule
    {
        private readonly ChoiceSetting _mode;
        public GravityModule() => _mode = Register(new ChoiceSetting("mode", "Gravity", new[] { "Low", "Zero", "High" }, "Low"));

        public override string Name => "Gravity";
        public override string Description => "Low, zero or high gravity for yourself.";

        protected override void Move(IGameAdapter game, IPlayerBody body, float dt)
        {
            var rb = body.Rigidbody;
            if (rb != null) rb.linearVelocity += Vector3.up * (MovementMath.GravityLift(_mode.Value, -Physics.gravity.y) * dt);
        }
    }

    public sealed class GlideModule : MovementModule
    {
        private readonly FloatSetting _fall;
        public GlideModule() => _fall = Register(new FloatSetting("fall", "Fall speed (m/s)", 2f, 0.5f, 6f, 0.5f));

        public override string Name => "Glide";
        public override string Description => "Limits how fast you fall.";

        protected override void Move(IGameAdapter game, IPlayerBody body, float dt)
        {
            var rb = body.Rigidbody;
            if (rb == null) return;
            var v = rb.linearVelocity;
            var limited = MovementMath.LimitFall(v.y, _fall.Value);
            if (limited != v.y) rb.linearVelocity = new Vector3(v.x, limited, v.z);
        }
    }

    public sealed class NoclipModule : MovementModule
    {
        private readonly ChoiceSetting _control;
        private bool _active, _bodyWas, _headWas, _detectWas;
        private int _layersWas;

        public NoclipModule() => _control = Register(new ChoiceSetting("control", "Control", new[] { "Hold right trigger", "Hold right grip", "Always" }, "Hold right trigger"));

        public override string Name => "Noclip";
        public override string Description => "Pass through walls while held. Pair it with Fly.";

        protected override void Move(IGameAdapter game, IPlayerBody body, float dt)
        {
            var want = _control.Index == 2 || (_control.Index == 0 ? XrInput.Trigger(false) : XrInput.Grip(false));
            if (want == _active) return;
            if (want) Enter(body); else Leave(body);
        }

        private void Enter(IPlayerBody body)
        {
            var b = body.BodyCollider; var h = body.HeadCollider; var rb = body.Rigidbody;
            _bodyWas = b != null && b.enabled; _headWas = h != null && h.enabled; _detectWas = rb != null && rb.detectCollisions;
            _layersWas = body.LocomotionLayers;
            if (b != null) b.enabled = false;
            if (h != null) h.enabled = false;
            if (rb != null) rb.detectCollisions = false;
            body.LocomotionLayers = 0;
            _active = true;
        }

        private void Leave(IPlayerBody body)
        {
            var b = body.BodyCollider; var h = body.HeadCollider; var rb = body.Rigidbody;
            if (b != null) b.enabled = _bodyWas;
            if (h != null) h.enabled = _headWas;
            if (rb != null) rb.detectCollisions = _detectWas;
            body.LocomotionLayers = _layersWas;
            _active = false;
        }

        protected override void Release(IPlayerBody? body)
        {
            if (_active && body != null) Leave(body);
            _active = false;
        }
    }

    public sealed class LongArmsModule : MovementModule
    {
        private readonly FloatSetting _length;
        private Vector3 _original;
        private bool _saved;

        public LongArmsModule() => _length = Register(new FloatSetting("length", "Arm length (x)", 1.2f, 1f, 1.6f, 0.05f));

        public override string Name => "Long Arms";
        public override string Description => "Makes your reach longer.";

        protected override void Move(IGameAdapter game, IPlayerBody body, float dt)
        {
            var root = body.Root;
            if (root == null) return;
            if (!_saved) { _original = root.localScale; _saved = true; }
            root.localScale = _original * _length.Value;
        }

        protected override void Release(IPlayerBody? body)
        {
            var root = body?.Root;
            if (_saved && root != null) root.localScale = _original;
            _saved = false;
        }
    }

    public sealed class CheckpointModule : MovementModule
    {
        private readonly Edge _go = new Edge();
        private GameObject? _marker;
        private Vector3 _rootAtMarker;

        public override string Name => "Checkpoint";
        public override string Description => "Right grip sets a point. Right A takes you back to it.";

        protected override void Move(IGameAdapter game, IPlayerBody body, float dt)
        {
            var hand = game.RightHand; var root = body.Root; var rb = body.Rigidbody;
            if (hand == null || root == null) return;
            if (XrInput.Grip(false))
            {
                if (_marker == null) _marker = Shape(PrimitiveType.Sphere, Vector3.one * 0.2f, Theme.Accent, solid: false);
                _marker.transform.position = hand.position;
                _rootAtMarker = root.position;
            }
            if (_marker != null && _go.Pressed(XrInput.Primary(false)))
            {
                body.MoveRootTo(_rootAtMarker);
                if (rb != null) rb.linearVelocity = Vector3.zero;
            }
        }

        protected override void Release(IPlayerBody? body) => Remove(ref _marker);
    }

    public sealed class DashModule : MovementModule
    {
        private readonly FloatSetting _power;
        private readonly Edge _press = new Edge();
        private readonly Cooldown _cooldown = new Cooldown();

        public DashModule() => _power = Register(new FloatSetting("power", "Power (m/s)", 8f, 2f, 15f, 1f));

        public override string Name => "Dash";
        public override string Description => "Press right A for a burst in the direction you look.";

        protected override void Move(IGameAdapter game, IPlayerBody body, float dt)
        {
            var head = game.Head; var rb = body.Rigidbody;
            if (head == null || rb == null) return;
            if (_press.Pressed(XrInput.Primary(false)) && _cooldown.TryUse(Time.unscaledTime, 0.5f))
                rb.linearVelocity += head.forward * _power.Value;
        }
    }

    public sealed class IronManModule : MovementModule
    {
        private readonly FloatSetting _thrust;
        public IronManModule() => _thrust = Register(new FloatSetting("thrust", "Thrust", 12f, 4f, 25f, 1f));

        public override string Name => "Iron Man";
        public override string Description => "Hand thrusters: left X and right A push away from your palms.";

        protected override void Move(IGameAdapter game, IPlayerBody body, float dt)
        {
            var rb = body.Rigidbody;
            if (rb == null) return;
            if (XrInput.Primary(true) && game.LeftHand != null) rb.linearVelocity += -game.LeftHand.right * (_thrust.Value * dt);
            if (XrInput.Primary(false) && game.RightHand != null) rb.linearVelocity += game.RightHand.right * (_thrust.Value * dt);
        }
    }

    public sealed class RewindModule : MovementModule
    {
        private struct Moment { public Vector3 Root, Velocity; }
        private readonly History<Moment> _history = new History<Moment>(3600);

        public override string Name => "Rewind";
        public override string Description => "Hold right trigger to travel back along your own path.";

        protected override void Move(IGameAdapter game, IPlayerBody body, float dt)
        {
            var root = body.Root; var rb = body.Rigidbody;
            if (root == null || rb == null) return;
            if (!XrInput.Trigger(false))
            {
                _history.Push(new Moment { Root = root.position, Velocity = rb.linearVelocity });
                return;
            }
            if (!_history.TryPop(out var moment)) return;
            body.MoveRootTo(moment.Root);
            rb.linearVelocity = -moment.Velocity;
        }

        protected override void Release(IPlayerBody? body) => _history.Clear();
    }

    public sealed class ElevatorModule : MovementModule
    {
        private readonly FloatSetting _speed;
        public ElevatorModule() => _speed = Register(new FloatSetting("speed", "Speed (m/s)", 4f, 1f, 10f, 0.5f));

        public override string Name => "Elevator";
        public override string Description => "Right trigger rises, right grip sinks.";

        protected override void Move(IGameAdapter game, IPlayerBody body, float dt)
        {
            var rb = body.Rigidbody;
            if (rb == null) return;
            bool up = XrInput.Trigger(false), down = XrInput.Grip(false);
            if (!up && !down) return;
            var v = rb.linearVelocity;
            rb.linearVelocity = new Vector3(v.x, up == down ? 0f : up ? _speed.Value : -_speed.Value, v.z);
        }
    }

    public sealed class SlideControlModule : MovementModule
    {
        private float _original;
        private bool _saved;

        public override string Name => "Slide Control";
        public override string Description => "Full steering on ice and other slippery ground.";

        protected override void Move(IGameAdapter game, IPlayerBody body, float dt)
        {
            if (!_saved) { _original = body.SlideControl; _saved = true; }
            body.SlideControl = 1f;
        }

        protected override void Release(IPlayerBody? body)
        {
            if (_saved && body != null) body.SlideControl = _original;
            _saved = false;
        }
    }

    public sealed class GrappleModule : MovementModule
    {
        private const float Range = 30f;
        private readonly FloatSetting _pull;
        private readonly Hook _left = new Hook(), _right = new Hook();

        private sealed class Hook
        {
            public bool Attached, Held;
            public Vector3 Point;
            public GameObject? Line;
        }

        public GrappleModule() => _pull = Register(new FloatSetting("pull", "Pull strength", 20f, 5f, 40f, 1f));

        public override string Name => "Grapple";
        public override string Description => "Hold grip to hook what your hand points at and pull yourself in.";

        protected override void Move(IGameAdapter game, IPlayerBody body, float dt)
        {
            Hand(_left, game.LeftHand, XrInput.Grip(true), body, dt);
            Hand(_right, game.RightHand, XrInput.Grip(false), body, dt);
        }

        private void Hand(Hook hook, Transform? hand, bool held, IPlayerBody body, float dt)
        {
            var rb = body.Rigidbody;
            if (!held || hand == null || rb == null) { Drop(hook); hook.Held = false; return; }
            if (!hook.Held)
            {
                hook.Held = true;
                // One try per squeeze: a miss does nothing until the grip is released and pressed again.
                if (Physics.Raycast(hand.position, hand.forward, out var hit, Range, body.LocomotionLayers, QueryTriggerInteraction.Ignore))
                {
                    hook.Attached = true;
                    hook.Point = hit.point;
                }
            }
            if (!hook.Attached) return;
            rb.linearVelocity += (hook.Point - hand.position).normalized * (_pull.Value * dt);
            Draw(hook, hand.position);
        }

        private static void Draw(Hook hook, Vector3 from)
        {
            if (hook.Line == null)
            {
                hook.Line = new GameObject("AetherGrapple");
                var created = hook.Line.AddComponent<LineRenderer>();
                var source = Canvas.GetDefaultCanvasMaterial();
                if (source != null) created.material = new Material(source);
                created.positionCount = 2; created.useWorldSpace = true;
                created.startWidth = created.endWidth = 0.02f;
                created.startColor = created.endColor = Theme.Accent;
            }
            var line = hook.Line.GetComponent<LineRenderer>();
            line.SetPosition(0, from); line.SetPosition(1, hook.Point);
        }

        private static void Drop(Hook hook)
        {
            hook.Attached = false;
            if (hook.Line != null) Object.Destroy(hook.Line);
            hook.Line = null;
        }

        protected override void Release(IPlayerBody? body) { Drop(_left); Drop(_right); _left.Held = _right.Held = false; }
    }
}
