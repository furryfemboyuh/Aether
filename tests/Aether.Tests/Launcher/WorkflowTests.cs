using Aether.Launcher.Core;
using Aether.Launcher.Core.Installation;
using Aether.Launcher.Core.Steam;
using Aether.Launcher.Core.Updates;

namespace Aether.Tests.Launcher;

public class HomeDecisionTests
{
    private static GameInstall Game(bool bep = true, string? aether = "0.1.0", bool proton = false)
        => new("/g", "100", "/s", "/s", proton, false, bep, aether);
    private static readonly UpdateStatus Current = new(false, false, true, "");
    private static readonly RepairReport Clean = new(Array.Empty<string>(), Array.Empty<string>());

    [Fact] public void Outdated_bepinex_means_update() => Assert.Equal(HomeAction.Update, HomeDecision.Decide(Game(), false, Current, Clean, true, bepInExCurrent: false));
    [Fact] public void No_game_means_locate() => Assert.Equal(HomeAction.LocateGame, HomeDecision.Decide(null, false, Current, Clean, true));
    [Fact] public void Game_still_downloading_means_wait() => Assert.Equal(HomeAction.WaitForDownload, HomeDecision.Decide(null, true, Current, Clean, true));
    [Fact] public void Missing_bepinex_means_install() => Assert.Equal(HomeAction.Install, HomeDecision.Decide(Game(bep: false), false, Current, Clean, true));
    [Fact] public void Missing_client_means_install() => Assert.Equal(HomeAction.Install, HomeDecision.Decide(Game(aether: null), false, new(false, true, true, ""), null, true));
    [Fact] public void Newer_client_means_update() => Assert.Equal(HomeAction.Update, HomeDecision.Decide(Game(), false, new(false, true, true, ""), Clean, true));
    [Fact] public void Damaged_files_mean_repair() => Assert.Equal(HomeAction.Repair, HomeDecision.Decide(Game(), false, Current, new(new[] { "a.dll" }, Array.Empty<string>()), true));
    [Fact] public void Proton_without_launch_option_means_finish_setup() => Assert.Equal(HomeAction.ConfigureProton, HomeDecision.Decide(Game(proton: true), false, Current, Clean, false));
    [Fact] public void Everything_in_place_means_launch() => Assert.Equal(HomeAction.Launch, HomeDecision.Decide(Game(), false, Current, Clean, true));
    [Fact] public void Feed_unreachable_still_allows_launch_of_an_installed_client() => Assert.Equal(HomeAction.Launch, HomeDecision.Decide(Game(), false, null, null, true));
    [Fact] public void Feed_unreachable_with_nothing_installed_is_blocked() => Assert.Equal(HomeAction.FeedUnavailable, HomeDecision.Decide(Game(aether: null), false, null, null, true));

    [Fact]
    public void Client_too_new_for_the_game_blocks_install_and_update()
    {
        Assert.Equal(HomeAction.Incompatible, HomeDecision.Decide(Game(aether: null), false, new(false, true, false, ""), null, true));
        Assert.Equal(HomeAction.Launch, HomeDecision.Decide(Game(), false, new(false, true, false, ""), Clean, true));
    }

    [Theory]
    [InlineData(HomeAction.LocateGame, "Locate Game")]
    [InlineData(HomeAction.Install, "Install")]
    [InlineData(HomeAction.Update, "Update")]
    [InlineData(HomeAction.Repair, "Repair")]
    [InlineData(HomeAction.Launch, "Launch")]
    [InlineData(HomeAction.ConfigureProton, "Finish Setup")]
    public void Each_action_has_a_button_label(HomeAction action, string label) => Assert.Equal(label, HomeDecision.Label(action));
}

public class SelfUpdaterTests
{
    [Fact]
    public void Apply_swaps_in_the_new_file_and_keeps_the_old_one_aside()
    {
        using var t = new TempDir();
        var exe = t.File("AetherLauncher"); var staged = t.File("stage", "AetherLauncher");
        File.WriteAllText(exe, "old"); Directory.CreateDirectory(Path.GetDirectoryName(staged)!); File.WriteAllText(staged, "new");
        SelfUpdater.Apply(staged, exe);
        Assert.Equal("new", File.ReadAllText(exe));
        Assert.Equal("old", File.ReadAllText(exe + ".old"));
    }

