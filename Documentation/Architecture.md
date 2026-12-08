# Architecture

```
 Launcher (net8.0, Avalonia)            Game process (Unity, Mono)
 ───────────────────────────            ──────────────────────────────────────
 Aether.Launcher        UI              BepInEx 5  ──loads──▶ Aether.Plugin
 Aether.Launcher.Core   logic                                    │ boots
        │                                                        ▼
        │ installs into BepInEx/plugins/Aether           Aether.Client  (menu, HUD, input, modules)
        │ writes home.txt, version.txt                           │ uses
        ▼                                                        ▼
 Aether.Shared  ◀───────── profiles on disk ─────────▶   Aether.Runtime (registry, events, log)
                                                                 │
                                                          Aether.Shared
```

## Projects

**Aether.Shared** (netstandard2.1). `PlatformPaths` is the single place that knows where
data lives on each OS. `ProfileStore` reads and writes profiles atomically (temp file,
then replace), keeps ten backups per profile and raises `ProfileCorruptException`
instead of returning half a profile. `UpdateManifest` is the feed model.

**Aether.Runtime** (netstandard2.1, no Unity). `ModuleRegistry` owns the module list and
runs every callback through one guard. `AetherRuntime` ties registry, `EventBus` and
profile capture/apply together. Because it has no engine types, all of it is unit tested.

**Aether.Client** (netstandard2.1, references the game's Unity assemblies at build time
only). Split by job:

- `Core/` — `ClientBootstrap.Start` builds the runtime, discovers modules, loads the
  active profile and creates the `AetherHost` MonoBehaviour that drives `Tick`.
- `UI/` — `UiKit` builds every control in code (rounded sprites are generated at
  runtime, so there are no asset bundles). `MenuController` is the menu; `Hud` is the
  screen-space read-out and toasts; `Theme` holds palettes.
- `VR/` — `XrInput` wraps Unity's XR input devices, `VrPointer` does the controller ray
  and fingertip touch, `DesktopPointer` the mouse, `MenuAnchor` places the menu.
  Hit-testing is done against the menu's own `Hitbox` list, so AETHER never adds an
  EventSystem or input module that could interfere with the game's.
- `Game/` — `IGameAdapter` is the only doorway to game types. `GorillaAdapter` reads a
  handful of public members (`GorillaTagger`, `NetworkSystem`); everything else sees the
  interface, and a `NullGameAdapter` stands in when the game types are missing or change.
- `Modules/` — the built-in modules.

**Aether.Plugin** (netstandard2.1 + BepInEx). A `BaseUnityPlugin` whose `Awake` forwards
to `ClientBootstrap.Start` and mirrors AETHER's log into BepInEx's. Nothing else in the
solution references BepInEx, so replacing the loader means replacing this one file.

**Aether.Launcher.Core** (net8.0). Everything the launcher does, with no UI:

- `Steam/` — `SteamLocator` finds Steam roots (registry and default paths on Windows;
  native, Flatpak and Snap on Linux), parses `libraryfolders.vdf` and
  `appmanifest_1533390.acf`, and reports build id, Proton and Flatpak.
- `Updates/` — `FeedClient`, `Downloader` (resume, verify), `UpdateChecker`, `SelfUpdater`.
- `Installation/` — `BepInExInstaller`, `ClientInstaller` (stage, verify, swap; repair
  by hash), `ProtonSetup` (edits `localconfig.vdf` only while Steam is closed, with a
  backup), `GameLauncher` (`steam://rungameid/1533390`).
- `LauncherWorkflow` + `HomeDecision` — turn "what is on disk and in the feed" into the
  one action the Home page offers.

**Aether.Launcher** (net8.0, Avalonia 11). Views and one view model over the workflow.

## Decisions worth knowing

- **BepInEx, installed by the launcher.** It is the standard, well-understood loader for
  Unity Mono games. The launcher pins one release by SHA-256. No Utilla or other mod
  libraries are used.
- **No Harmony patches.** The client adds its own objects and reads a few public
  members. It does not patch, replace or hook any game method, which is what keeps it
  clear of gameplay and anti-cheat code.
- **Shared data folder.** Under Proton the game sees a Windows-style file system, and
  Flatpak Steam cannot see `~/.config`. The launcher picks a folder both sides can
  reach, and writes the game-side spelling of it to `home.txt` next to the plugin.
- **Errors are reported, not swallowed.** Module faults go to the log, a toast and the
  event bus. Launcher failures go to the log and a banner with a "View log" button.

## Not verified

These could not be exercised where AETHER was built, and should be treated as untested
until someone does:

- **In-headset VR.** The controller ray, fingertip touch, hand attachment and on-screen
  keyboard were written against Unity's XR API and checked only by reading the code and
  by rendering the menu in a desktop Unity sandbox. No headset was available.
- **Running inside the real Gorilla Tag process.** The client was compiled against the
  game's real assemblies (build 26956765) and run in a Unity sandbox, but had not been
  loaded by BepInEx inside the game when this was written. `GorillaAdapter` falls back
  to a camera-only adapter and logs an error if the game's classes differ.
- **Windows at runtime.** The launcher builds for `win-x64`, and Windows paths, registry
  lookup and install layout are covered by tests against fixture folders, but the
  executable has not been started on Windows.
- **Launcher self-update on a hosted feed.** Tested against local files and a local
  HTTP server only.
- **Snap Steam.** Detection is tested against a fixture layout, not a real install.
