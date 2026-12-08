using Aether.Shared.Models;

namespace Aether.Launcher.Core.Updates;

/// <summary>
/// Replaces the running launcher executable. A running file cannot be overwritten on
/// Windows but it can be renamed, so the old file is moved aside as ".old" and removed
/// on the next start.
/// </summary>
public static class SelfUpdater
{
    /// <summary>The launcher file for this platform: the feed lists them as "win-x64/..." and "linux-x64/...".</summary>
    public static ReleaseFile? FileFor(ComponentRelease release, bool isWindows)
    {
        var prefix = isWindows ? "win-x64/" : "linux-x64/";
        return release.Files.FirstOrDefault(f => f.Path.Replace('\\', '/').StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
    }

    /// <exception cref="IOException">The swap failed; the original executable is back in place.</exception>
    public static void Apply(string stagedFile, string currentExe)
    {
        var old = currentExe + ".old";
        if (File.Exists(old)) File.Delete(old);
        File.Move(currentExe, old);
        try
        {
            File.Copy(stagedFile, currentExe);
            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(currentExe, File.GetUnixFileMode(old) | UnixFileMode.UserExecute);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (File.Exists(currentExe)) File.Delete(currentExe);
            File.Move(old, currentExe);
            throw ex as IOException ?? new IOException(ex.Message, ex);
        }
    }

    /// <summary>Removes the file left behind by the previous update. Safe to call on every start.</summary>
    public static void CleanupOld(string currentExe, Action<string>? log = null)
    {
        var old = currentExe + ".old";
        try { if (File.Exists(old)) File.Delete(old); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { log?.Invoke($"Could not remove {old}: {ex.Message}"); }
    }
}
