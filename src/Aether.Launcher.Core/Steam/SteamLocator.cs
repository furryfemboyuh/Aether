namespace Aether.Launcher.Core.Steam;

/// <summary>Finds Steam, its libraries and Gorilla Tag on Windows and Linux (native, Flatpak, Snap).</summary>
public sealed class SteamLocator
{
    private readonly IPlatform _platform;
    private readonly Action<string> _log;

    public SteamLocator(IPlatform platform, Action<string>? log = null)
    {
        _platform = platform;
        _log = log ?? (_ => { });
    }

    /// <summary>Existing Steam roots, registry first, de-duplicated by real path.</summary>
    public IEnumerable<string> SteamRoots()
    {
        var candidates = new List<string?>();
        if (_platform.IsWindows)
        {
            candidates.Add(_platform.RegistryString(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath"));
            candidates.Add(_platform.RegistryString(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath"));
            candidates.Add(_platform.RegistryString(@"HKEY_LOCAL_MACHINE\SOFTWARE\Valve\Steam", "InstallPath"));
        }
        candidates.AddRange(_platform.WellKnownSteamRoots());

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var candidate in candidates)
        {
            if (string.IsNullOrWhiteSpace(candidate)) continue;
            string full;
            try { full = RealPath(candidate); }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException)
            {
                _log($"Ignoring unusable Steam path '{candidate}': {ex.Message}");
                continue;
            }
            if (Directory.Exists(Path.Combine(full, "steamapps")) && seen.Add(full)) yield return full;
        }
    }

    /// <summary>Library folders of a Steam root, the root itself first.</summary>
    public IEnumerable<string> Libraries(string steamRoot)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { RealPath(steamRoot) };
        yield return steamRoot;

        var file = Path.Combine(steamRoot, "steamapps", "libraryfolders.vdf");
        if (!File.Exists(file)) yield break;
        VdfNode? folders;
        try { folders = VdfParser.Parse(File.ReadAllText(file))["libraryfolders"]; }
        catch (Exception ex) when (ex is FormatException or IOException or UnauthorizedAccessException)
        {
            _log($"Could not read {file}: {ex.Message}");
            yield break;
        }
        if (folders == null) yield break;
        foreach (var entry in folders.Children.Values)
        {
            // Current format: "0" { "path" "..." }. Old format: "1" "D:\\Lib".
            var path = entry["path"]?.Value ?? entry.Value;
            if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path)) continue;
            if (seen.Add(RealPath(path))) yield return path;
        }
    }

    /// <summary>Finds Gorilla Tag in any Steam library.</summary>
    /// <returns>The install, or null when Steam or the game is not present.</returns>
    /// <exception cref="GameNotReadyException">Steam has the game but it is still downloading or incomplete.</exception>
    public GameInstall? FindGorillaTag()
    {
        GameNotReadyException? notReady = null;
        foreach (var root in SteamRoots())
        {
            foreach (var library in Libraries(root))
            {
                var manifest = Path.Combine(library, "steamapps", $"appmanifest_{GameInstall.AppId}.acf");
                if (!File.Exists(manifest)) continue;
                try
                {
                    var install = FromManifest(manifest, library, root);
                    if (install != null) return install;
                }
                catch (GameNotReadyException ex) { notReady ??= ex; }
            }
        }
        if (notReady != null) throw notReady;
        return null;
    }

    private GameInstall? FromManifest(string manifestFile, string library, string steamRoot)
    {
        VdfNode? state;
        try { state = VdfParser.Parse(File.ReadAllText(manifestFile))["AppState"]; }
        catch (Exception ex) when (ex is FormatException or IOException or UnauthorizedAccessException)
        {
            _log($"Could not read {manifestFile}: {ex.Message}");
            return null;
        }
        if (state == null) return null;

        var installDir = state["installdir"]?.Value ?? "Gorilla Tag";
        var gameDir = Path.Combine(library, "steamapps", "common", installDir);
        int.TryParse(state["StateFlags"]?.Value, out var flags);
        const int fullyInstalled = 4;
        if ((flags & fullyInstalled) == 0)
            throw new GameNotReadyException("Gorilla Tag is still downloading in Steam. Let the download finish, then try again.");
        if (!File.Exists(Path.Combine(gameDir, GameInstall.ExeName)))
            throw new GameNotReadyException($"Steam lists Gorilla Tag as installed but '{GameInstall.ExeName}' is missing from {gameDir}. Let the download finish or verify the game files in Steam.");

        return Build(gameDir, state["buildid"]?.Value ?? "", steamRoot, library);
    }

    /// <summary>Checks a folder the user picked. Returns null if it is not a Gorilla Tag folder.</summary>
    public GameInstall? Inspect(string gameDir)
    {
        if (string.IsNullOrWhiteSpace(gameDir) || !File.Exists(Path.Combine(gameDir, GameInstall.ExeName))) return null;

        // A Steam install sits at <library>/steamapps/common/<dir>; a copied folder does not.
        var common = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(gameDir)));
        var steamapps = common == null ? null : Path.GetDirectoryName(common);
        var library = steamapps == null ? null : Path.GetDirectoryName(steamapps);
        var buildId = "";
        if (steamapps != null && library != null && string.Equals(Path.GetFileName(steamapps), "steamapps", StringComparison.OrdinalIgnoreCase))
        {
            var manifest = Path.Combine(steamapps, $"appmanifest_{GameInstall.AppId}.acf");
            if (File.Exists(manifest))
            {
                try { buildId = VdfParser.Parse(File.ReadAllText(manifest))["AppState"]?["buildid"]?.Value ?? ""; }
                catch (Exception ex) when (ex is FormatException or IOException or UnauthorizedAccessException)
                {
                    _log($"Could not read {manifest}: {ex.Message}");
                }
            }
            var owner = SteamRoots().FirstOrDefault(r => Libraries(r).Any(l => SamePath(l, library))) ?? library;
            return Build(gameDir, buildId, owner, library);
        }
        return Build(gameDir, buildId, "", Path.GetFullPath(gameDir));
    }

    private GameInstall Build(string gameDir, string buildId, string steamRoot, string library)
    {
        var bepInEx = File.Exists(Path.Combine(gameDir, "winhttp.dll")) &&
                      File.Exists(Path.Combine(gameDir, "BepInEx", "core", "BepInEx.dll"));
        string? aether = null;
        var versionFile = Path.Combine(gameDir, "BepInEx", "plugins", "Aether", "version.txt");
        if (File.Exists(versionFile))
        {
            try { aether = File.ReadAllText(versionFile).Trim(); }
            catch (IOException ex) { _log($"Could not read {versionFile}: {ex.Message}"); }
        }
        var flatpak = (steamRoot + "|" + library).Contains("com.valvesoftware.Steam", StringComparison.Ordinal);
        return new GameInstall(gameDir, buildId, steamRoot, library, !_platform.IsWindows, flatpak, bepInEx, string.IsNullOrEmpty(aether) ? null : aether);
    }

    private static bool SamePath(string a, string b)
        => string.Equals(RealPath(a), RealPath(b), StringComparison.OrdinalIgnoreCase);

    /// <summary>Full path with symlinks on the final component resolved (~/.steam/steam is usually a link).</summary>
    private static string RealPath(string path)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        var info = new DirectoryInfo(full);
        if (info.Exists && info.LinkTarget != null)
        {
            var target = info.ResolveLinkTarget(true);
            if (target != null) return Path.TrimEndingDirectorySeparator(target.FullName);
        }
        return full;
    }
}
