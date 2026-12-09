# AETHER

A client platform for Gorilla Tag: a desktop launcher that finds the game, installs
everything and keeps it current, and an in-game menu of customisation modules with
saved profiles.

AETHER only customises your own view of the game: interface, HUD, graphics settings and
local effects. It contains no movement, tagging, networking or anti-cheat code, and none
will be accepted. See [Scope](#scope).

## What is in the box

| Part | What it does |
|---|---|
| **Launcher** (`src/Aether.Launcher`) | Windows and Linux desktop app. Finds Gorilla Tag in any Steam library, installs BepInEx and the client, repairs, updates, launches, manages profiles, shows logs. |
| **Client** (`src/Aether.Client`) | The in-game menu, HUD, VR and desktop input, and the built-in modules. |
| **Runtime** (`src/Aether.Runtime`) | Module registry and lifecycle, settings, events, logging, error isolation. No Unity or BepInEx types. |
| **Plugin** (`src/Aether.Plugin`) | The only BepInEx-aware code: a small plugin that boots the client. |
| **Shared** (`src/Aether.Shared`) | Profiles, update manifest model, paths, hashing. Used by both the launcher and the game side. |

## Using it

1. Run `AetherLauncher` (Linux) or `AetherLauncher.exe` (Windows).
2. Press **Install**. The launcher downloads BepInEx 5.4.23.6 from its official GitHub
   release, checks its SHA-256, and installs the AETHER client into
   `BepInEx/plugins/Aether`.
3. On Linux, the launcher sets the Steam launch option BepInEx needs under Proton
   (`WINEDLLOVERRIDES="winhttp=n,b" %command%`). Steam must be closed for that; if it is
   running the launcher shows the text to paste instead.
4. Press **Launch**.

In game:

| | Desktop | VR |
|---|---|---|
| Open or close the menu | Right Shift | Left controller secondary button (Y) |
| Point and click | Mouse | Right controller ray + trigger, or touch with a fingertip |
| Type in search | Keyboard | On-screen keyboard |

Module keybinds (for example F3 for the FPS counter) can be changed in each module's
settings. The menu can float in front of you or attach to either hand
(Interface → Menu Layout).

## Modules

| Category | Modules |
|---|---|
| Interface | Theme, Menu Layout, Animations, HUD Layout, Notifications |
| Visuals | FPS Counter, Crosshair |
| Performance | Performance Stats, Graphics Tuner |
| Utility | Clock, Session Timer, Room Info, Startup |
| Player | Hand Trails (drawn on your screen only) |
| Player | Speedometer (your own speed and top speed) |
| Utility | Battery, Position, Stopwatch, Volume, Screenshot (F12), Break Reminder, Room Alerts |
| Visuals / Performance | Desktop FOV, Frame Limit (desk play only) |
| Movement (all paused in public rooms) | WASD, Fly, Platforms, Speed Boost, Gravity, Glide, Noclip, Long Arms, Checkpoint, Dash, Iron Man, Rewind, Elevator, Slide Control, Grapple |
| Movement, World, Cosmetics | Empty on purpose. See [Scope](#scope). |

## Profiles

Every module state, setting, keybind and favourite is stored in a profile
(`profiles/<name>.json`). The game saves changes automatically and keeps the last ten
versions of each profile in `backups/`. The launcher can create, duplicate, rename,
delete, import, export and restore profiles. A damaged profile is never overwritten
silently: the client falls back to defaults, says so, and the launcher offers the backup.

Data folder:

| Setup | Location |
|---|---|
| Windows | `%AppData%\Aether` |
| Linux, native Steam | `~/.config/Aether` |
| Linux, Flatpak Steam | `~/.var/app/com.valvesoftware.Steam/config/Aether` (so the sandboxed game can see it) |

## Building

Requirements: .NET 8 SDK. To build the game-side projects you also need Gorilla Tag
installed, because they compile against the game's own assemblies.

```bash
cp Local.props.example Local.props   # then set GameManagedDir to "<game>/Gorilla Tag_Data/Managed"
dotnet build
dotnet test
scripts/publish.sh                   # launcher for win-x64 and linux-x64 in ./publish, with a bundled feed
```

`scripts/sandbox.sh --shots DIR` builds a small Unity project that loads the real client
assemblies and renders the menu to PNG files. It needs Unity 6000.3 and is only a
development aid.

More: [Architecture](Documentation/Architecture.md) ·
[Adding a module](Documentation/AddingAModule.md) ·
[Update feed](Documentation/UpdateFeed.md)

## Scope

AETHER does not, and will not:

- change movement, speed, reach, gravity, collisions or tagging;
- read or alter other players, their cosmetics, or anything sent over the network;
- touch the game's anti-cheat, integrity checks or reporting;
- unlock cosmetics or anything else the game sells or grants.

That is why the Movement, World and Cosmetics categories ship empty: nothing that fits
them could be done without crossing one of those lines. A test fails the build if a
module is ever added to Movement or World.

**Know the risk.** Gorilla Tag's developers decide what is allowed in public lobbies,
and loading any mod at all, including a harmless one, may be against their rules and may
be detected simply because a mod loader is present. AETHER does nothing to hide itself.
Use it in private rooms or modded lobbies, check the game's current mod policy, and
accept that using any mod is at your own risk.

## What has been verified

Verified on the development machine (NixOS, Flatpak Steam, Proton):

- 178 automated tests: runtime, profiles, Steam detection for Windows, native Linux,
  Flatpak and Snap layouts, downloads with resume and hash checks, installers, repair,
  Proton launch option editing, launcher workflow end to end against a local feed.
- The launcher starts, finds the real Gorilla Tag install, reads the bundled feed, and
  all five pages render correctly.
- The launcher publishes as a single file for `win-x64` and `linux-x64`.
- The pinned BepInEx release downloads from GitHub, matches its SHA-256 and unpacks
  (`AETHER_NETWORK_TESTS=1 dotnet test`).
- The real client assemblies run in a Unity sandbox player: all 14 modules register,
  the menu, HUD, themes, search and profile switching render and behave as designed.

**Not yet verified:** AETHER loaded inside the real Gorilla Tag process, anything in a
headset, and the launcher running on Windows.

See the "Not verified" list in [Architecture](Documentation/Architecture.md#not-verified).
