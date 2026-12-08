using Aether.Launcher.Core.Steam;
using Aether.Shared;
using Newtonsoft.Json;

namespace Aether.Launcher.Core;

/// <summary>The launcher's own preferences, stored in the AETHER config folder (never in an install directory).</summary>
public sealed class LauncherSettings
{
    /// <summary>Remembered game folder; null means auto-detect.</summary>
    public string? GameDir { get; set; }
    /// <summary>Update feed URL or path. Empty means the feed bundled next to the launcher.</summary>
    public string FeedUrl { get; set; } = "";
    public bool AutoUpdate { get; set; } = true;
    public bool CloseOnLaunch { get; set; }
    /// <summary>The user has said the Proton launch option is set in Steam, for setups where the launcher cannot check.</summary>
    public bool LaunchOptionConfirmed { get; set; }

    public static string DefaultPath => Path.Combine(PlatformPaths.ConfigRoot, "launcher.json");

    /// <summary>Loads settings. A missing file gives defaults; a corrupt one is renamed to .corrupt and defaults returned.</summary>
    public static LauncherSettings Load(string? path = null, Action<string>? log = null)
    {
        path ??= DefaultPath;
        if (!File.Exists(path)) return new LauncherSettings();
        try { return AetherJson.Deserialize<LauncherSettings>(File.ReadAllText(path)); }
        catch (JsonException ex)
        {
            var aside = path + ".corrupt";
            File.Copy(path, aside, overwrite: true);
            log?.Invoke($"Launcher settings at {path} were unreadable ({ex.Message}); kept a copy at {aside} and reset to defaults.");
            return new LauncherSettings();
        }
    }

    public void Save(string? path = null)
    {
        path ??= DefaultPath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, AetherJson.Serialize(this));
    }
}

/// <summary>
/// Where profiles live so that both the launcher (on the host) and the client (inside the
/// game, possibly inside Wine and a Flatpak sandbox) can reach the same folder.
/// </summary>
public static class ClientHome
{
    /// <summary>The shared AETHER data folder as the launcher sees it.</summary>
    public static string HostPath(IPlatform platform, GameInstall install)
    {
        var over = platform.Env(PlatformPaths.HomeOverrideVariable);
        if (!string.IsNullOrWhiteSpace(over)) return over;
        if (!platform.IsWindows && install.IsFlatpak)
            return platform.Home + "/.var/app/com.valvesoftware.Steam/config/Aether"; // visible on both sides of the sandbox
        return PlatformPaths.Resolve(platform.IsWindows, platform.Env, platform.Home);
    }

    /// <summary>The same folder as the game sees it: unchanged on Windows, on Wine's Z: drive under Proton.</summary>
    public static string GameSidePath(string hostPath, bool isWindows)
        => isWindows ? hostPath : "Z:" + hostPath.Replace('/', '\\');
}
