using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Aether.Shared.Models;
using Newtonsoft.Json;

namespace Aether.Shared.Profiles
{
    public sealed class ProfileCorruptException : Exception
    {
        public ProfileCorruptException(string message, Exception inner) : base(message, inner) { }
    }

    /// <summary>
    /// Named profiles as JSON files, shared by the launcher and the in-game client.
    /// Every save that changes a profile first copies the previous file into
    /// backups/&lt;name&gt;/, keeping the newest <see cref="BackupsKept"/>.
    /// </summary>
    public sealed class ProfileStore
    {
        public const string DefaultName = "Default";
        public const int BackupsKept = 10;
        public const int MaxNameLength = 40;

        private static readonly string[] ReservedNames =
            { "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
              "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9" };

        private readonly string _profilesDir;
        private readonly string _backupsDir;
        private readonly Func<DateTime> _clock;

        public ProfileStore(string profilesDir, string backupsDir, Func<DateTime>? clock = null)
        {
            _profilesDir = profilesDir;
            _backupsDir = backupsDir;
            _clock = clock ?? (() => DateTime.Now);
        }

        /// <summary>Profile names, sorted. Creates the Default profile if there are none.</summary>
        public IReadOnlyList<string> List()
        {
            Directory.CreateDirectory(_profilesDir);
            var names = Names();
            if (names.Count == 0)
            {
                Save(new Profile { Name = DefaultName });
                names = Names();
            }
            return names;
        }

        private List<string> Names() => Directory.GetFiles(_profilesDir, "*.json")
            .Select(Path.GetFileNameWithoutExtension).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList()!;

        public bool Exists(string name) => File.Exists(FileFor(name));

        /// <exception cref="FileNotFoundException">No such profile.</exception>
        /// <exception cref="ProfileCorruptException">The file is not valid profile JSON. The file is left as it is.</exception>
        public Profile Load(string name)
        {
            var file = FileFor(name);
            if (!File.Exists(file)) throw new FileNotFoundException($"Profile '{name}' does not exist.", file);
            var profile = Read(file, name);
            profile.Name = Sanitize(name);
            return profile;
        }

        private static Profile Read(string file, string label)
        {
            try
            {
                var profile = AetherJson.Deserialize<Profile>(File.ReadAllText(file));
                profile.Modules ??= new Dictionary<string, ModuleState>();
                profile.Ui ??= new UiPreferences();
                foreach (var key in profile.Modules.Keys.ToList())
                {
                    var state = profile.Modules[key] ??= new ModuleState();
                    state.Settings ??= new Dictionary<string, Newtonsoft.Json.Linq.JToken>();
                    state.Keybind ??= "";
                }
                return profile;
            }
            catch (JsonException ex)
            {
                throw new ProfileCorruptException($"Profile '{label}' ({file}) is not valid: {ex.Message}", ex);
            }
        }

        public void Save(Profile profile)
        {
            profile.Name = Sanitize(profile.Name);
            Directory.CreateDirectory(_profilesDir);
            var file = FileFor(profile.Name);
            var json = AetherJson.Serialize(profile);

            if (File.Exists(file))
            {
                if (File.ReadAllText(file) == json) return;
                Backup(profile.Name, file);
            }

            var temp = file + ".tmp";
            File.WriteAllText(temp, json, new UTF8Encoding(false));
            if (File.Exists(file)) File.Delete(file);
            File.Move(temp, file);
        }

        private void Backup(string name, string file)
        {
            var dir = Path.Combine(_backupsDir, name);
            Directory.CreateDirectory(dir);
            var stamp = _clock().ToString("yyyyMMdd-HHmmss");
            // A file that no longer parses is kept for inspection, but not as a backup: the newest
            // ".json" here is what "restore" brings back, and it must be a real profile.
            var extension = ".json";
            try { Load(name); }
            catch (ProfileCorruptException) { extension = ".corrupt"; }
            var target = Path.Combine(dir, stamp + extension);
            for (var n = 2; File.Exists(target); n++) target = Path.Combine(dir, $"{stamp}-{n}{extension}");
            File.Copy(file, target);

            var all = Directory.GetFiles(dir, "*.json").OrderByDescending(f => Path.GetFileName(f), StringComparer.Ordinal).ToList();
            foreach (var old in all.Skip(BackupsKept)) File.Delete(old);
        }

        /// <summary>Path of the newest backup of a profile, or null if it has none.</summary>
        public string? LatestBackup(string name)
        {
            var dir = Path.Combine(_backupsDir, Sanitize(name));
            if (!Directory.Exists(dir)) return null;
            return Directory.GetFiles(dir, "*.json").OrderByDescending(f => Path.GetFileName(f), StringComparer.Ordinal).FirstOrDefault();
        }

