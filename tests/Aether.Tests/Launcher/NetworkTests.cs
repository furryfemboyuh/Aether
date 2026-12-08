using Aether.Launcher.Core.Installation;
using Aether.Launcher.Core.Steam;
using Aether.Launcher.Core.Updates;

namespace Aether.Tests.Launcher;

/// <summary>
/// Talks to the real internet, so it only runs when asked: AETHER_NETWORK_TESTS=1 dotnet test.
/// It is the check that the pinned BepInEx release still exists and still matches its hash.
/// </summary>
public class NetworkTests
{
    [Fact]
    public async Task The_pinned_BepInEx_release_downloads_verifies_and_installs()
    {
        if (Environment.GetEnvironmentVariable("AETHER_NETWORK_TESTS") != "1") return;

        using var temp = new TempDir();
        var gameDir = temp.File("Gorilla Tag");
        Directory.CreateDirectory(gameDir);
        var install = new GameInstall(gameDir, "1", temp.File("lib"), temp.File("lib"), false, false, false, null);
        using var http = new HttpClient();
        http.DefaultRequestHeaders.UserAgent.ParseAdd("AetherLauncher/test");
        var installer = new BepInExInstaller(new Downloader(http), temp.File("cache"));

        await installer.InstallAsync(install, null, CancellationToken.None);

        Assert.True(installer.IsInstalled(install));
        Assert.True(File.Exists(Path.Combine(gameDir, "winhttp.dll")));
        Assert.True(File.Exists(Path.Combine(gameDir, "doorstop_config.ini")));
        Assert.True(File.Exists(Path.Combine(gameDir, "BepInEx", "core", "BepInEx.dll")));
    }
}
