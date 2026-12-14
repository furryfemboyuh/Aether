AETHER 0.1.32

- The menu is fully solid by default (Theme → Menu opacity now defaults to 1). At the old 0.96 the game's colour blending let bright things behind the menu show through far more than 4%. Profiles saved with 0.96 keep it: move the slider to 1 for a solid menu.

AETHER 0.1.31

- Fixed the menu overlay camera never turning on: Gorilla Tag names all 32 layers, so the menu now borrows a layer that only holds invisible colliders and draws on top as intended.

AETHER 0.1.30

- Fixed parts of the world showing through the menu: the menu now has its own overlay camera that draws it after the game has drawn everything else.

AETHER 0.1.29

- The menu now glides after your hand, head or camera instead of snapping to it, in every position including handheld and desktop.
- Menu Layout: new Smooth movement checkbox (on by default) turns the glide off, and a Smoothing speed slider (2 to 30, 12 by default) sets how quickly it catches up.

AETHER 0.1.28

- The menu and its pointer beam now draw on top of everything, so walls, the floor and your hands no longer hide them.

AETHER 0.1.27

- First Person has a Field of view slider (30 to 140, 90 by default). While First Person is on it sets the monitor camera's field of view, and Desktop FOV waits.

AETHER 0.1.26

- First Person (Visuals): your monitor shows what you see instead of the third-person camera. It switches off Cinemachine and the game's camera follow on that camera, puts the camera on your head, and puts everything back when you turn it off.

AETHER 0.1.25

- Button modules: some modules now have a Run button instead of an on/off switch. Their keybind runs them too.
- Screenshot is a button with a timer (0 to 10 seconds, 3 by default). The countdown shows on the HUD and is cleared, and the menu closed, before the picture is taken.
- New Misc category.
- Quit Game (Misc): closes the game. Press it twice within 3 seconds to confirm.
- PC Button Clicker (Misc): left-click buttons in the game world with your mouse to press them, within a reach you set (5 m by default). Walls block it, and it does nothing while the menu is open.

AETHER 0.1.24

- Fixed AETHER sometimes not loading on Linux: Steam can start the game without its launch option, so the launcher now also sets the winhttp override inside the game's Proton prefix.
- The startup notice now says to press the menu button, or to hold it when Hold to open is on.

AETHER 0.1.23

- One press of the open button now opens and closes the menu.
- Menu Layout: new Hold to open checkbox keeps the menu open only while the button is held.
- The handheld menu now faces straight out of the palm and turns with your hand.

AETHER 0.1.22

- Menu Layout: two new positions, Handheld left and Handheld right, put the menu in the palm of that hand.

AETHER 0.1.21

- Fun category now shows in the menu: head mods (spin, spaz, backwards, broken neck, head bang), Flip Hands, and camera mods (third person, flip, nausea, freecam, camera FOV).
- A Fun module that hits an unsupported game version now stops and says so instead of failing silently.

AETHER 0.1.20

- Movement check changed.

AETHER 0.1.10

- Movement check changed.

AETHER 0.1.10

- Movement check changed.

AETHER 0.1.9

Fourteen movement modules. They act only on your own body, are all off by default, and
pause themselves in public rooms: they work offline and in private rooms.

- Fly: hold right A or the right trigger, or use the left stick; steer with your head or hand.
- Platforms: hold grip to put a platform under that hand.
- Speed Boost: raises how fast your arms can throw you (1x to 2x).
- Gravity: low, zero or high gravity.
- Glide: limits how fast you fall.
- Noclip: pass through walls while the right trigger or grip is held.
- Long Arms: longer reach (up to 1.6x).
- Checkpoint: right grip sets a point, right A returns you to it.
- Dash: right A gives a burst where you look.
- Iron Man: hand thrusters on left X and right A.
- Rewind: hold the right trigger to travel back along your path.
- Elevator: right trigger rises, right grip sinks.
- Slide Control: full steering on slippery ground.
- Grapple: hold grip to hook what your hand points at and pull yourself in.

AETHER 0.1.8

Ten new modules, all local to your own machine:

- Speedometer: your speed and top speed on the HUD, in m/s, km/h or mph.
- Battery: controller and headset battery on the HUD, with a low-battery warning.
- Position: your coordinates and compass direction.
- Stopwatch: times from when it is switched on; bind a key to start and stop.
- Volume: game volume and mute.
- Screenshot: F12 saves a picture of the game window to the screenshots folder in your AETHER data folder.
- Break Reminder: a nudge every 10 to 120 minutes.
- Room Alerts: a message when you change rooms or players come and go.
- Desktop FOV: field of view of the picture on your monitor.
- Frame Limit: caps the frame rate when playing at a desk.

AETHER 0.1.7

- Controller buttons are read only from Gorilla Tag's own input; the Unity XR fallback is gone.

AETHER 0.1.6

- Controller buttons, trigger and stick are read from Gorilla Tag's own input (ControllerInputPoller), so the menu button works on headset runtimes where Unity's XR input reports nothing.

AETHER 0.1.5

- New module: WASD. Walk with W, A, S and D when playing without a headset, and hold the right mouse button to look around. It moves the main camera, and pauses in public rooms and while a headset is on.

AETHER 0.1.4

- The launcher gets updates from the newest GitHub release of the project. If GitHub cannot be reached it uses the feed shipped with the launcher.
- `scripts/release.sh` publishes a version as a GitHub release.

AETHER 0.1.3

- A setting, menu control or listener that fails is logged and skipped instead of stopping the client.
- A profile that cannot be read is never written over, and never drags a healthy profile down with it.
- The launcher will not install, repair or remove anything while Gorilla Tag is running, and an update either lands completely or not at all.
- A broken update feed or a network timeout shows a message instead of closing the launcher.
- The Proton launch option step no longer gets stuck: one Steam account with the option is enough, and "I've set it" confirms it by hand.

AETHER 0.1.2

- Right Shift now opens the menu on the monitor's third-person camera, with the mouse; the controller button still opens it in the headset.
- Without a headset the HUD shows on the third-person camera too.

AETHER 0.1.1

- Fixed Gorilla Tag crashing at startup: BepInEx is now 5.4.23.6, and the launcher replaces an older copy.
- Fixed the client stopping when a module was switched on or off while its switch was still animating.

AETHER 0.1.0

First release.

Launcher
- Finds Gorilla Tag in any Steam library on Windows and Linux (native, Flatpak and Snap Steam).
- Installs BepInEx 5.4.23.6 and the AETHER client, verifies every download, and repairs damaged installs.
- Sets the Proton launch option on Linux.
- Profiles: create, duplicate, rename, delete, import, export and restore from backup.

Client
- World-space menu built for VR: controller ray, fingertip touch, hand or floating placement.
- Desktop mode with mouse and keyboard (Right Shift opens the menu).
- Themes, accent colour, opacity, font, menu scale and animations.
- HUD: FPS counter, performance stats, clock, session timer, room info, crosshair.
- Graphics tuner and local-only hand trails.
- Favourites, recent modules, search, per-module keybinds, automatic profile saving with backups.
