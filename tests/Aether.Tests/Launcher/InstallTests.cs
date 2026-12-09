using System.IO.Compression;
using System.Security.Cryptography;
using Aether.Launcher.Core;
using Aether.Launcher.Core.Installation;
using Aether.Launcher.Core.Steam;
using Aether.Launcher.Core.Updates;
using Aether.Shared.Models;

namespace Aether.Tests.Launcher;

public class InstallTestBase : IDisposable
{
    protected readonly TempDir T = new();
    protected readonly HttpClient Http = new();
    protected readonly string GameDir;
    protected GameInstall Install;

    protected InstallTestBase()
    {
        GameDir = T.File("lib", "steamapps", "common", "Gorilla Tag");
        Directory.CreateDirectory(GameDir);
        File.WriteAllText(Path.Combine(GameDir, "Gorilla Tag.exe"), "MZ");
        Install = new GameInstall(GameDir, "100", T.File("lib"), T.File("lib"), false, false, false, null);
    }

    public void Dispose() { Http.Dispose(); T.Dispose(); }

    protected static string Sha(byte[] b) => Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();

    /// <summary>Writes release files into a local feed folder and returns the release describing them.</summary>
    protected ComponentRelease Release(string version, params (string path, string content)[] files)
    {
        var rel = new ComponentRelease { Version = version };
        foreach (var (path, content) in files)
        {
            var src = T.File("feed", version, path.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(src)!);
            var bytes = System.Text.Encoding.UTF8.GetBytes(content);
            File.WriteAllBytes(src, bytes);
            rel.Files.Add(new ReleaseFile { Path = path, Url = new Uri(src).AbsoluteUri, Sha256 = Sha(bytes), Size = bytes.Length });
        }
        return rel;
    }

    protected ClientInstaller Client() => new(new Downloader(Http), T.File("cache"));
}

public class ClientInstallerTests : InstallTestBase
{
    [Fact]
    public async Task Install_places_files_and_version_and_verify_is_clean()
    {
        var rel = Release("0.2.0", ("Aether.Plugin.dll", "plugin"), ("sub/Aether.Client.dll", "client"));
        await Client().InstallAsync(Install, rel, null, default);

        Assert.Equal("plugin", File.ReadAllText(Path.Combine(Install.AetherDir, "Aether.Plugin.dll")));
        Assert.Equal("client", File.ReadAllText(Path.Combine(Install.AetherDir, "sub", "Aether.Client.dll")));
        Assert.Equal("0.2.0", File.ReadAllText(Path.Combine(Install.AetherDir, "version.txt")).Trim());
        var report = await Client().VerifyAsync(Install, rel);
        Assert.True(report.Ok);
    }

    [Fact]
    public async Task Verify_reports_missing_and_modified_files_and_repair_restores_them()
    {
        var rel = Release("0.2.0", ("a.dll", "aaa"), ("b.dll", "bbb"), ("c.dll", "ccc"));
        await Client().InstallAsync(Install, rel, null, default);
        File.Delete(Path.Combine(Install.AetherDir, "a.dll"));
        File.WriteAllText(Path.Combine(Install.AetherDir, "b.dll"), "tampered");

        var report = await Client().VerifyAsync(Install, rel);
        Assert.False(report.Ok);
        Assert.Equal(new[] { "a.dll" }, report.Missing);
        Assert.Equal(new[] { "b.dll" }, report.Modified);

        await Client().RepairAsync(Install, rel, null, default);
        Assert.True((await Client().VerifyAsync(Install, rel)).Ok);
        Assert.Equal("bbb", File.ReadAllText(Path.Combine(Install.AetherDir, "b.dll")));
    }

    [Fact]
    public async Task Update_removes_files_the_new_release_no_longer_ships_but_keeps_user_files()
    {
        await Client().InstallAsync(Install, Release("0.1.0", ("old.dll", "old"), ("keep.dll", "k1")), null, default);
        File.WriteAllText(Path.Combine(Install.AetherDir, "home.txt"), "user");
        await Client().InstallAsync(Install, Release("0.2.0", ("keep.dll", "k2")), null, default);

        Assert.False(File.Exists(Path.Combine(Install.AetherDir, "old.dll")));
        Assert.Equal("k2", File.ReadAllText(Path.Combine(Install.AetherDir, "keep.dll")));
        Assert.Equal("user", File.ReadAllText(Path.Combine(Install.AetherDir, "home.txt")));
    }

