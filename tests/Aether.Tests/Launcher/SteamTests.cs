using Aether.Launcher.Core.Steam;

namespace Aether.Tests.Launcher;

public class VdfParserTests
{
    [Fact]
    public void Parses_nested_blocks_and_values()
    {
        var root = VdfParser.Parse("\"a\"\n{\n\t\"k\"\t\"v\"\n\t\"b\"\n\t{\n\t\t\"x\"\t\"1\"\n\t}\n}\n");
        Assert.Equal("v", root["a"]!["k"]!.Value);
        Assert.Equal("1", root["a"]!["b"]!["x"]!.Value);
        Assert.Null(root["a"]!["missing"]);
    }

    [Fact]
    public void Unescapes_backslashes_and_quotes()
    {
        var root = VdfParser.Parse("\"r\" { \"path\" \"D:\\\\Games\\\\Steam \\\"Lib\\\"\" }");
        Assert.Equal("D:\\Games\\Steam \"Lib\"", root["r"]!["path"]!.Value);
    }

    [Fact]
    public void Skips_line_comments()
    {
        var root = VdfParser.Parse("// header\n\"r\"\n{\n\t// note\n\t\"k\" \"v\"\n}");
        Assert.Equal("v", root["r"]!["k"]!.Value);
    }

    [Fact]
    public void Keys_are_case_insensitive()
        => Assert.Equal("v", VdfParser.Parse("\"R\" { \"Key\" \"v\" }")["r"]!["key"]!.Value);

    [Theory]
    [InlineData("\"r\" { \"k\" \"v\"")]
    [InlineData("\"r\" \"unterminated")]
    [InlineData("\"r\" { \"k\" }")]
    public void Malformed_input_throws_format_exception(string text)
        => Assert.Throws<FormatException>(() => VdfParser.Parse(text));
}

public class SteamLocatorTests : IDisposable
{
    private readonly SteamFixture _f = new();
    public void Dispose() => _f.Dispose();

    [Fact]
    public void Windows_registry_root_with_game_in_default_library()
    {
        var root = _f.Temp.File("Steam");
        _f.Platform.IsWindows = true;
        _f.Platform.Registry[@"HKEY_CURRENT_USER\Software\Valve\Steam|SteamPath"] = root.Replace('\\', '/');
        _f.WriteLibraryFolders(root);
        var game = _f.AddGame(root);

        var found = new SteamLocator(_f.Platform).FindGorillaTag();

        Assert.NotNull(found);
        Assert.Equal(Path.GetFullPath(game), Path.GetFullPath(found!.GameDir));
        Assert.Equal("26956765", found.BuildId);
        Assert.False(found.IsProton);
        Assert.False(found.BepInExInstalled);
        Assert.Null(found.AetherVersion);
    }

