using System;
using System.Collections.Generic;
using System.IO;
using Aether.Runtime;
using Aether.Runtime.Logging;
using Aether.Runtime.Modules;
using Aether.Shared;
using Aether.Shared.Models;
using Aether.Shared.Profiles;

namespace Aether.Client.Configuration
{
    /// <summary>
    /// Connects the runtime to profile files: loads the active profile at start, saves two
    /// seconds after the last change, and handles switching, creating, importing and exporting.
    /// </summary>
    public sealed class ProfileService
    {
        private const float SaveDelay = 2f;
        private readonly AetherRuntime _runtime;
        private readonly ProfileStore _store;
        private float _saveIn = -1f;
        private bool _applying;

        public string Active { get; private set; } = ProfileStore.DefaultName;
        /// <summary>
        /// True when the active profile could not be read at startup. Nothing is written until a
        /// profile loads or a new one is created, so the unreadable file (and every other profile)
        /// stays exactly as it was found.
        /// </summary>
        public bool SavingBlocked { get; private set; }
        public event Action? Changed;

        public ProfileService(AetherRuntime runtime, ProfileStore store)
        {
            _runtime = runtime;
            _store = store;
            runtime.Modules.StateChanged += _ => MarkDirty();
            foreach (var module in runtime.Modules.All)
                foreach (var setting in module.Settings)
                    setting.Changed += MarkDirty;
        }

        public string ExportDir => Path.Combine(PlatformPaths.ConfigRoot, "exports");
        public string ImportDir => Path.Combine(PlatformPaths.ConfigRoot, "imports");

        public IReadOnlyList<string> List()
        {
            try { return _store.List(); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Log.Error("Profiles", "Could not list profiles.", ex);
                return new[] { Active };
            }
        }

        /// <summary>Marks the current state as needing a save (favourites and keybinds call this directly).</summary>
        public void MarkDirty()
        {
            if (!_applying) _saveIn = SaveDelay;
        }

        public void Tick(float dt)
        {
            if (_saveIn < 0f) return;
            _saveIn -= dt;
            if (_saveIn <= 0f) SaveNow();
        }

        public void SaveNow()
        {
            _saveIn = -1f;
            if (SavingBlocked) return;
            try { _store.Save(_runtime.CaptureProfile(Active)); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Log.Error("Profiles", $"Could not save profile '{Active}'. Your changes are still active but not stored.", ex);
            }
        }

        /// <summary>Loads the profile that was active last time. A first run enables each module's default.</summary>
        public void LoadActive(Func<Module, bool> enabledByDefault)
        {
            string name;
            try { name = _store.ActiveName; }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Log.Error("Profiles", "Could not read the profile folder; running with defaults that will not be saved.", ex);
                SavingBlocked = true;
                return;
            }
            var firstRun = false;
            try
            {
                var file = _store.Load(name);
                firstRun = file.Modules.Count == 0;
            }
            catch (FileNotFoundException) { firstRun = true; }
            catch (ProfileCorruptException) { firstRun = false; } // Switch below reports it and tries the backup

            if (firstRun)
            {
                Active = name;
                foreach (var module in _runtime.Modules.All)
                    if (enabledByDefault(module)) _runtime.Modules.SetEnabled(module, true);
                SaveNow();
                Log.Info("Profiles", $"Created profile '{name}' with default modules.");
                return;
            }
            if (Switch(name, announce: false)) return;

            // Nothing was applied, so the current state is not this profile's (or any profile's) content.
            Active = name;
            SavingBlocked = true;
            Log.Error("Profiles", $"Profile '{name}' could not be loaded. AETHER is running with everything off and will not save until you switch to or create another profile.");
            AetherClient.Notify("Profile not loaded", $"'{name}' could not be read. Changes are not saved until you pick or create another profile.");
        }