    [Fact]
    public async Task Locked_file_blocks_install_names_the_file_and_leaves_old_install_intact()
    {
        await Client().InstallAsync(Install, Release("0.1.0", ("a.dll", "a1"), ("b.dll", "b1")), null, default);
        var locked = Path.Combine(Install.AetherDir, "b.dll");
        using (new FileStream(locked, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var ex = await Assert.ThrowsAsync<InstallBlockedException>(() =>
                Client().InstallAsync(Install, Release("0.2.0", ("a.dll", "a2"), ("b.dll", "b2")), null, default));
            Assert.Equal(locked, ex.Path);
            Assert.Contains("b.dll", ex.Message);
        }
        Assert.Equal("a1", File.ReadAllText(Path.Combine(Install.AetherDir, "a.dll")));
        Assert.Equal("b1", File.ReadAllText(locked));
        Assert.Equal("0.1.0", File.ReadAllText(Path.Combine(Install.AetherDir, "version.txt")).Trim());
    }

    [Fact]
    public async Task A_failure_part_way_through_an_update_puts_every_file_back()
    {
        await Client().InstallAsync(Install, Release("0.1.0", ("a.dll", "a1"), ("b.dll", "b1")), null, default);
        // A folder where a new file must go: the pre-check cannot see it, the swap fails on it.
        Directory.CreateDirectory(Path.Combine(Install.AetherDir, "c.dll"));

        await Assert.ThrowsAsync<InstallBlockedException>(() =>
            Client().InstallAsync(Install, Release("0.2.0", ("a.dll", "a2"), ("b.dll", "b2"), ("c.dll", "c2")), null, default));

        Assert.Equal("a1", File.ReadAllText(Path.Combine(Install.AetherDir, "a.dll")));
        Assert.Equal("b1", File.ReadAllText(Path.Combine(Install.AetherDir, "b.dll")));
        Assert.Equal("0.1.0", File.ReadAllText(Path.Combine(Install.AetherDir, "version.txt")).Trim());
        Assert.DoesNotContain(Directory.GetFiles(Install.AetherDir), f => f.EndsWith(".new") || f.EndsWith(".old"));
    }

    [Fact]
    public async Task Bad_hash_in_release_aborts_before_touching_the_install()
    {
        await Client().InstallAsync(Install, Release("0.1.0", ("a.dll", "a1")), null, default);
        var bad = Release("0.2.0", ("a.dll", "a2"));
        bad.Files[0].Sha256 = new string('0', 64);
        await Assert.ThrowsAsync<HashMismatchException>(() => Client().InstallAsync(Install, bad, null, default));
        Assert.Equal("a1", File.ReadAllText(Path.Combine(Install.AetherDir, "a.dll")));
    }

    [Fact]
    public async Task Release_with_no_files_is_rejected()
        => await Assert.ThrowsAsync<InvalidOperationException>(() => Client().InstallAsync(Install, new ComponentRelease { Version = "1.0.0" }, null, default));

    [Fact]
    public async Task Uninstall_removes_the_aether_folder_only()
    {
        await Client().InstallAsync(Install, Release("0.1.0", ("a.dll", "a")), null, default);
        Directory.CreateDirectory(Path.Combine(Install.BepInExDir, "plugins", "Other"));
        Client().Uninstall(Install);
        Assert.False(Directory.Exists(Install.AetherDir));
        Assert.True(Directory.Exists(Path.Combine(Install.BepInExDir, "plugins", "Other")));
    }

    [Fact]
    public async Task Install_writes_home_pointer_for_the_game()
    {
        await Client().InstallAsync(Install, Release("0.1.0", ("a.dll", "a")), null, default, gameSideHome: @"Z:\home\u\.config\Aether");
        Assert.Equal(@"Z:\home\u\.config\Aether", File.ReadAllText(Path.Combine(Install.AetherDir, "home.txt")).Trim());
    }
}

public class BepInExInstallerTests : InstallTestBase
{
    private ReleaseFile Zip(params (string name, string content)[] entries)
    {
        var path = T.File("bep-" + Guid.NewGuid().ToString("N") + ".zip");
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
            foreach (var (name, content) in entries)
            {
                using var w = new StreamWriter(zip.CreateEntry(name).Open());
                w.Write(content);
            }
        var bytes = File.ReadAllBytes(path);
        return new ReleaseFile { Path = "BepInEx.zip", Url = new Uri(path).AbsoluteUri, Sha256 = Sha(bytes), Size = bytes.Length };
    }

