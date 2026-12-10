using System;
using Aether.Client.UI;
using Aether.Client.VR;
using Aether.Runtime.Logging;
using UnityEngine;

namespace Aether.Client
{
    /// <summary>
    /// The one MonoBehaviour AETHER adds to the game. It waits for the game's player to
    /// exist, then creates the HUD and menu and drives everything from Update.
    /// </summary>
    public sealed class AetherHost : MonoBehaviour
    {
        private bool _uiReady;
        private bool _failed;
        private int _consecutiveFailures;
        private const int MaxConsecutiveFailures = 3;
        private float _nextReadyCheck;

        private void Update() => Step(Time.unscaledDeltaTime);

        /// <summary>Advances AETHER by one frame. Unity calls this through Update; a test harness may call it directly.</summary>
        public void Step(float dt)
        {
            if (_failed) return;
            try
            {
                if (!_uiReady) TryCreateUi();
                var runtime = AetherClient.Runtime;
                if (runtime == null) return;

                if (_uiReady)
                {
                    HandleKeybinds();
                    Anim.Tick(dt);
                    AetherClient.Hud?.Tick(HudView(), dt);
                    AetherClient.Menu?.Tick(dt);
                }
                runtime.Tick(dt);
                AetherClient.Profiles?.Tick(dt);
                _consecutiveFailures = 0;
            }
            catch (Exception ex)
            {
                // Module failures are isolated inside the runtime; reaching here means the client's
                // own frame loop threw. One bad frame is survivable; the same failure several frames
                // running is not, so stop rather than throw every frame into the game.
                _consecutiveFailures++;
                if (_consecutiveFailures < MaxConsecutiveFailures)
                {
                    Log.Error("Host", "AETHER's frame loop threw; trying again next frame.", ex);
                    return;
                }
                _failed = true;
                Log.Error("Host", $"AETHER's frame loop failed {MaxConsecutiveFailures} frames in a row and has been stopped for this session.", ex);
            }
        }

        /// <summary>Without a headset the monitor shows the game's third-person camera, so the HUD goes there; in VR it stays on the head.</summary>
        private static Transform? HudView()
        {
            var game = AetherClient.Game;
            if (!XrInput.Active)
            {
                var desktop = game.DesktopCamera;
                if (desktop != null) return desktop.transform;
            }
            return game.Head;
        }

        private void TryCreateUi()
        {
            if (Time.unscaledTime < _nextReadyCheck) return;
            _nextReadyCheck = Time.unscaledTime + 0.5f;
            var runtime = AetherClient.Runtime;
            if (runtime == null || !AetherClient.Game.Ready) return;

            AetherClient.Hud = new Hud();
            AetherClient.Menu = new MenuController(runtime, AetherClient.Game);
            _uiReady = true;
            AetherClient.FlushPendingNotifications();
            Log.Info("Host", $"Interface ready ({(XrInput.Active ? "VR" : "desktop")} mode).");
        }

        private static void HandleKeybinds()
        {
            var runtime = AetherClient.Runtime;
            var menu = AetherClient.Menu;
            // While the menu is open the keyboard belongs to search and keybind capture.
            if (runtime == null || !Keys.Available || (menu != null && menu.IsOpen)) return;
            foreach (var module in runtime.Modules.All)
            {
                if (string.IsNullOrEmpty(module.Keybind) || module.Keybind == MenuPrefs.DesktopKey) continue;
                if (Keys.WasPressed(module.Keybind)) runtime.Modules.Activate(module);
            }
        }

        private void OnApplicationQuit()
        {
            try
            {
                AetherClient.Profiles?.SaveNow();
                AetherClient.Runtime?.Shutdown();
            }
            catch (Exception ex)
            {
                Log.Error("Host", "Shutdown did not complete cleanly.", ex);
            }
        }
    }
}