    [Fact]
    public void Failed_swap_restores_the_original()
    {
        using var t = new TempDir();
        var exe = t.File("AetherLauncher"); File.WriteAllText(exe, "old");
        Assert.ThrowsAny<IOException>(() => SelfUpdater.Apply(t.File("missing"), exe));
        Assert.Equal("old", File.ReadAllText(exe));
    }

    [Fact]
    public void Cleanup_removes_a_leftover_old_file()
    {
        using var t = new TempDir();
        var exe = t.File("AetherLauncher"); File.WriteAllText(exe, "x"); File.WriteAllText(exe + ".old", "y");
        SelfUpdater.CleanupOld(exe);
        Assert.False(File.Exists(exe + ".old"));
    }

    [Theory]
    [InlineData(true, "win-x64/AetherLauncher.exe")]
    [InlineData(false, "linux-x64/AetherLauncher")]
    public void Picks_the_file_for_this_platform(bool windows, string expected)
    {
        var release = new Aether.Shared.Models.ComponentRelease
        {
            Files =
            {
                new() { Path = "win-x64/AetherLauncher.exe" },
                new() { Path = "linux-x64/AetherLauncher" },
            }
        };
        Assert.Equal(expected, SelfUpdater.FileFor(release, windows)?.Path);
        Assert.Null(SelfUpdater.FileFor(new Aether.Shared.Models.ComponentRelease(), windows));
    }
}

public class LauncherLogTests
{
    [Fact]
    public void Lines_go_to_file_and_listeners_with_level_and_exception()
    {
        using var t = new TempDir();
        var log = new LauncherLog(t.File("logs", "launcher.log"));
        var seen = new List<string>();
        log.LineWritten += seen.Add;
        log.Info("hello");
        log.Error("bad", new InvalidOperationException("why"));
        var text = File.ReadAllText(t.File("logs", "launcher.log"));
        Assert.Contains("[INFO] hello", text);
        Assert.Contains("[ERROR] bad", text);
        Assert.Contains("InvalidOperationException: why", text);
        Assert.Equal(2, seen.Count);
        Assert.Equal(2, log.Recent.Count);
    }

    [Fact]
    public void An_unwritable_log_path_does_not_throw_and_still_notifies()
    {
        using var t = new TempDir();
        File.WriteAllText(t.File("blocker"), "x");
        var log = new LauncherLog(t.File("blocker", "launcher.log"));
        var seen = 0; log.LineWritten += _ => seen++;
        log.Info("still here");
        Assert.True(seen >= 1);
    }
}

public class LauncherWorkflowTests : IDisposable
{
    private readonly SteamFixture _f = new();
    private readonly HttpClient _http = new();
    private readonly string _game;
    private readonly string _feed;

    public LauncherWorkflowTests()
    {
        var root = _f.Temp.File("Steam");
        _f.Platform.IsWindows = true;
        _f.Platform.Home = _f.Temp.File("home");
        _f.Platform.Environment["APPDATA"] = _f.Temp.File("home", "AppData", "Roaming");
        _f.Platform.DefaultRoots.Add(root);
        _f.WriteLibraryFolders(root);
        _game = _f.AddGame(root, buildId: "500");
        _feed = WriteFeed("0.2.0", "one");
    }

    public void Dispose() { _http.Dispose(); _f.Dispose(); }

    private string WriteFeed(string version, string content, string minBuild = "")
    {
        var dir = _f.Temp.File("feed"); Directory.CreateDirectory(Path.Combine(dir, "files"));
        var file = Path.Combine(dir, "files", "Aether.Plugin.dll");
        File.WriteAllText(file, content);
        var manifest = $"{{ \"client\": {{ \"version\": \"{version}\", \"minGameBuild\": \"{minBuild}\", \"changelog\": \"notes {version}\", \"files\": [ {{ \"path\": \"Aether.Plugin.dll\", \"url\": \"files/Aether.Plugin.dll\", \"sha256\": \"{Aether.Shared.Hashing.Sha256File(file)}\", \"size\": {new FileInfo(file).Length} }} ] }} }}";
        var path = Path.Combine(dir, "manifest.json");
        File.WriteAllText(path, manifest);
        return path;
    }