    private BepInExInstaller Installer(ReleaseFile src) => new(new Downloader(Http), T.File("cache"), src);

    [Fact]
    public void Is_installed_needs_both_proxy_dll_and_core()
    {
        var i = Installer(Zip(("winhttp.dll", "x")));
        Assert.False(i.IsInstalled(Install));
        File.WriteAllText(Path.Combine(GameDir, "winhttp.dll"), "x");
        Assert.False(i.IsInstalled(Install));
        Directory.CreateDirectory(Path.Combine(GameDir, "BepInEx", "core"));
        File.WriteAllText(Path.Combine(GameDir, "BepInEx", "core", "BepInEx.dll"), "x");
        Assert.True(i.IsInstalled(Install));
    }

    [Fact]
    public async Task Install_extracts_archive_into_game_folder()
    {
        var i = Installer(Zip(("winhttp.dll", "proxy"), ("doorstop_config.ini", "[General]"), ("BepInEx/core/BepInEx.dll", "core")));
        await i.InstallAsync(Install, null, default);
        Assert.True(i.IsInstalled(Install));
        Assert.Equal("[General]", File.ReadAllText(Path.Combine(GameDir, "doorstop_config.ini")));
        Assert.True(Directory.Exists(Path.Combine(GameDir, "BepInEx", "plugins")));
    }

    [Fact]
    public async Task Existing_bepinex_config_is_not_overwritten()
    {
        Directory.CreateDirectory(Path.Combine(GameDir, "BepInEx", "config"));
        File.WriteAllText(Path.Combine(GameDir, "BepInEx", "config", "BepInEx.cfg"), "mine");
        await Installer(Zip(("winhttp.dll", "p"), ("BepInEx/core/BepInEx.dll", "c"), ("BepInEx/config/BepInEx.cfg", "theirs"))).InstallAsync(Install, null, default);
        Assert.Equal("mine", File.ReadAllText(Path.Combine(GameDir, "BepInEx", "config", "BepInEx.cfg")));
    }

    [Fact]
    public async Task Archive_entry_escaping_the_game_folder_is_refused()
    {
        var i = Installer(Zip(("../../evil.dll", "x"), ("winhttp.dll", "p")));
        await Assert.ThrowsAsync<InvalidDataException>(() => i.InstallAsync(Install, null, default));
        Assert.False(File.Exists(T.File("lib", "steamapps", "evil.dll")));
    }

    [Fact]
    public async Task Tampered_archive_is_refused()
    {
        var src = Zip(("winhttp.dll", "p")); src.Sha256 = new string('1', 64);
        await Assert.ThrowsAsync<HashMismatchException>(() => Installer(src).InstallAsync(Install, null, default));
        Assert.False(File.Exists(Path.Combine(GameDir, "winhttp.dll")));
    }

    [Fact]
    public void Default_source_is_the_pinned_official_release()
    {
        Assert.Equal("https://github.com/BepInEx/BepInEx/releases/download/v5.4.23.6/BepInEx_win_x64_5.4.23.6.zip", BepInExInstaller.OfficialRelease.Url);
        Assert.Equal("6c57a714a892efb4e9e1fef63d608a3391f30ec984031c465404e4ee381a0755", BepInExInstaller.OfficialRelease.Sha256);
        Assert.Equal(642076, BepInExInstaller.OfficialRelease.Size);
        Assert.Equal("5.4.23.6", BepInExInstaller.PinnedVersion);
    }

