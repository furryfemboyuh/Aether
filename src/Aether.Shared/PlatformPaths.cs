using System;
using System.IO;
using System.Runtime.InteropServices;

namespace Aether.Shared
{
    /// <summary>
    /// The single place that decides where AETHER keeps user data.
    /// Windows: %AppData%\Aether. Linux: $XDG_CONFIG_HOME/Aether or ~/.config/Aether.
    /// AETHER_HOME overrides both (used by tests and by the in-game client under Proton).
    /// </summary>
    public static class PlatformPaths
    {
        public const string HomeOverrideVariable = "AETHER_HOME";

        public static string ConfigRoot
        {
            get
            {
                var over = Environment.GetEnvironmentVariable(HomeOverrideVariable);
                if (!string.IsNullOrWhiteSpace(over)) return over!;
                return Resolve(
                    RuntimeInformation.IsOSPlatform(OSPlatform.Windows),
                    Environment.GetEnvironmentVariable,
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
            }
        }

        public static string ProfilesDir => Path.Combine(ConfigRoot, "profiles");
        public static string BackupsDir => Path.Combine(ConfigRoot, "backups");
        public static string LogsDir => Path.Combine(ConfigRoot, "logs");
        public static string CacheDir => Path.Combine(ConfigRoot, "cache");

        /// <summary>Pure resolution of the config root so both layouts are testable on any OS.</summary>
        public static string Resolve(bool isWindows, Func<string, string?> env, string home)
        {
            if (isWindows)
            {
                var appData = env("APPDATA");
                if (string.IsNullOrWhiteSpace(appData)) appData = Path.Combine(home, "AppData", "Roaming");
                return Path.Combine(appData!, "Aether");
            }
            var xdg = env("XDG_CONFIG_HOME");
            if (string.IsNullOrWhiteSpace(xdg)) xdg = Path.Combine(home, ".config");
            return Path.Combine(xdg!, "Aether");
        }
    }
}
