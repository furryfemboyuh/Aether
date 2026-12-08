using System.ComponentModel;
using System.Diagnostics;
using Aether.Launcher.Core.Steam;

namespace Aether.Launcher.Core.Installation;

public sealed record LaunchCommand(string FileName, string[] Arguments, bool UseShellExecute);

/// <summary>Starts Gorilla Tag through Steam so Steam's own launch options, Proton and DRM all apply.</summary>
public sealed class GameLauncher
{
    public const string SteamUrl = "steam://rungameid/" + GameInstall.AppId;

    public static LaunchCommand Command(bool isWindows, bool isFlatpak)
    {
        if (isWindows) return new LaunchCommand(SteamUrl, Array.Empty<string>(), true);
        if (isFlatpak) return new LaunchCommand("flatpak", new[] { "run", "com.valvesoftware.Steam", SteamUrl }, false);
        return new LaunchCommand("xdg-open", new[] { SteamUrl }, false);
    }

    /// <exception cref="InvalidOperationException">Steam could not be started; the message says why.</exception>
    public void Launch(GameInstall install, bool isWindows)
    {
        var command = Command(isWindows, install.IsFlatpak);
        var info = new ProcessStartInfo(command.FileName) { UseShellExecute = command.UseShellExecute };
        foreach (var argument in command.Arguments) info.ArgumentList.Add(argument);
        try
        {
            using var process = Process.Start(info);
        }
        catch (Exception ex) when (ex is Win32Exception or FileNotFoundException or InvalidOperationException)
        {
            throw new InvalidOperationException($"Could not start Steam with '{command.FileName} {string.Join(' ', command.Arguments)}': {ex.Message}", ex);
        }
    }
}
