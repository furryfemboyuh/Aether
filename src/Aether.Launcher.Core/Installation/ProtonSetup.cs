using System.Diagnostics;
using Aether.Launcher.Core.Steam;

namespace Aether.Launcher.Core.Installation;

/// <summary>
/// Under Proton, Wine loads its own winhttp.dll unless told otherwise, so BepInEx never
/// starts. The fix is a Steam launch option, which this class writes into Steam's per-user
/// config when Steam is closed. Steam does not always pass that option on, so the same override
/// is also written into the game's own Proton prefix. On Windows there is nothing to do.
/// </summary>
public sealed class ProtonSetup
{
    public const string Override = "WINEDLLOVERRIDES=\"winhttp=n,b\"";
    private static readonly string[] AppPath = { "UserLocalConfigStore", "Software", "Valve", "Steam", "apps", GameInstall.AppId };

    private readonly Func<bool> _isSteamRunning;
    /// <summary>Why the last <see cref="TryApply"/> returned false.</summary>
    public string? LastError { get; private set; }

    public ProtonSetup(Func<bool>? isSteamRunning = null) => _isSteamRunning = isSteamRunning ?? IsSteamRunning;

    /// <summary>The launch option to paste into Steam by hand when it cannot be written automatically.</summary>
    public string LaunchOption => Override + " %command%";

    /// <summary>Adds the override to whatever launch options the user already has.</summary>
    public static string Merge(string? existing)
    {
        var current = (existing ?? "").Trim();
        if (current.Contains("winhttp", StringComparison.OrdinalIgnoreCase)) return current;
        if (current.Length == 0) return Override + " %command%";
        if (current.Contains("%command%", StringComparison.Ordinal)) return Override + " " + current;
        return Override + " %command% " + current;
    }

    public bool IsConfigured(GameInstall install)
    {
        if (!install.IsProton) return true;
        var files = ConfigFiles(install);
        // One account is enough: a second Steam login that never played the game has no entry,
        // and must not keep the launcher asking for a step that is already done.
        foreach (var file in files)
        {
            try
            {
                var options = VdfEditor.Get(File.ReadAllText(file), AppPath, "LaunchOptions");
                if (options != null && options.Contains("winhttp", StringComparison.OrdinalIgnoreCase)) return true;
            }
            catch (Exception ex) when (ex is FormatException or IOException or UnauthorizedAccessException)
            {
                LastError = $"Could not read {file}: {ex.Message}";
            }
        }
        return false;
    }

    /// <summary>Writes the launch option for every Steam user on this machine. Each file is backed up first.</summary>
    /// <returns>False when nothing was changed; see <see cref="LastError"/>.</returns>
    public bool TryApply(GameInstall install)
    {
        LastError = null;
        if (!install.IsProton) return true;
        if (_isSteamRunning())
        {
            LastError = "Steam is running and would overwrite the change. Close Steam and try again, or paste the launch option in by hand.";
            return false;
        }
        var files = ConfigFiles(install);
        if (files.Count == 0)
        {
            LastError = $"No Steam user configuration was found under {Path.Combine(install.SteamRoot, "userdata")}.";
            return false;
        }

        try
        {
            // Compute every edit before writing anything, so one bad file changes nothing.
            var edits = new List<(string file, string text)>();
            foreach (var file in files)
            {
                var text = File.ReadAllText(file);
                var merged = Merge(VdfEditor.Get(text, AppPath, "LaunchOptions"));
                edits.Add((file, VdfEditor.Set(text, AppPath, "LaunchOptions", merged)));
            }
            foreach (var (file, text) in edits)
            {
                // Keep the copy from before AETHER first touched the file; later runs must not replace it.
                if (!File.Exists(file + ".aether-backup")) File.Copy(file, file + ".aether-backup");
                File.WriteAllText(file, text);
            }
            return true;
        }
        catch (Exception ex) when (ex is FormatException or IOException or UnauthorizedAccessException)
        {
            LastError = $"Could not update Steam's configuration: {ex.Message}";
            return false;
        }
    }

