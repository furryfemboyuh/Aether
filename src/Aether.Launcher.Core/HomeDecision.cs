using Aether.Launcher.Core.Installation;
using Aether.Launcher.Core.Steam;
using Aether.Launcher.Core.Updates;

namespace Aether.Launcher.Core;

public enum HomeAction { LocateGame, WaitForDownload, Install, Update, Repair, ConfigureProton, Launch, Incompatible, FeedUnavailable }

/// <summary>Decides what the launcher's main button does, from what was found on disk and in the feed.</summary>
public static class HomeDecision
{
    /// <param name="install">The game, or null if not found.</param>
    /// <param name="gameNotReady">Steam has the game but it is still downloading.</param>
    /// <param name="status">Feed comparison, or null when the feed could not be read.</param>
    /// <param name="report">Result of verifying installed client files, or null if not checked.</param>
    /// <param name="protonConfigured">Whether the Proton launch option is in place (always true on Windows).</param>
    /// <param name="bepInExCurrent">Whether the installed BepInEx is the release this launcher pins.</param>
    public static HomeAction Decide(GameInstall? install, bool gameNotReady, UpdateStatus? status, RepairReport? report, bool protonConfigured, bool bepInExCurrent = true)
    {
        if (install == null) return gameNotReady ? HomeAction.WaitForDownload : HomeAction.LocateGame;

        if (!install.BepInExInstalled || install.AetherVersion == null)
        {
            if (status == null) return HomeAction.FeedUnavailable;
            return status.ClientCompatible ? HomeAction.Install : HomeAction.Incompatible;
        }
        if (status != null && status.ClientUpdate && status.ClientCompatible) return HomeAction.Update;
        // The loader itself is out of date (or was installed by something else). Needs the feed, because updating reinstalls the client too.
        if (!bepInExCurrent && status != null && status.ClientCompatible) return HomeAction.Update;
        if (report != null && !report.Ok) return HomeAction.Repair;
        if (install.IsProton && !protonConfigured) return HomeAction.ConfigureProton;
        return HomeAction.Launch;
    }

    public static string Label(HomeAction action) => action switch
    {
        HomeAction.LocateGame => "Locate Game",
        HomeAction.WaitForDownload => "Check Again",
        HomeAction.Install => "Install",
        HomeAction.Update => "Update",
        HomeAction.Repair => "Repair",
        HomeAction.ConfigureProton => "Finish Setup",
        HomeAction.Launch => "Launch",
        HomeAction.Incompatible => "Check Again",
        HomeAction.FeedUnavailable => "Retry",
        _ => "Continue",
    };

    /// <summary>One sentence under the button saying where things stand.</summary>
    public static string Describe(HomeAction action) => action switch
    {
        HomeAction.LocateGame => "Gorilla Tag was not found automatically. Choose its folder to continue.",
        HomeAction.WaitForDownload => "Gorilla Tag is still downloading in Steam. Come back when it has finished.",
        HomeAction.Install => "Ready to install BepInEx and the AETHER client into Gorilla Tag.",
        HomeAction.Update => "A newer AETHER client is available.",
        HomeAction.Repair => "Some AETHER files are missing or changed. Repair restores them.",
        HomeAction.ConfigureProton => "One Steam launch option is needed so the game loads AETHER under Proton.",
        HomeAction.Launch => "Everything is in place.",
        HomeAction.Incompatible => "This AETHER release needs a newer Gorilla Tag build. Update the game in Steam.",
        HomeAction.FeedUnavailable => "The update feed could not be read, so AETHER cannot be installed right now.",
        _ => "",
    };
}