    private Aether.Shared.Models.ReleaseFile BepSource(string bepName)
    {
        var zip = _f.Temp.File(bepName);
        if (!File.Exists(zip))
            using (var archive = System.IO.Compression.ZipFile.Open(zip, System.IO.Compression.ZipArchiveMode.Create))
                foreach (var name in new[] { "winhttp.dll", "BepInEx/core/BepInEx.dll" })
                    using (var w = new StreamWriter(archive.CreateEntry(name).Open())) w.Write(bepName);
        return new Aether.Shared.Models.ReleaseFile { Path = "bep.zip", Url = new Uri(zip).AbsoluteUri, Sha256 = Aether.Shared.Hashing.Sha256File(zip) };
    }

    private LauncherWorkflow Workflow(LauncherSettings? settings = null, string bepName = "bep.zip", Func<bool>? gameRunning = null)
    {
        var source = BepSource(bepName);
        return new LauncherWorkflow(_f.Platform, settings ?? new LauncherSettings(), new LauncherLog(_f.Temp.File("log.txt")), _http,
            launcherVersion: "0.1.0", bundledFeed: _feed, cacheDir: _f.Temp.File("cache"), bepInExSource: source, settingsPath: _f.Temp.File("launcher.json"), gameRunning: gameRunning ?? (() => false));
    }

    [Fact]
    public async Task Fresh_machine_goes_from_install_to_launch_and_remembers_the_game_folder()
    {
        var flow = Workflow();
        var first = await flow.RefreshAsync(default);
        Assert.Equal(HomeAction.Install, first.Action);
        Assert.Equal("notes 0.2.0", first.Status!.Changelog);

        await flow.InstallOrUpdateAsync(first, null, default);
        var second = await flow.RefreshAsync(default);

        Assert.Equal(HomeAction.Launch, second.Action);
        Assert.Equal("0.2.0", second.Install!.AetherVersion);
        Assert.True(second.Install.BepInExInstalled);
        Assert.True(second.Report!.Ok);
        Assert.Equal(Path.GetFullPath(_game), Path.GetFullPath(LauncherSettings.Load(_f.Temp.File("launcher.json")).GameDir!));
        var home = File.ReadAllText(Path.Combine(_game, "BepInEx", "plugins", "Aether", "home.txt"));
        Assert.EndsWith("Aether", home);
    }

    [Fact]
    public async Task A_launcher_that_pins_a_newer_BepInEx_offers_update_and_replaces_the_old_one()
    {
        var old = Workflow();
        await old.InstallOrUpdateAsync(await old.RefreshAsync(default), null, default);
        Assert.Equal("bep.zip", File.ReadAllText(Path.Combine(_game, "winhttp.dll")));

        var flow = Workflow(bepName: "bep-new.zip");
        var before = await flow.RefreshAsync(default);
        Assert.Equal(HomeAction.Update, before.Action);
        Assert.False(before.BepInExCurrent);

        await flow.InstallOrUpdateAsync(before, null, default);
        var after = await flow.RefreshAsync(default);

        Assert.Equal(HomeAction.Launch, after.Action);
        Assert.Equal("bep-new.zip", File.ReadAllText(Path.Combine(_game, "winhttp.dll")));
    }

    [Fact]
    public async Task Nothing_is_installed_repaired_or_removed_while_the_game_is_running()
    {
        var running = false;
        var flow = Workflow(gameRunning: () => running);
        await flow.InstallOrUpdateAsync(await flow.RefreshAsync(default), null, default);
        var plugin = Path.Combine(_game, "BepInEx", "plugins", "Aether", "Aether.Plugin.dll");
        var before = File.ReadAllText(plugin);
        WriteFeed("0.3.0", "two");

        running = true;
        var snapshot = await flow.RefreshAsync(default);

        Assert.True(snapshot.GameRunning);
        await Assert.ThrowsAsync<GameRunningException>(() => flow.InstallOrUpdateAsync(snapshot, null, default));
        await Assert.ThrowsAsync<GameRunningException>(() => flow.RepairAsync(snapshot, null, default));
        Assert.Throws<GameRunningException>(() => flow.UninstallClient(snapshot.Install!));
        Assert.Equal(before, File.ReadAllText(plugin));
    }