    private const string OverridesHeader = "[Software\\\\Wine\\\\DllOverrides]";
    private const string WinhttpLine = "\"winhttp\"=\"native,builtin\"";

    /// <summary>
    /// Adds the winhttp override to the text of a Wine prefix's user.reg. This is the same
    /// setting as the launch option, kept inside the game's own Proton prefix, so BepInEx loads
    /// even when Steam starts the game without its launch options.
    /// </summary>
    public static string AddWinhttpOverride(string userReg)
    {
        var lines = userReg.Split('\n').ToList();
        var header = lines.FindIndex(l => l.StartsWith(OverridesHeader, StringComparison.Ordinal));
        if (header < 0)
        {
            var stamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var text = userReg.EndsWith("\n", StringComparison.Ordinal) ? userReg : userReg + "\n";
            return text + $"\n{OverridesHeader} {stamp}\n{WinhttpLine}\n";
        }
        var insertAt = header + 1;
        for (var i = header + 1; i < lines.Count && lines[i].Length > 0 && !lines[i].StartsWith("[", StringComparison.Ordinal); i++)
        {
            if (lines[i].StartsWith("#", StringComparison.Ordinal)) { insertAt = i + 1; continue; }
            if (!lines[i].StartsWith("\"winhttp\"=", StringComparison.OrdinalIgnoreCase)) continue;
            if (lines[i].Substring("\"winhttp\"=".Length).StartsWith("\"native", StringComparison.OrdinalIgnoreCase)) return userReg;
            lines[i] = WinhttpLine;
            return string.Join("\n", lines);
        }
        lines.Insert(insertAt, WinhttpLine);
        return string.Join("\n", lines);
    }

    private static string? UserReg(GameInstall install)
        => install.ProtonPrefix == null ? null : Path.Combine(install.ProtonPrefix, "user.reg");

    /// <summary>True when the game's Proton prefix already loads the native winhttp.dll. Always true on Windows.</summary>
    public bool PrefixConfigured(GameInstall install)
    {
        var file = UserReg(install);
        if (file == null) return true;
        try { return File.Exists(file) && AddWinhttpOverride(File.ReadAllText(file)) == File.ReadAllText(file); }
        catch (IOException ex) { LastError = $"Could not read {file}: {ex.Message}"; return false; }
    }

    /// <summary>
    /// Writes the winhttp override into the game's Proton prefix, backing the file up the first time.
    /// Only call it while the game is closed: Wine rewrites user.reg when the game exits.
    /// </summary>
    /// <returns>False when nothing was changed; see <see cref="LastError"/>.</returns>
    public bool TryApplyPrefix(GameInstall install)
    {
        LastError = null;
        var file = UserReg(install);
        if (file == null) return true;
        if (!File.Exists(file))
        {
            LastError = $"The game's Proton prefix does not exist yet ({file}). Start the game once, then this is set on the next launch.";
            return false;
        }
        try
        {
            var text = File.ReadAllText(file);
            var updated = AddWinhttpOverride(text);
            if (updated == text) return true;
            if (!File.Exists(file + ".aether-backup")) File.Copy(file, file + ".aether-backup");
            File.WriteAllText(file, updated);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LastError = $"Could not update the game's Proton prefix: {ex.Message}";
            return false;
        }
    }

    private static List<string> ConfigFiles(GameInstall install)
    {
        var userdata = Path.Combine(install.SteamRoot, "userdata");
        if (string.IsNullOrEmpty(install.SteamRoot) || !Directory.Exists(userdata)) return new List<string>();
        return Directory.GetDirectories(userdata)
            .Where(d => Path.GetFileName(d) != "0")
            .Select(d => Path.Combine(d, "config", "localconfig.vdf"))
            .Where(File.Exists).ToList();
    }

    private static bool IsSteamRunning()
    {
        foreach (var name in new[] { "steam", "steamwebhelper" })
        {
            var processes = Process.GetProcessesByName(name);
            var any = processes.Length > 0;
            foreach (var p in processes) p.Dispose();
            if (any) return true;
        }
        return false;
    }
}
