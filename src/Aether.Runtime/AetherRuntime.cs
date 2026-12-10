using System;
using System.Linq;
using Aether.Runtime.Events;
using Aether.Runtime.Logging;
using Aether.Runtime.Modules;
using Aether.Shared.Models;

namespace Aether.Runtime
{
    /// <summary>
    /// The centre of the client: owns the module registry and event bus and maps
    /// profiles onto modules. It has no Unity or BepInEx dependency; a host calls
    /// Start once, Tick every frame and Shutdown at exit.
    /// </summary>
    public sealed class AetherRuntime
    {
        public string ClientVersion { get; }
        public string GameBuild { get; }
        public ModuleRegistry Modules { get; }
        public EventBus Events { get; } = new EventBus();
        /// <summary>Interface preferences of the profile last applied; modules edit this live.</summary>
        public UiPreferences Ui { get; private set; } = new UiPreferences();
        public bool Started { get; private set; }

        public AetherRuntime(string clientVersion, string gameBuild)
        {
            ClientVersion = clientVersion;
            GameBuild = gameBuild;
            Modules = new ModuleRegistry(this);
            Modules.StateChanged += m => Events.Publish(new ModuleToggled(m));
            Modules.ModuleFaulted += (m, ex) => Events.Publish(new ModuleFaultedEvent(m, ex));
        }

        public void Start()
        {
            if (Started) return;
            Started = true;
            Log.Info("Runtime", $"AETHER {ClientVersion} started with {Modules.All.Count} modules (game build {GameBuild}).");
        }

        public void Tick(float dt)
        {
            if (Started) Modules.Tick(dt);
        }

        public void Shutdown()
        {
            if (!Started) return;
            Started = false;
            Modules.CleanupAll();
            Log.Info("Runtime", "AETHER shut down.");
        }

        /// <summary>True when the running game build is at or above <paramref name="minGameBuild"/>. Empty means any.</summary>
        public bool IsCompatible(string? minGameBuild)
        {
            if (string.IsNullOrWhiteSpace(minGameBuild)) return true;
            return long.TryParse(minGameBuild, out var min) && long.TryParse(GameBuild, out var game) && game >= min;
        }

        /// <summary>Applies a profile. Modules the profile does not mention are disabled.</summary>
        public void ApplyProfile(Profile profile)
        {
            Ui = profile.Ui ?? new UiPreferences();
            foreach (var name in profile.Modules.Keys.Where(n => Modules.Find(n) == null))
                Log.Warn("Runtime", $"Profile '{profile.Name}' mentions unknown module '{name}'; ignored.");

            foreach (var module in Modules.All.ToArray())
            {
                if (!profile.Modules.TryGetValue(module.Name, out var state) || state == null)
                {
                    module.Favorite = false;
                    Modules.SetEnabled(module, false, false);
                    continue;
                }
                foreach (var pair in state.Settings)
                {
                    var setting = module.Settings.FirstOrDefault(s => s.Key == pair.Key);
                    if (setting == null) { Log.Warn("Runtime", $"Profile '{profile.Name}': module '{module.Name}' has no setting '{pair.Key}'; ignored."); continue; }
                    try { setting.Load(pair.Value); }
                    catch (Exception ex) { Log.Error("Runtime", $"Profile '{profile.Name}': setting '{module.Name}.{pair.Key}' could not be applied; its current value is kept.", ex); }
                }
                module.Favorite = state.Favorite;
                module.Keybind = string.IsNullOrEmpty(state.Keybind) ? module.DefaultKeybind : state.Keybind;
                Modules.SetEnabled(module, state.Enabled && !module.IsAction, false);
            }
            Events.Publish(new ProfileApplied(profile.Name));
        }

        /// <summary>Snapshots every module and the interface preferences into a profile.</summary>
        public Profile CaptureProfile(string name)
        {
            var profile = new Profile { Name = name, Ui = Ui };
            foreach (var module in Modules.All)
            {
                var state = new ModuleState { Enabled = module.Enabled && !module.IsAction, Favorite = module.Favorite, Keybind = module.Keybind };
                foreach (var setting in module.Settings) state.Settings[setting.Key] = setting.Save();
                profile.Modules[module.Name] = state;
            }
            return profile;
        }
    }
}