        /// <summary>Replaces the profile file with its newest backup. The broken file is kept beside it as .corrupt.</summary>
        public bool RestoreLatestBackup(string name)
        {
            var backup = LatestBackup(name);
            if (backup == null) return false;
            var file = FileFor(name);
            if (File.Exists(file))
            {
                var aside = file + ".corrupt";
                if (File.Exists(aside)) File.Delete(aside);
                File.Move(file, aside);
            }
            File.Copy(backup, file);
            return true;
        }

        public void Delete(string name)
        {
            var file = FileFor(name);
            if (File.Exists(file))
            {
                Backup(Sanitize(name), file);
                File.Delete(file);
            }
        }

        /// <summary>Renames a profile and returns the name actually used.</summary>
        public string Rename(string oldName, string newName)
        {
            var wasActive = string.Equals(ActiveName, Sanitize(oldName), StringComparison.OrdinalIgnoreCase);
            var profile = Load(oldName);
            profile.Name = FreeName(Sanitize(newName));
            Save(profile);
            File.Delete(FileFor(oldName));
            if (wasActive) ActiveName = profile.Name;
            return profile.Name;
        }

        public void Export(string name, string destFile)
        {
            var profile = Load(name);
            File.WriteAllText(destFile, AetherJson.Serialize(profile), new UTF8Encoding(false));
        }

        /// <summary>Imports a profile file and returns the name it was stored under.</summary>
        public string Import(string srcFile)
        {
            var profile = Read(srcFile, Path.GetFileName(srcFile));
            var wanted = Sanitize(string.IsNullOrWhiteSpace(profile.Name) ? Path.GetFileNameWithoutExtension(srcFile) : profile.Name);
            profile.Name = FreeName(wanted);
            Save(profile);
            return profile.Name;
        }

        private string FreeName(string wanted)
        {
            if (!Exists(wanted)) return wanted;
            for (var n = 2; ; n++)
            {
                var suffix = $" ({n})";
                var stem = wanted.Length + suffix.Length > MaxNameLength ? wanted.Substring(0, MaxNameLength - suffix.Length) : wanted;
                // Parentheses are not in the sanitised alphabet, so build the file name directly.
                var candidate = stem + suffix;
                if (!File.Exists(Path.Combine(_profilesDir, candidate + ".json"))) return candidate;
            }
        }

        /// <summary>The profile the client loads at startup. Falls back to Default if the stored one is gone.</summary>
        public string ActiveName
        {
            get
            {
                var file = Path.Combine(_profilesDir, "active.txt");
                if (File.Exists(file))
                {
                    var name = File.ReadAllText(file).Trim();
                    if (name.Length > 0 && File.Exists(Path.Combine(_profilesDir, name + ".json"))) return name;
                }
                List();
                return Exists(DefaultName) ? DefaultName : Names()[0];
            }
            set
            {
                Directory.CreateDirectory(_profilesDir);
                File.WriteAllText(Path.Combine(_profilesDir, "active.txt"), value);
            }
        }

        private string FileFor(string name)
        {
            // Imported duplicates carry a " (n)" suffix; accept that exact shape, sanitise everything else.
            var safe = IsNumberedName(name) ? name : Sanitize(name);
            return Path.Combine(_profilesDir, safe + ".json");
        }

        private static bool IsNumberedName(string name)
        {
            var open = name.LastIndexOf(" (", StringComparison.Ordinal);
            if (open <= 0 || !name.EndsWith(")", StringComparison.Ordinal)) return false;
            var digits = name.Substring(open + 2, name.Length - open - 3);
            return digits.Length > 0 && digits.All(char.IsDigit) && Sanitize(name.Substring(0, open)) == name.Substring(0, open);
        }

        /// <summary>Reduces a name to letters, digits, space, underscore and hyphen; at most 40 characters; never empty or a reserved device name.</summary>
        public static string Sanitize(string? raw)
        {
            if (raw != null && IsNumberedName(raw)) return raw;
            var sb = new StringBuilder();
            foreach (var ch in raw ?? "")
                if ((ch >= 'A' && ch <= 'Z') || (ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9') || ch == ' ' || ch == '_' || ch == '-')
                    sb.Append(ch);
            var name = sb.ToString().Trim();
            if (name.Length > MaxNameLength) name = name.Substring(0, MaxNameLength).Trim();
            if (name.Length == 0) return "Profile";
            if (ReservedNames.Contains(name.ToUpperInvariant())) name += "_";
            return name;
        }
    }
}
