using Aether.Shared;
using Aether.Shared.Models;

namespace Aether.Launcher.Core.Updates;

public sealed record UpdateStatus(bool LauncherUpdate, bool ClientUpdate, bool ClientCompatible, string Changelog);

/// <summary>Compares what is installed with what the feed offers.</summary>
public sealed class UpdateChecker
{
    /// <param name="clientVersion">Installed client version, or null when it is not installed.</param>
    /// <param name="gameBuild">Steam build id of the game; empty when unknown (treated as compatible).</param>
    public UpdateStatus Check(UpdateManifest manifest, string launcherVersion, string? clientVersion, string gameBuild)
    {
        var compatible = string.IsNullOrWhiteSpace(manifest.Client.MinGameBuild)
                         || string.IsNullOrWhiteSpace(gameBuild)
                         || (long.TryParse(manifest.Client.MinGameBuild, out var min) && long.TryParse(gameBuild, out var game) && game >= min);
        return new UpdateStatus(
            IsNewer(manifest.Launcher.Version, launcherVersion),
            IsNewer(manifest.Client.Version, clientVersion),
            compatible,
            manifest.Client.Changelog ?? "");
    }

    private static bool IsNewer(string offered, string? installed)
    {
        if (!SemVer.TryParse(offered, out var feed)) return false;
        if (!SemVer.TryParse(installed, out var current)) return true;
        return feed > current;
    }
}
