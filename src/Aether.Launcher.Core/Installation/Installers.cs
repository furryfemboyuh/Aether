using System.IO.Compression;
using Aether.Launcher.Core.Steam;
using Aether.Launcher.Core.Updates;
using Aether.Shared;
using Aether.Shared.Models;

namespace Aether.Launcher.Core.Installation;

public readonly record struct InstallProgress(string Stage, string File, long Received, long Total);

/// <summary>A file could not be replaced, usually because the game is running. Nothing was changed.</summary>
public sealed class InstallBlockedException : Exception
{
    public string Path { get; }
    public InstallBlockedException(string path, Exception? inner = null)
        : base($"'{System.IO.Path.GetFileName(path)}' is in use ({path}). Close Gorilla Tag and try again.", inner) => Path = path;
}

/// <summary>Gorilla Tag is running, so its files must not be changed.</summary>
public sealed class GameRunningException : Exception
{
    public GameRunningException()
        : base("Gorilla Tag is running. Close the game, then try again; changing its files while it runs can break the session.") { }
}

public sealed record RepairReport(IReadOnlyList<string> Missing, IReadOnlyList<string> Modified)
{
    public bool Ok => Missing.Count == 0 && Modified.Count == 0;
}

internal static class FileLocks
{
    /// <summary>Throws <see cref="InstallBlockedException"/> if an existing file cannot be opened exclusively.</summary>
    public static void EnsureWritable(string path)
    {
        if (!File.Exists(path)) return;
        try { using var _ = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { throw new InstallBlockedException(path, ex); }
    }
}

/// <summary>Installs the official BepInEx 5 (x64, Mono) release into the game folder.</summary>
public sealed class BepInExInstaller
{
    /// <summary>The pinned official release. The hash was taken from the GitHub release asset.</summary>
    public static ReleaseFile OfficialRelease => new()
    {
        Path = "BepInEx_win_x64_" + PinnedVersion + ".zip",
        Url = "https://github.com/BepInEx/BepInEx/releases/download/v" + PinnedVersion + "/BepInEx_win_x64_" + PinnedVersion + ".zip",
        Sha256 = "6c57a714a892efb4e9e1fef63d608a3391f30ec984031c465404e4ee381a0755",
        Size = 642076,
    };

    /// <summary>
    /// 5.4.23.2 (Doorstop 4.3.0) crashes Gorilla Tag's Unity 6 player at startup with an access
    /// violation inside the proxy DLL; this release carries Doorstop 4.5 and the Unity 6 fixes.
    /// </summary>
    public const string PinnedVersion = "5.4.23.6";

    /// <summary>Written after a successful install; holds the hash of the archive that was unpacked.</summary>
    public const string MarkerFile = "aether-bepinex.sha256";

    private readonly Downloader _downloader;
    private readonly string _cacheDir;
    private readonly ReleaseFile _source;

    public BepInExInstaller(Downloader downloader, string cacheDir, ReleaseFile? source = null)
    {
        _downloader = downloader;
        _cacheDir = cacheDir;
        _source = source ?? OfficialRelease;
    }

    public bool IsInstalled(GameInstall install)
        => File.Exists(Path.Combine(install.GameDir, "winhttp.dll")) &&
           File.Exists(Path.Combine(install.BepInExDir, "core", "BepInEx.dll"));

    /// <summary>True when the BepInEx in the game folder is the release this launcher installs. One put there by anything else is not.</summary>
    public bool IsCurrent(GameInstall install)
    {
        if (!IsInstalled(install)) return false;
        var marker = Path.Combine(install.BepInExDir, MarkerFile);
        try { return File.Exists(marker) && string.Equals(File.ReadAllText(marker).Trim(), _source.Sha256, StringComparison.OrdinalIgnoreCase); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; } // unreadable marker: reinstalling is the safe answer
    }