    [Fact]
    public async Task Is_current_only_for_the_release_this_launcher_pins()
    {
        var old = Installer(Zip(("winhttp.dll", "old"), ("BepInEx/core/BepInEx.dll", "old")));
        Assert.False(old.IsCurrent(Install));
        await old.InstallAsync(Install, null, default);
        Assert.True(old.IsCurrent(Install));

        var newer = Installer(Zip(("winhttp.dll", "new"), ("BepInEx/core/BepInEx.dll", "new")));
        Assert.False(newer.IsCurrent(Install));
        await newer.InstallAsync(Install, null, default);
        Assert.True(newer.IsCurrent(Install));
        Assert.Equal("new", File.ReadAllText(Path.Combine(GameDir, "winhttp.dll")));
    }

    [Fact]
    public void A_BepInEx_someone_else_installed_is_not_current()
    {
        var i = Installer(Zip(("winhttp.dll", "x")));
        File.WriteAllText(Path.Combine(GameDir, "winhttp.dll"), "x");
        Directory.CreateDirectory(Path.Combine(GameDir, "BepInEx", "core"));
        File.WriteAllText(Path.Combine(GameDir, "BepInEx", "core", "BepInEx.dll"), "x");
        Assert.True(i.IsInstalled(Install));
        Assert.False(i.IsCurrent(Install));
    }
}

public class VdfEditorTests
{
    private static readonly string[] AppPath = { "UserLocalConfigStore", "Software", "Valve", "Steam", "apps", "1533390" };
    private const string Base = "\"UserLocalConfigStore\"\n{\n\t\"Software\"\n\t{\n\t\t\"Valve\"\n\t\t{\n\t\t\t\"Steam\"\n\t\t\t{\n\t\t\t\t\"apps\"\n\t\t\t\t{\n\t\t\t\t\t\"730\"\n\t\t\t\t\t{\n\t\t\t\t\t\t\"LaunchOptions\"\t\t\"-novid\"\n\t\t\t\t\t}\nAPP\t\t\t\t}\n\t\t\t}\n\t\t}\n\t}\n\t\"friends\"\n\t{\n\t\t\"x\"\t\t\"y \\\"q\\\"\"\n\t}\n}\n";

    [Fact]
    public void Get_reads_nested_value_or_null()
    {
        var text = Base.Replace("APP", "\t\t\t\t\t\"1533390\"\n\t\t\t\t\t{\n\t\t\t\t\t\t\"LaunchOptions\"\t\t\"abc\"\n\t\t\t\t\t}\n");
        Assert.Equal("abc", VdfEditor.Get(text, AppPath, "LaunchOptions"));
        Assert.Null(VdfEditor.Get(Base.Replace("APP", ""), AppPath, "LaunchOptions"));
    }

    [Fact]
    public void Set_replaces_existing_value_and_leaves_the_rest_byte_identical()
    {
        var text = Base.Replace("APP", "\t\t\t\t\t\"1533390\"\n\t\t\t\t\t{\n\t\t\t\t\t\t\"LaunchOptions\"\t\t\"abc\"\n\t\t\t\t\t}\n");
        var edited = VdfEditor.Set(text, AppPath, "LaunchOptions", "new \"v\"");
        Assert.Equal("new \"v\"", VdfEditor.Get(edited, AppPath, "LaunchOptions"));
        Assert.Equal(text.Replace("\"abc\"", "\"new \\\"v\\\"\""), edited);
    }

    [Fact]
    public void Set_inserts_key_into_existing_block()
    {
        var text = Base.Replace("APP", "\t\t\t\t\t\"1533390\"\n\t\t\t\t\t{\n\t\t\t\t\t\t\"cloud\"\t\t\"1\"\n\t\t\t\t\t}\n");
        var edited = VdfEditor.Set(text, AppPath, "LaunchOptions", "zzz");
        Assert.Equal("zzz", VdfEditor.Get(edited, AppPath, "LaunchOptions"));
        Assert.Equal("1", VdfEditor.Get(edited, AppPath, "cloud"));
        Assert.Equal("-novid", VdfEditor.Get(edited, new[] { "UserLocalConfigStore", "Software", "Valve", "Steam", "apps", "730" }, "LaunchOptions"));
    }