        /// <summary>Saves the current profile and applies another. A corrupt profile is restored from its newest backup.</summary>
        public bool Switch(string name, bool announce = true)
        {
            if (_saveIn >= 0f) SaveNow();
            Profile profile;
            try { profile = _store.Load(name); }
            catch (ProfileCorruptException ex)
            {
                Log.Error("Profiles", $"Profile '{name}' is damaged.", ex);
                if (!_store.RestoreLatestBackup(name))
                {
                    AetherClient.Notify("Profile damaged", $"'{name}' could not be read and has no backup.");
                    return false;
                }
                try { profile = _store.Load(name); }
                catch (ProfileCorruptException again)
                {
                    Log.Error("Profiles", $"The newest backup of '{name}' is damaged too.", again);
                    AetherClient.Notify("Profile damaged", $"'{name}' and its backup could not be read.");
                    return false;
                }
                AetherClient.Notify("Profile restored", $"'{name}' was damaged; restored the last backup.");
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Log.Error("Profiles", $"Could not load profile '{name}'.", ex);
                AetherClient.Notify("Profile not loaded", ex.Message);
                return false;
            }

            _applying = true;
            try { _runtime.ApplyProfile(profile); }
            finally { _applying = false; }
            Active = profile.Name;
            SavingBlocked = false;
            Try(() => _store.ActiveName = Active, "remember the active profile");
            if (announce) AetherClient.Notify("Profile", $"Switched to '{Active}'.");
            Changed?.Invoke();
            return true;
        }

        /// <summary>Creates a profile from the current state under a free "Profile N" name and switches to it.</summary>
        public void CreateFromCurrent()
        {
            var existing = new HashSet<string>(List(), StringComparer.OrdinalIgnoreCase);
            var n = 1;
            while (existing.Contains("Profile " + n)) n++;
            var name = "Profile " + n;
            if (_saveIn >= 0f) SaveNow();
            if (!Try(() => _store.Save(_runtime.CaptureProfile(name)), "create the profile")) return;
            Active = name;
            SavingBlocked = false;
            Try(() => _store.ActiveName = Active, "remember the active profile");
            AetherClient.Notify("Profile", $"Created '{name}' from your current setup.");
            Changed?.Invoke();
        }

        public void Delete(string name)
        {
            if (List().Count <= 1) { AetherClient.Notify("Profile", "The last profile cannot be deleted."); return; }
            if (!Try(() => _store.Delete(name), "delete the profile")) return;
            if (string.Equals(name, Active, StringComparison.OrdinalIgnoreCase))
            {
                _saveIn = -1f;
                Switch(_store.ActiveName, announce: false);
            }
            AetherClient.Notify("Profile", $"Deleted '{name}'. A backup was kept.");
            Changed?.Invoke();
        }

        public void ExportActive()
        {
            if (_saveIn >= 0f) SaveNow();
            var file = Path.Combine(ExportDir, Active + ".json");
            if (Try(() => { Directory.CreateDirectory(ExportDir); _store.Export(Active, file); }, "export the profile"))
                AetherClient.Notify("Exported", $"Saved to exports/{Active}.json");
        }

        /// <summary>Imports every .json file waiting in the imports folder.</summary>
        public void ImportPending()
        {
            string[] files;
            try
            {
                Directory.CreateDirectory(ImportDir);
                files = Directory.GetFiles(ImportDir, "*.json");
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Log.Error("Profiles", "Could not read the imports folder.", ex);
                AetherClient.Notify("Import failed", ex.Message);
                return;
            }
            if (files.Length == 0) { AetherClient.Notify("Nothing to import", "Put profile .json files in the imports folder."); return; }
            var imported = 0;
            foreach (var file in files)
            {
                try
                {
                    var name = _store.Import(file);
                    File.Delete(file);
                    imported++;
                    Log.Info("Profiles", $"Imported '{name}' from {file}.");
                }
                catch (Exception ex) when (ex is ProfileCorruptException || ex is IOException || ex is UnauthorizedAccessException)
                {
                    Log.Error("Profiles", $"Could not import {file}.", ex);
                }
            }
            AetherClient.Notify("Import", imported == files.Length ? $"Imported {imported} profile(s)." : $"Imported {imported} of {files.Length}; see the log for the rest.");
            Changed?.Invoke();
        }

        private static bool Try(Action action, string what)
        {
            try { action(); return true; }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ProfileCorruptException)
            {
                Log.Error("Profiles", $"Could not {what}.", ex);
                AetherClient.Notify("Profile error", $"Could not {what}: {ex.Message}");
                return false;
            }
        }
    }
}