    /// <exception cref="HashMismatchException">The archive is not the pinned release.</exception>
    /// <exception cref="InvalidDataException">The archive contains a path outside the game folder.</exception>
    /// <exception cref="InstallBlockedException">A file is locked (the game is running).</exception>
    public async Task InstallAsync(GameInstall install, IProgress<InstallProgress>? progress, CancellationToken ct)
    {
        var zipPath = Path.Combine(_cacheDir, "bepinex-" + _source.Sha256.Substring(0, Math.Min(12, _source.Sha256.Length)) + ".zip");
        await _downloader.DownloadAsync(_source, zipPath,
            Relay(progress, "Downloading BepInEx", _source.Path), ct).ConfigureAwait(false);

        var gameRoot = Path.GetFullPath(install.GameDir) + Path.DirectorySeparatorChar;
        using var zip = ZipFile.OpenRead(zipPath);
        var plan = new List<(ZipArchiveEntry entry, string target)>();
        foreach (var entry in zip.Entries)
        {
            var target = Path.GetFullPath(Path.Combine(install.GameDir, entry.FullName.Replace('\\', '/')));
            if (!target.StartsWith(gameRoot, StringComparison.Ordinal))
                throw new InvalidDataException($"BepInEx archive entry '{entry.FullName}' points outside the game folder. Refusing to install.");
            if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\')) continue;
            plan.Add((entry, target));
        }
        foreach (var (_, target) in plan) FileLocks.EnsureWritable(target);

        var configRoot = Path.Combine(gameRoot, "BepInEx", "config") + Path.DirectorySeparatorChar;
        var done = 0;
        foreach (var (entry, target) in plan)
        {
            ct.ThrowIfCancellationRequested();
            progress?.Report(new InstallProgress("Installing BepInEx", entry.FullName, ++done, plan.Count));
            if (target.StartsWith(configRoot, StringComparison.Ordinal) && File.Exists(target)) continue; // the user's settings win
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            entry.ExtractToFile(target, overwrite: true);
        }
        Directory.CreateDirectory(Path.Combine(install.BepInExDir, "plugins"));
        File.WriteAllText(Path.Combine(install.BepInExDir, MarkerFile), _source.Sha256);
    }

    public static IProgress<DownloadProgress>? Relay(IProgress<InstallProgress>? progress, string stage, string file)
        => progress == null ? null : new RelayProgress(p => progress.Report(new InstallProgress(stage, file, p.Received, p.Total)));

    private sealed class RelayProgress : IProgress<DownloadProgress>
    {
        private readonly Action<DownloadProgress> _report;
        public RelayProgress(Action<DownloadProgress> report) => _report = report;
        public void Report(DownloadProgress value) => _report(value);
    }
}

/// <summary>Installs, verifies, repairs and removes the AETHER client in BepInEx/plugins/Aether.</summary>
public sealed class ClientInstaller
{
    public const string VersionFile = "version.txt";
    public const string HomeFile = "home.txt";
    /// <summary>Files in the plugin folder that an update never removes.</summary>
    private static readonly string[] Preserved = { VersionFile, HomeFile };

    private readonly Downloader _downloader;
    private readonly string _cacheDir;

    public ClientInstaller(Downloader downloader, string cacheDir)
    {
        _downloader = downloader;
        _cacheDir = cacheDir;
    }

    /// <summary>
    /// Downloads and verifies every file into a staging folder first; only when all are good
    /// and none of the targets is locked does it touch the install.
    /// </summary>
    /// <param name="gameSideHome">The AETHER data folder as the game sees it; written to home.txt for the client.</param>
    public async Task InstallAsync(GameInstall install, ComponentRelease release, IProgress<InstallProgress>? progress, CancellationToken ct, string? gameSideHome = null)
    {
        if (release.Files.Count == 0)
            throw new InvalidOperationException($"Client release {release.Version} lists no files; the update feed is incomplete.");

        var staged = await StageAsync(release, release.Files, progress, ct).ConfigureAwait(false);

        var wanted = new HashSet<string>(release.Files.Select(f => Normalize(f.Path)), StringComparer.OrdinalIgnoreCase);
        var stale = Directory.Exists(install.AetherDir)
            ? Directory.GetFiles(install.AetherDir, "*", SearchOption.AllDirectories)
                .Where(f => !wanted.Contains(Normalize(Path.GetRelativePath(install.AetherDir, f))) &&
                            !Preserved.Contains(Path.GetFileName(f), StringComparer.OrdinalIgnoreCase)).ToList()
            : new List<string>();

        foreach (var file in release.Files) FileLocks.EnsureWritable(Target(install, file));
        foreach (var file in stale) FileLocks.EnsureWritable(file);

        Copy(install, staged, progress);
        foreach (var file in stale) File.Delete(file);
        if (gameSideHome != null) File.WriteAllText(Path.Combine(install.AetherDir, HomeFile), gameSideHome);
        File.WriteAllText(Path.Combine(install.AetherDir, VersionFile), release.Version);
    }

    public Task<RepairReport> VerifyAsync(GameInstall install, ComponentRelease release) => Task.Run(() =>
    {
        var missing = new List<string>();
        var modified = new List<string>();
        foreach (var file in release.Files)
        {
            var target = Target(install, file);
            if (!File.Exists(target)) missing.Add(file.Path);
            else if (Hashing.Sha256File(target) != file.Sha256.Trim().ToLowerInvariant()) modified.Add(file.Path);
        }
        return new RepairReport(missing, modified);
    });

    /// <summary>Re-downloads only the files that are missing or changed.</summary>
    public async Task RepairAsync(GameInstall install, ComponentRelease release, IProgress<InstallProgress>? progress, CancellationToken ct)
    {
        var report = await VerifyAsync(install, release).ConfigureAwait(false);
        if (report.Ok) return;
        var bad = new HashSet<string>(report.Missing.Concat(report.Modified));
        var files = release.Files.Where(f => bad.Contains(f.Path)).ToList();
        var staged = await StageAsync(release, files, progress, ct).ConfigureAwait(false);
        foreach (var file in files) FileLocks.EnsureWritable(Target(install, file));
        Copy(install, staged, progress);
    }