    [Fact]
    public void Set_creates_missing_app_block()
    {
        var edited = VdfEditor.Set(Base.Replace("APP", ""), AppPath, "LaunchOptions", "zzz");
        Assert.Equal("zzz", VdfEditor.Get(edited, AppPath, "LaunchOptions"));
        Assert.Equal("y \"q\"", VdfEditor.Get(edited, new[] { "UserLocalConfigStore", "friends" }, "x"));
    }

    [Fact]
    public void Set_throws_when_the_parent_path_does_not_exist()
        => Assert.Throws<FormatException>(() => VdfEditor.Set("\"Other\"\n{\n}\n", AppPath, "LaunchOptions", "z"));
}

public class ProtonSetupTests : IDisposable
{
    private readonly TempDir _t = new();
    public void Dispose() => _t.Dispose();

    private GameInstall Proton(bool proton = true) => new(_t.File("game"), "1", _t.File("steam"), _t.File("steam"), proton, false, false, null);

    private string Config(string id, string? options)
    {
        var dir = _t.File("steam", "userdata", id, "config"); Directory.CreateDirectory(dir);
        var app = options == null ? "" : $"\"1533390\" {{ \"LaunchOptions\" \"{options.Replace("\"", "\\\"")}\" }}";
        var file = Path.Combine(dir, "localconfig.vdf");
        File.WriteAllText(file, "\"UserLocalConfigStore\" { \"Software\" { \"Valve\" { \"Steam\" { \"apps\" { " + app + " } } } } }");
        return file;
    }

    [Fact]
    public void One_account_with_the_option_is_enough()
    {
        Config("111", "WINEDLLOVERRIDES=\"winhttp=n,b\" %command%");
        Config("222", null); // a second Steam account that never played the game
        Assert.True(new ProtonSetup(() => false).IsConfigured(Proton()));
    }

    [Fact]
    public void The_first_backup_of_steams_config_is_never_replaced_by_a_later_one()
    {
        var file = Config("111", null);
        var pristine = File.ReadAllText(file);
        var setup = new ProtonSetup(() => false);
        Assert.True(setup.TryApply(Proton()));
        File.AppendAllText(file, "\n// steam wrote something else here");
        Assert.True(setup.TryApply(Proton()));
        Assert.Equal(pristine, File.ReadAllText(file + ".aether-backup"));
    }

    [Fact]
    public void A_process_counts_as_the_game_only_when_it_runs_the_game_exe()
    {
        Assert.True(GameProcess.CommandLineIsGame("Z:\\steam\\steamapps\\common\\Gorilla Tag\\Gorilla Tag.exe\0-vrmode\0"));
        Assert.True(GameProcess.CommandLineIsGame("/usr/bin/wine\0/home/u/steamapps/common/Gorilla Tag/Gorilla Tag.exe\0"));
        Assert.False(GameProcess.CommandLineIsGame("dotnet\0AetherLauncher.dll\0--game\0/home/u/steamapps/common/Gorilla Tag\0"));
        Assert.False(GameProcess.CommandLineIsGame("/games/Gorilla Tag/UnityCrashHandler64.exe\0"));
        Assert.False(GameProcess.CommandLineIsGame(""));
    }

    [Theory]
    [InlineData(null, "WINEDLLOVERRIDES=\"winhttp=n,b\" %command%")]
    [InlineData("", "WINEDLLOVERRIDES=\"winhttp=n,b\" %command%")]
    [InlineData("-windowed", "WINEDLLOVERRIDES=\"winhttp=n,b\" %command% -windowed")]
    [InlineData("gamemoderun %command% -x", "WINEDLLOVERRIDES=\"winhttp=n,b\" gamemoderun %command% -x")]
    [InlineData("WINEDLLOVERRIDES=\"winhttp=n,b\" %command%", "WINEDLLOVERRIDES=\"winhttp=n,b\" %command%")]
    public void Merge_keeps_the_users_own_options(string? existing, string expected)
        => Assert.Equal(expected, ProtonSetup.Merge(existing));

    [Fact]
    public void Windows_install_is_always_configured_and_never_edited()
    {
        var file = Config("1", null); var before = File.ReadAllText(file);
        var p = new ProtonSetup(() => false);
        Assert.True(p.IsConfigured(Proton(false)));
        Assert.True(p.TryApply(Proton(false)));
        Assert.Equal(before, File.ReadAllText(file));
    }

    [Fact]
    public void Apply_edits_every_user_config_and_backs_each_up()
    {
        var a = Config("111", null); var b = Config("222", "-windowed");
        var p = new ProtonSetup(() => false);
        Assert.False(p.IsConfigured(Proton()));
        Assert.True(p.TryApply(Proton()));
        Assert.True(p.IsConfigured(Proton()));
        Assert.Contains("winhttp=n,b", File.ReadAllText(a));
        Assert.Contains("-windowed", File.ReadAllText(b));
        Assert.True(File.Exists(a + ".aether-backup"));
    }

    [Fact]
    public void Apply_refuses_while_steam_is_running_and_changes_nothing()
    {
        var a = Config("111", null); var before = File.ReadAllText(a);
        Assert.False(new ProtonSetup(() => true).TryApply(Proton()));
        Assert.Equal(before, File.ReadAllText(a));
    }

    [Fact]
    public void No_user_configs_means_not_configured_and_apply_fails()
    {
        var p = new ProtonSetup(() => false);
        Assert.False(p.IsConfigured(Proton()));
        Assert.False(p.TryApply(Proton()));
    }
}

