# AETHER — design

Date: 2026-12-08. Status: awaiting approval.

## Intent

A self-contained Gorilla Tag client platform in the style of Lunar Client: a
launcher that detects, installs, updates and launches, and an in-game VR menu
of customization modules with saved profiles.

## Goals

- One launcher does everything: find the game, install BepInEx, install and
  repair AETHER, update, launch.
- An in-game world-space menu that feels built for VR, usable on desktop too.
- Every feature is a self-contained module behind a small API.
- Profiles persist, export, import and back up automatically.

## Non-goals

- A custom mod loader. BepInEx 5 does the loading.
- Utilla or other third-party mod libraries.

## Anti-goals

- Anything that gives a multiplayer advantage, changes other players'
  experience, or alters server-authoritative state.
- Bypassing anti-cheat, integrity checks or platform security.

## Constraints

- Development machine is Linux (NixOS), .NET 8 SDK, Unity 6000.3.
- Steam is the Flatpak build; Gorilla Tag (app 1533390) runs under Proton.
  BepInEx under Proton needs the `winhttp` DLL override.
- Windows is a first-class target, equal to Linux (user requirement):
  - The launcher builds as a self-contained `win-x64` exe as well as
    `linux-x64`, from the same code.
  - Steam is found on Windows through the registry
    (`HKCU\Software\Valve\Steam`, `HKLM\SOFTWARE\WOW6432Node\Valve\Steam`)
    and the default `Program Files (x86)\Steam` path, then
    `libraryfolders.vdf`.
  - On Windows BepInEx needs no launch option; the Proton `winhttp` step is
    Linux-only and skipped.
  - Config lives in `%AppData%\Aether` on Windows. All paths go through one
    platform-paths class; no hard-coded separators.
  - Every platform-specific branch has a test that runs against fixture
    directories for both layouts, since Windows itself can't be run here.

## Approaches

1. **BepInEx plugin, launcher auto-installs BepInEx (chosen by the user).**
   Standard, well-understood loading path; the launcher hides it entirely.
2. Custom proxy-DLL loader. Reimplements BepInEx with more risk and no gain.
3. Unity sandbox only. Never reaches the real game.

## Design

Solution `Aether.sln`:

| Project | Target | Role |
|---|---|---|
| `Shared` | netstandard2.1 | Models (manifest, profile, install info), JSON, hashing, paths |
| `Runtime` | netstandard2.1 | Module registry and lifecycle, event bus, logging, error isolation, version checks. No BepInEx or Unity types. |
| `Client` | netstandard2.1 + Unity refs | Module API surface, world-space UI, VR and desktop input, config binding, modules |
| `Plugin` | netstandard2.1 + BepInEx | The only BepInEx-aware code: a `BaseUnityPlugin` that boots the runtime |
| `Launcher` | net8.0, Avalonia | UI, Steam detection, BepInEx and client install/repair, updater, launch |
| `Tests` | net8.0, xUnit | Runtime, config, updater, detection |

**Launcher.** Reads `libraryfolders.vdf` from native, Flatpak and Windows
Steam roots; manual folder pick as fallback; remembers the choice. Game
version from the app manifest build id. Downloads BepInEx 5 x64 from its
official GitHub release, verifies SHA-256, extracts. Installs the client into
`BepInEx/plugins/Aether`. Launches via `steam://rungameid/1533390`. On Linux
it tells the user the launch option to set (or writes it when Steam is
closed). Pages: Home, Changelog, Profiles, Settings, Logs.

**Updater.** A JSON manifest at a configurable feed URL lists launcher and
client versions, files, hashes and changelog. Downloads resume with HTTP
range requests into `.part` files, verify, then swap atomically. Settings
live outside the install directory so updates never touch them.

**Runtime.** `Module` base class: name, description, category, enabled,
keybind, settings, and `OnInit/OnEnable/OnDisable/OnUpdate/OnCleanup`. Every
callback runs inside a guard; a module that throws repeatedly is disabled
and reported, the rest keep running.

**Client UI.** Built in code with Unity UI (no asset bundles): logo header,
category rail, searchable module list, settings pane, favourites, recents,
profile switcher. World-space canvas, controller ray with trigger click,
attach to either hand or float, adjustable scale/distance/opacity, open and
close animation. Desktop mode uses mouse and a toggle key.

**First modules.** Theme and accent, menu layout, HUD, FPS counter,
performance stats, notifications, crosshair (desktop), local nameplate style,
local cosmetic preview, startup preferences.

**Config.** `%AppData%/Aether` (or XDG equivalent, mapped into the Proton
prefix path for the client): `profiles/<name>.json`, `launcher.json`,
`backups/` with rolling timestamped copies.

## Left to the builder

Exact visual details, file layout inside each project, test selection.

## Verification limits

Launcher, runtime, config and updater are tested on this machine. In-game
behaviour is tested once the Gorilla Tag download finishes; anything not
verified in-game is labelled as such.