    public void Uninstall(GameInstall install)
    {
        if (!Directory.Exists(install.AetherDir)) return;
        foreach (var file in Directory.GetFiles(install.AetherDir, "*", SearchOption.AllDirectories)) FileLocks.EnsureWritable(file);
        Directory.Delete(install.AetherDir, recursive: true);
    }

    private async Task<List<(ReleaseFile file, string staged)>> StageAsync(ComponentRelease release, IReadOnlyList<ReleaseFile> files, IProgress<InstallProgress>? progress, CancellationToken ct)
    {
        var stagingDir = Path.Combine(_cacheDir, "staging", "client-" + release.Version);
        var result = new List<(ReleaseFile, string)>();
        foreach (var file in files)
        {
            if (!FeedClient.IsSafeRelativePath(file.Path))
                throw new InvalidOperationException($"Release file path '{file.Path}' is not a safe relative path.");
            var staged = Path.Combine(stagingDir, Normalize(file.Path));
            await _downloader.DownloadAsync(file, staged, BepInExInstaller.Relay(progress, "Downloading AETHER", file.Path), ct).ConfigureAwait(false);
            result.Add((file, staged));
        }
        return result;
    }

    /// <summary>
    /// Swaps the staged files in so that either all of them land or none do. Each is first
    /// copied beside its target as ".new"; only when every copy exists are the old files moved
    /// aside and the new ones renamed into place. Any failure restores what was there.
    /// </summary>
    private static void Copy(GameInstall install, List<(ReleaseFile file, string staged)> staged, IProgress<InstallProgress>? progress)
    {
        var prepared = new List<string>();   // targets whose ".new" exists
        var swapped = new List<(string target, bool hadOld)>();
        string current = install.AetherDir;
        try
        {
            foreach (var (file, source) in staged)
            {
                current = Target(install, file);
                Directory.CreateDirectory(Path.GetDirectoryName(current)!);
                File.Copy(source, current + ".new", overwrite: true);
                prepared.Add(current);
            }
            var done = 0;
            foreach (var (file, _) in staged)
            {
                current = Target(install, file);
                var hadOld = File.Exists(current);
                if (hadOld) File.Move(current, current + ".old", overwrite: true);
                swapped.Add((current, hadOld));
                File.Move(current + ".new", current);
                progress?.Report(new InstallProgress("Installing AETHER", file.Path, ++done, staged.Count));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            foreach (var (target, hadOld) in Enumerable.Reverse(swapped))
            {
                try
                {
                    if (File.Exists(target + ".old") || !hadOld) File.Delete(target);
                    if (hadOld && File.Exists(target + ".old")) File.Move(target + ".old", target);
                }
                catch (Exception undo) when (undo is IOException or UnauthorizedAccessException) { /* the original failure below is the one to report; Repair fixes what is left */ }
            }
            foreach (var target in prepared) TryDelete(target + ".new");
            throw new InstallBlockedException(current, ex);
        }
        foreach (var (target, _) in swapped) TryDelete(target + ".old");
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* a leftover .old/.new is harmless and removed by the next install */ }
    }

    private static string Target(GameInstall install, ReleaseFile file) => Path.Combine(install.AetherDir, Normalize(file.Path));
    private static string Normalize(string relative) => relative.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar);
}

/// <summary>Tells whether Gorilla Tag is running, so its files are never changed underneath it.</summary>
public static class GameProcess
{
    public const string ExeName = "Gorilla Tag.exe";

    public static bool IsRunning(bool isWindows)
    {
        try
        {
            if (isWindows) return System.Diagnostics.Process.GetProcessesByName(Path.GetFileNameWithoutExtension(ExeName)).Length > 0;
            // Under Proton the game is a Wine process; its command line still names the exe.
            if (!Directory.Exists("/proc")) return false;
            foreach (var dir in Directory.EnumerateDirectories("/proc"))
            {
                if (!char.IsDigit(Path.GetFileName(dir)[0])) continue;
                try
                {
                    if (CommandLineIsGame(File.ReadAllText(Path.Combine(dir, "cmdline")))) return true;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* the process ended or belongs to another user: not ours to judge */ }
            }
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return false; // cannot tell; the per-file lock check still applies on Windows
        }
    }

    /// <summary>True when a process's argument list starts the game itself (not a tool that merely mentions its folder).</summary>
    public static bool CommandLineIsGame(string cmdline)
    {
        foreach (var arg in cmdline.Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            var name = arg.Replace('\\', '/');
            if (name.EndsWith("/" + ExeName, StringComparison.OrdinalIgnoreCase) || string.Equals(name, ExeName, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }
}