public class ProtonPrefixTests : IDisposable
{
    private readonly TempDir _t = new();
    public void Dispose() => _t.Dispose();

    private const string Header = "WINE REGISTRY Version 2\n;; All keys relative to \\\\User\\\\S-1-5-21\n\n#arch=win64\n\n";
    private const string Section = "[Software\\\\Wine\\\\DllOverrides] 1796320452\n#time=1dd834f4debcfae\n\"api-ms-win-crt-heap-l1-1-0\"=\"native,builtin\"\n\n";

    private GameInstall Install(bool proton = true) => new(_t.File("lib", "steamapps", "common", "Gorilla Tag"), "1", _t.File("steam"), _t.File("lib"), proton, false, false, null);

    private string Prefix(string userReg)
    {
        var pfx = _t.File("lib", "steamapps", "compatdata", "1533390", "pfx"); Directory.CreateDirectory(pfx);
        var file = Path.Combine(pfx, "user.reg"); File.WriteAllText(file, userReg); return file;
    }

    [Fact]
    public void Adds_winhttp_to_the_existing_overrides_and_keeps_the_others()
    {
        var result = ProtonSetup.AddWinhttpOverride(Header + Section);
        Assert.Contains("\"winhttp\"=\"native,builtin\"", result);
        Assert.Contains("\"api-ms-win-crt-heap-l1-1-0\"=\"native,builtin\"", result);
        Assert.Equal(1, result.Split("[Software\\\\Wine\\\\DllOverrides]").Length - 1);
    }

    [Fact]
    public void Leaves_a_native_winhttp_override_alone()
    {
        var text = Header + Section.Replace("#time=1dd834f4debcfae\n", "#time=1dd834f4debcfae\n\"winhttp\"=\"native,builtin\"\n");
        Assert.Equal(text, ProtonSetup.AddWinhttpOverride(text));
    }

    [Fact]
    public void Replaces_a_builtin_winhttp_override()
    {
        var text = Header + Section.Replace("#time=1dd834f4debcfae\n", "#time=1dd834f4debcfae\n\"winhttp\"=\"builtin\"\n");
        var result = ProtonSetup.AddWinhttpOverride(text);
        Assert.Contains("\"winhttp\"=\"native,builtin\"", result);
        Assert.DoesNotContain("\"winhttp\"=\"builtin\"", result);
    }

    [Fact]
    public void Creates_the_overrides_section_when_there_is_none()
    {
        var result = ProtonSetup.AddWinhttpOverride(Header);
        Assert.Contains("[Software\\\\Wine\\\\DllOverrides]", result);
        Assert.Contains("\"winhttp\"=\"native,builtin\"", result);
        Assert.StartsWith(Header, result);
    }