    [Fact]
    public async Task Saying_the_launch_option_is_set_unlocks_launch_when_the_launcher_cannot_see_it()
    {
        _f.Platform.IsWindows = false; // the game is a Windows build under Proton; Steam is running so nothing can be written
        var settings = new LauncherSettings();
        LauncherWorkflow Flow() => new(_f.Platform, settings, new LauncherLog(_f.Temp.File("log.txt")), _http, "0.1.0", _feed,
            cacheDir: _f.Temp.File("cache"), bepInExSource: BepSource("bep.zip"), settingsPath: _f.Temp.File("launcher.json"),
            proton: new ProtonSetup(() => true), gameRunning: () => false);
        var flow = Flow();
        await flow.InstallOrUpdateAsync(await flow.RefreshAsync(default), null, default);
        var stuck = await flow.RefreshAsync(default);
        Assert.Equal(HomeAction.ConfigureProton, stuck.Action);

        flow.ConfirmLaunchOption();

        Assert.Equal(HomeAction.Launch, (await flow.RefreshAsync(default)).Action);
        Assert.True(LauncherSettings.Load(_f.Temp.File("launcher.json")).LaunchOptionConfirmed);
    }

    private LauncherWorkflow WithDefaultFeed(string defaultFeed, LauncherSettings? settings = null)
        => new(_f.Platform, settings ?? new LauncherSettings(), new LauncherLog(_f.Temp.File("log.txt")), _http, "0.1.0", _feed,
            cacheDir: _f.Temp.File("cache"), bepInExSource: BepSource("bep.zip"), settingsPath: _f.Temp.File("launcher.json"),
            gameRunning: () => false, defaultFeed: defaultFeed);

    private string WriteOnlineFeed(string version)
    {
        var bundled = _feed;
        var online = Path.Combine(_f.Temp.File("online"), "manifest.json");
        Directory.CreateDirectory(Path.GetDirectoryName(online)!);
        File.WriteAllText(online, File.ReadAllText(bundled).Replace("0.2.0", version).Replace("files/Aether.Plugin.dll", new Uri(Path.Combine(_f.Temp.File("feed"), "files", "Aether.Plugin.dll")).AbsoluteUri));
        return online;
    }

    [Fact]
    public async Task With_no_feed_set_the_online_default_is_used_before_the_bundled_one()
    {
        var flow = WithDefaultFeed(WriteOnlineFeed("0.9.0"));
        var snapshot = await flow.RefreshAsync(default);
        Assert.Equal("0.9.0", snapshot.Manifest!.Client.Version);
        Assert.Null(snapshot.FeedError);
    }

    [Fact]
    public async Task When_the_online_default_cannot_be_reached_the_bundled_feed_still_works()
    {
        var flow = WithDefaultFeed(_f.Temp.File("nowhere", "manifest.json"));
        var snapshot = await flow.RefreshAsync(default);
        Assert.Equal("0.2.0", snapshot.Manifest!.Client.Version);
        Assert.Equal(HomeAction.Install, snapshot.Action);
    }

    [Fact]
    public async Task A_feed_the_user_typed_is_used_alone_and_its_failure_is_reported()
    {
        var flow = WithDefaultFeed(WriteOnlineFeed("0.9.0"), new LauncherSettings { FeedUrl = _f.Temp.File("typo", "manifest.json") });
        var snapshot = await flow.RefreshAsync(default);
        Assert.Null(snapshot.Manifest);
        Assert.NotNull(snapshot.FeedError);
    }

