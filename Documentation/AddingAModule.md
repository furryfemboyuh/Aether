# Adding a module

A module is one class. Put it in `src/Aether.Client/Modules/`, give it a public
parameterless constructor, and it is discovered, listed in the menu, saved in profiles
and bindable to a key with no further wiring.

```csharp
using Aether.Runtime.Modules;
using UnityEngine;

namespace Aether.Client.Modules
{
    public sealed class FieldOfViewModule : Module
    {
        private readonly FloatSetting _fov;
        private float _original;

        public FieldOfViewModule()
        {
            // key (stored in the profile), label (shown in the menu), default, min, max, step
            _fov = Register(new FloatSetting("fov", "Field of view", 90f, 60f, 110f, 1f));
            _fov.Changed += () => { if (Enabled) Apply(); };
        }

        public override string Name => "Desktop FOV";
        public override string Description => "Field of view of the desktop window.";
        public override Category Category => Category.Visuals;
        public override string DefaultKeybind => "";      // e.g. "F6"
        public override bool EnabledByDefault => false;

        public override void OnEnable()
        {
            var camera = Camera.main;
            if (camera == null) return;
            _original = camera.fieldOfView;
            Apply();
        }

        public override void OnDisable()
        {
            var camera = Camera.main;
            if (camera != null) camera.fieldOfView = _original;
        }

        private void Apply()
        {
            var camera = Camera.main;
            if (camera != null) camera.fieldOfView = _fov.Value;
        }
    }
}
```

## Lifecycle

| Callback | When |
|---|---|
| `OnInit()` | Once, when the module is registered. `Runtime` is set. |
| `OnEnable()` | Each time it is switched on. `Enabled` becomes true *after* this returns. |
| `OnUpdate(float dt)` | Every frame while enabled. |
| `OnDisable()` | Each time it is switched off. Undo everything `OnEnable` did. |
| `OnCleanup()` | Once at shutdown, after `OnDisable`. |

Every callback runs inside a guard. An exception is logged with the module's name and
the others carry on. A module whose `OnUpdate` throws three times in a row is switched
off and the player is told; a module whose `OnEnable` throws stays off.

## Settings

| Type | Menu control |
|---|---|
| `BoolSetting(key, label, default)` | Switch |
| `FloatSetting(key, label, default, min, max, step)` | Slider |
| `ChoiceSetting(key, label, options, default)` | Cycle button |
| `ColorSetting(key, label, "#RRGGBB")` | Colour presets and hue bar |

Call `Register(...)` in the constructor. Values load from the profile before
`OnEnable`, clamp to their range, and a value of the wrong type in a profile is reported
and ignored rather than crashing. Subscribe to `Changed` to react while enabled.

## Services

- `AetherClient.Hud` — `SetLine(id, order, text)`, `RemoveLine(id)`, `Toast(title, text)`.
- `AetherClient.Game` — read-only facts about the game (in a room, room name, player
  count, head and hand transforms). It is a `NullGameAdapter` outside Gorilla Tag, so
  modules never need a null check for "is the game there".
- `Runtime.Events` — publish/subscribe (`ModuleToggled`, `ModuleFaultedEvent`,
  `ProfileApplied`, or your own types).
- `Log.Info/Warn/Error(source, message, exception)`.

## Rules for a module

A module may change only what the local player sees or hears. It must not change
movement, physics or tagging, read or alter other players, send or intercept network
messages, or touch anti-cheat (`MonkeAgent`) or any reporting code. If a feature needs a
new game type, add a read-only member to `IGameAdapter` rather than reaching into the
game from the module.

## Testing

`tests/Aether.Tests/Client/ModuleCatalogTests.cs` constructs every module and checks
names are unique, descriptions exist, setting keys and default keybinds do not collide,
nothing sits in the Movement or World categories, and every setting survives a profile
round trip. Logic that does
not need Unity belongs in `Aether.Runtime` or a plain class, where it can be unit
tested; `scripts/sandbox.sh --run` opens the menu in a Unity window for the rest.