    [Fact]
    public void Apply_writes_the_prefix_and_backs_it_up_once()
    {
        var file = Prefix(Header + Section);
        var setup = new ProtonSetup(() => true);
        Assert.False(setup.PrefixConfigured(Install()));
        Assert.True(setup.TryApplyPrefix(Install()));
        Assert.True(setup.PrefixConfigured(Install()));
        Assert.Equal(Header + Section, File.ReadAllText(file + ".aether-backup"));
    }

    [Fact]
    public void A_prefix_that_does_not_exist_yet_is_reported_not_created()
    {
        var setup = new ProtonSetup(() => false);
        Assert.False(setup.TryApplyPrefix(Install()));
        Assert.NotNull(setup.LastError);
        Assert.False(Directory.Exists(_t.File("lib", "steamapps", "compatdata")));
    }

    [Fact]
    public void Windows_has_nothing_to_set_in_a_prefix()
    {
        var setup = new ProtonSetup(() => false);
        Assert.True(setup.PrefixConfigured(Install(proton: false)));
        Assert.True(setup.TryApplyPrefix(Install(proton: false)));
    }
}

public class LaunchAndSettingsTests
{
    [Fact]
    public void Windows_launch_opens_the_steam_url_through_the_shell()
    {
        var c = GameLauncher.Command(isWindows: true, isFlatpak: false);
        Assert.Equal("steam://rungameid/1533390", c.FileName);
        Assert.True(c.UseShellExecute);
    }

    [Fact]
    public void Flatpak_launch_goes_through_flatpak_run()
    {
        var c = GameLauncher.Command(false, true);
        Assert.Equal("flatpak", c.FileName);
        Assert.Equal(new[] { "run", "com.valvesoftware.Steam", "steam://rungameid/1533390" }, c.Arguments);
    }

    [Fact]
    public void Native_linux_launch_uses_xdg_open()
    {
        var c = GameLauncher.Command(false, false);
        Assert.Equal("xdg-open", c.FileName);
        Assert.Equal(new[] { "steam://rungameid/1533390" }, c.Arguments);
    }

    [Fact]
    public void Settings_round_trip_and_missing_file_gives_defaults()
    {
        using var t = new TempDir(); var file = t.File("cfg", "launcher.json");
        var fresh = LauncherSettings.Load(file);
        Assert.Null(fresh.GameDir); Assert.True(fresh.AutoUpdate);
        fresh.GameDir = "/x/Gorilla Tag"; fresh.FeedUrl = "http://f/m.json"; fresh.CloseOnLaunch = true;
        fresh.Save(file);
        var back = LauncherSettings.Load(file);
        Assert.Equal("/x/Gorilla Tag", back.GameDir); Assert.Equal("http://f/m.json", back.FeedUrl); Assert.True(back.CloseOnLaunch);
    }

    [Fact]
    public void Corrupt_settings_file_is_set_aside_and_defaults_returned()
    {
        using var t = new TempDir(); var file = t.File("launcher.json");
        File.WriteAllText(file, "{{{");
        var s = LauncherSettings.Load(file);
        Assert.Null(s.GameDir);
        Assert.True(File.Exists(file + ".corrupt"));
    }

    [Theory]
    [InlineData(true, false, @"C:\Users\u\AppData\Roaming\Aether", @"C:\Users\u\AppData\Roaming\Aether")]
    [InlineData(false, false, "/home/u/.config/Aether", @"Z:\home\u\.config\Aether")]
    public void Game_side_home_is_the_host_path_as_the_game_sees_it(bool windows, bool flatpak, string host, string expected)
        => Assert.Equal(expected, ClientHome.GameSidePath(host, windows));

    [Fact]
    public void Flatpak_steam_gets_a_home_inside_its_sandbox()
    {
        var p = new FakePlatform { Home = "/home/u" };
        var flat = new GameInstall("/g", "1", "/s", "/s", true, true, false, null);
        var native = new GameInstall("/g", "1", "/s", "/s", true, false, false, null);
        Assert.Equal("/home/u/.var/app/com.valvesoftware.Steam/config/Aether", ClientHome.HostPath(p, flat));
        Assert.Equal("/home/u/.config/Aether", ClientHome.HostPath(p, native));
    }
}