    private string WriteFeedWithLauncher(string launcherFiles)
    {
        var path = Path.Combine(_f.Temp.File("withlauncher"), "manifest.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var json = File.ReadAllText(WriteOnlineFeed("0.2.0"));
        File.WriteAllText(path, "{ \"launcher\": { \"version\": \"9.0.0\", \"files\": [" + launcherFiles + "] }," + json.TrimStart().Substring(1));
        return path;
    }

    [Fact]
    public async Task A_newer_launcher_with_nothing_to_download_is_not_offered()
    {
        var snapshot = await WithDefaultFeed(WriteFeedWithLauncher("")).RefreshAsync(default);
        Assert.Equal("9.0.0", snapshot.Manifest!.Launcher.Version);
        Assert.False(snapshot.Status!.LauncherUpdate);
    }

    [Fact]
    public async Task A_newer_launcher_with_a_download_for_this_platform_is_offered()
    {
        var files = "{ \"path\": \"win-x64/AetherLauncher.exe\", \"url\": \"https://example.invalid/a.exe\", \"sha256\": \"ab\", \"size\": 1 }, { \"path\": \"linux-x64/AetherLauncher\", \"url\": \"https://example.invalid/a\", \"sha256\": \"ab\", \"size\": 1 }";
        var snapshot = await WithDefaultFeed(WriteFeedWithLauncher(files)).RefreshAsync(default);
        Assert.True(snapshot.Status!.LauncherUpdate);
    }

    [Theory]
    [InlineData("someone/aether", "https://github.com/someone/aether/releases/latest/download/manifest.json")]
    [InlineData(" someone/aether ", "https://github.com/someone/aether/releases/latest/download/manifest.json")]
    [InlineData("", null)]
    [InlineData("not a repo", null)]
    [InlineData("a/b/c", null)]
    public void A_github_repository_name_becomes_its_latest_release_feed(string repo, string? expected)
        => Assert.Equal(expected, GitHubFeed.UrlFor(repo));

    [Fact]
    public async Task New_feed_version_offers_update_and_profiles_survive_it()
    {
        var flow = Workflow();
        await flow.InstallOrUpdateAsync(await flow.RefreshAsync(default), null, default);
        var profiles = flow.Profiles((await flow.RefreshAsync(default)).Install!);
        var mine = new Aether.Shared.Models.Profile { Name = "Mine" }; mine.Ui.Scale = 1.7f;
        profiles.Save(mine);

        WriteFeed("0.3.0", "two");
        var snap = await flow.RefreshAsync(default);
        Assert.Equal(HomeAction.Update, snap.Action);
        await flow.InstallOrUpdateAsync(snap, null, default);

        var after = await flow.RefreshAsync(default);
        Assert.Equal(HomeAction.Launch, after.Action);
        Assert.Equal("0.3.0", after.Install!.AetherVersion);
        Assert.Equal("two", File.ReadAllText(Path.Combine(_game, "BepInEx", "plugins", "Aether", "Aether.Plugin.dll")));
        Assert.Equal(1.7f, flow.Profiles(after.Install).Load("Mine").Ui.Scale);
    }

    [Fact]
    public async Task Deleted_client_file_is_reported_and_repaired()
    {
        var flow = Workflow();
        await flow.InstallOrUpdateAsync(await flow.RefreshAsync(default), null, default);
        File.Delete(Path.Combine(_game, "BepInEx", "plugins", "Aether", "Aether.Plugin.dll"));
        var broken = await flow.RefreshAsync(default);
        Assert.Equal(HomeAction.Repair, broken.Action);
        await flow.RepairAsync(broken, null, default);
        Assert.Equal(HomeAction.Launch, (await flow.RefreshAsync(default)).Action);
    }

    [Fact]
    public async Task Unreachable_feed_is_reported_but_an_installed_client_can_still_launch()
    {
        var flow = Workflow();
        await flow.InstallOrUpdateAsync(await flow.RefreshAsync(default), null, default);
        var offline = Workflow(new LauncherSettings { FeedUrl = _f.Temp.File("nope.json") });
        var snap = await offline.RefreshAsync(default);
        Assert.Equal(HomeAction.Launch, snap.Action);
        Assert.Contains("nope.json", snap.FeedError);
    }

    [Fact]
    public async Task Game_too_old_for_the_release_is_incompatible()
    {
        WriteFeed("0.2.0", "one", minBuild: "900");
        Assert.Equal(HomeAction.Incompatible, (await Workflow().RefreshAsync(default)).Action);
    }

    [Fact]
    public async Task Remembered_folder_that_no_longer_holds_the_game_falls_back_to_detection()
    {
        var snap = await Workflow(new LauncherSettings { GameDir = _f.Temp.File("gone") }).RefreshAsync(default);
        Assert.NotNull(snap.Install);
    }

    [Fact]
    public async Task Still_downloading_game_gives_wait_with_the_reason()
    {
        _f.AddGame(_f.Temp.File("Steam"), stateFlags: "1026", withExe: false);
        File.Delete(Path.Combine(_game, "Gorilla Tag.exe"));
        var snap = await Workflow().RefreshAsync(default);
        Assert.Equal(HomeAction.WaitForDownload, snap.Action);
        Assert.Contains("download", snap.GameMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Uninstall_removes_the_client_and_goes_back_to_install()
    {
        var flow = Workflow();
        await flow.InstallOrUpdateAsync(await flow.RefreshAsync(default), null, default);
        flow.UninstallClient((await flow.RefreshAsync(default)).Install!);
        Assert.Equal(HomeAction.Install, (await flow.RefreshAsync(default)).Action);
    }
}