    [Fact]
    public void Windows_hklm_install_path_is_used_when_hkcu_is_absent()
    {
        var root = _f.Temp.File("Steam");
        _f.Platform.IsWindows = true;
        _f.Platform.Registry[@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam|InstallPath"] = root;
        _f.WriteLibraryFolders(root); _f.AddGame(root);
        Assert.NotNull(new SteamLocator(_f.Platform).FindGorillaTag());
    }

    [Fact]
    public void Game_in_second_library_is_found()
    {
        var root = _f.Temp.File("Steam"); var lib2 = _f.Temp.File("mnt", "games", "SteamLibrary");
        _f.Platform.DefaultRoots.Add(root);
        _f.WriteLibraryFolders(root, lib2);
        var game = _f.AddGame(lib2);

        var found = new SteamLocator(_f.Platform).FindGorillaTag();

        Assert.Equal(Path.GetFullPath(game), Path.GetFullPath(found!.GameDir));
        Assert.Equal(Path.GetFullPath(lib2), Path.GetFullPath(found.LibraryDir));
        Assert.Equal(Path.GetFullPath(root), Path.GetFullPath(found.SteamRoot));
    }

    [Fact]
    public void Flatpak_root_is_searched_on_linux_and_game_is_proton()
    {
        _f.Platform.Home = _f.Temp.Path;
        var root = _f.Temp.File(".var", "app", "com.valvesoftware.Steam", ".local", "share", "Steam");
        _f.WriteLibraryFolders(root); _f.AddGame(root);

        var found = new SteamLocator(new FlatpakOnly(_f.Platform)).FindGorillaTag();

        Assert.NotNull(found);
        Assert.True(found!.IsProton);
        Assert.True(found.IsFlatpak);
    }

    [Fact]
    public void Not_installed_returns_null()
    {
        var root = _f.Temp.File("Steam");
        _f.Platform.DefaultRoots.Add(root);
        _f.WriteLibraryFolders(root);
        Assert.Null(new SteamLocator(_f.Platform).FindGorillaTag());
    }

    [Fact]
    public void No_steam_at_all_returns_null()
        => Assert.Null(new SteamLocator(_f.Platform).FindGorillaTag());

    [Theory]
    [InlineData("1026")]
    [InlineData("2")]
    public void Partially_downloaded_game_throws_not_ready(string flags)
    {
        var root = _f.Temp.File("Steam");
        _f.Platform.DefaultRoots.Add(root);
        _f.WriteLibraryFolders(root); _f.AddGame(root, stateFlags: flags, withExe: false);
        var ex = Assert.Throws<GameNotReadyException>(() => new SteamLocator(_f.Platform).FindGorillaTag());
        Assert.Contains("download", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Corrupt_library_file_in_one_root_does_not_hide_game_in_another()
    {
        var bad = _f.Temp.File("Bad"); var good = _f.Temp.File("Good");
        Directory.CreateDirectory(Path.Combine(bad, "steamapps"));
        File.WriteAllText(Path.Combine(bad, "steamapps", "libraryfolders.vdf"), "\"x\" {");
        _f.Platform.DefaultRoots.Add(bad); _f.Platform.DefaultRoots.Add(good);
        _f.WriteLibraryFolders(good); _f.AddGame(good);
        Assert.NotNull(new SteamLocator(_f.Platform).FindGorillaTag());
    }

    [Fact]
    public void Inspect_accepts_a_manual_folder_and_reads_build_from_sibling_manifest()
    {
        var root = _f.Temp.File("Steam");
        _f.WriteLibraryFolders(root);
        var game = _f.AddGame(root, buildId: "42");
        var found = new SteamLocator(_f.Platform).Inspect(game);
        Assert.Equal("42", found!.BuildId);
    }

    [Fact]
    public void Inspect_of_folder_without_exe_returns_null()
        => Assert.Null(new SteamLocator(_f.Platform).Inspect(_f.Temp.Path));

    [Fact]
    public void Inspect_of_standalone_copy_has_unknown_build()
    {
        var dir = _f.Temp.File("Loose"); Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "Gorilla Tag.exe"), "MZ");
        Assert.Equal("", new SteamLocator(_f.Platform).Inspect(dir)!.BuildId);
    }

    [Fact]
    public void Inspect_reports_bepinex_and_aether_version()
    {
        var root = _f.Temp.File("Steam"); _f.WriteLibraryFolders(root);
        var game = _f.AddGame(root);
        File.WriteAllText(Path.Combine(game, "winhttp.dll"), "x");
        Directory.CreateDirectory(Path.Combine(game, "BepInEx", "core"));
        File.WriteAllText(Path.Combine(game, "BepInEx", "core", "BepInEx.dll"), "x");
        Directory.CreateDirectory(Path.Combine(game, "BepInEx", "plugins", "Aether"));
        File.WriteAllText(Path.Combine(game, "BepInEx", "plugins", "Aether", "version.txt"), "0.3.1\n");

        var found = new SteamLocator(_f.Platform).Inspect(game)!;

        Assert.True(found.BepInExInstalled);
        Assert.Equal("0.3.1", found.AetherVersion);
    }

    /// <summary>Uses the real Linux root list (relative to the fake home) instead of DefaultRoots.</summary>
    private sealed class FlatpakOnly : IPlatform
    {
        private readonly FakePlatform _p;
        public FlatpakOnly(FakePlatform p) => _p = p;
        public bool IsWindows => false;
        public string Home => _p.Home;
        public string? Env(string name) => null;
        public string? RegistryString(string key, string value) => null;
        public IEnumerable<string> WellKnownSteamRoots() => RealPlatform.LinuxRoots(Home);
    }
}
