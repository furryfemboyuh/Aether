using Aether.Shared;
using Aether.Shared.Models;
using Newtonsoft.Json.Linq;

namespace Aether.Tests.Shared;

public class SemVerTests
{
    private static SemVer V(string s) { Assert.True(SemVer.TryParse(s, out var v)); return v; }

    [Fact] public void Minor_ten_is_greater_than_minor_nine() => Assert.True(V("0.9.0") < V("0.10.0"));
    [Fact] public void Prerelease_sorts_before_release() => Assert.True(V("1.0.0-beta") < V("1.0.0"));
    [Fact] public void Equal_versions_compare_equal() => Assert.Equal(0, V("1.2.3").CompareTo(V("1.2.3")));
    [Fact] public void Leading_v_is_accepted() => Assert.Equal(V("1.2.3"), V("v1.2.3"));
    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("1.2")]
    [InlineData("1.-2.3")]
    public void Garbage_does_not_parse(string s) => Assert.False(SemVer.TryParse(s, out _));
}

public class HashingTests
{
    [Fact]
    public void Sha256_of_abc_matches_known_value()
    {
        using var t = new TempDir();
        var f = t.File("abc.txt");
        File.WriteAllText(f, "abc");
        Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", Hashing.Sha256File(f));
    }
}

[Collection("env")]
public class PlatformPathsTests
{
    [Fact]
    public void Aether_home_env_overrides_config_root()
    {
        using var t = new TempDir();
        var old = Environment.GetEnvironmentVariable("AETHER_HOME");
        try
        {
            Environment.SetEnvironmentVariable("AETHER_HOME", t.Path);
            Assert.Equal(t.Path, PlatformPaths.ConfigRoot);
            Assert.Equal(Path.Combine(t.Path, "profiles"), PlatformPaths.ProfilesDir);
            Assert.Equal(Path.Combine(t.Path, "backups"), PlatformPaths.BackupsDir);
            Assert.Equal(Path.Combine(t.Path, "logs"), PlatformPaths.LogsDir);
            Assert.Equal(Path.Combine(t.Path, "cache"), PlatformPaths.CacheDir);
        }
        finally { Environment.SetEnvironmentVariable("AETHER_HOME", old); }
    }

    [Fact]
    public void Windows_layout_uses_appdata()
        => Assert.Equal(@"C:\Users\x\AppData\Roaming" + Path.DirectorySeparatorChar + "Aether",
            PlatformPaths.Resolve(isWindows: true, env: k => k == "APPDATA" ? @"C:\Users\x\AppData\Roaming" : null, home: @"C:\Users\x"));

    [Fact]
    public void Linux_layout_uses_xdg_config_home_then_dot_config()
    {
        Assert.Equal(Path.Combine("/x/cfg", "Aether"), PlatformPaths.Resolve(false, k => k == "XDG_CONFIG_HOME" ? "/x/cfg" : null, "/home/u"));
        Assert.Equal(Path.Combine("/home/u", ".config", "Aether"), PlatformPaths.Resolve(false, _ => null, "/home/u"));
    }
}

public class ModelJsonTests
{
    [Fact]
    public void Manifest_round_trips()
    {
        var m = new UpdateManifest
        {
            Client = new ComponentRelease
            {
                Version = "0.2.0", MinGameBuild = "100", Changelog = "- hi",
                Files = { new ReleaseFile { Path = "Aether.Client.dll", Url = "http://x/a", Sha256 = "ab", Size = 5 } }
            }
        };
        var back = AetherJson.Deserialize<UpdateManifest>(AetherJson.Serialize(m));
        Assert.Equal("0.2.0", back.Client.Version);
        Assert.Equal("100", back.Client.MinGameBuild);
        Assert.Equal(5, back.Client.Files[0].Size);
        Assert.Equal("Aether.Client.dll", back.Client.Files[0].Path);
        Assert.NotNull(back.Launcher);
    }

    [Fact]
    public void Profile_round_trips_with_settings()
    {
        var p = new Profile { Name = "Mine" };
        p.Ui.AccentHex = "#112233";
        p.Modules["FPS"] = new ModuleState { Enabled = true, Favorite = true, Keybind = "F", Settings = { ["Size"] = new JValue(1.5f) } };
        var back = AetherJson.Deserialize<Profile>(AetherJson.Serialize(p));
        Assert.Equal("Mine", back.Name);
        Assert.Equal("#112233", back.Ui.AccentHex);
        Assert.True(back.Modules["FPS"].Enabled);
        Assert.True(back.Modules["FPS"].Favorite);
        Assert.Equal(1.5f, back.Modules["FPS"].Settings["Size"].Value<float>());
    }

    [Fact]
    public void Deserialize_of_invalid_json_throws_with_message()
        => Assert.ThrowsAny<Newtonsoft.Json.JsonException>(() => AetherJson.Deserialize<Profile>("{ not json"));
}
