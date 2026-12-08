using Aether.Shared.Models;
using Aether.Shared.Profiles;

namespace Aether.Tests.Shared;

public class ProfileStoreTests : IDisposable
{
    private readonly TempDir _t = new();
    private readonly ProfileStore _store;
    private int _tick;

    public ProfileStoreTests()
    {
        // A fake clock one second apart so every backup gets a distinct timestamp.
        var start = new DateTime(2026, 1, 1, 12, 0, 0);
        _store = new ProfileStore(_t.File("profiles"), _t.File("backups"), () => start.AddSeconds(_tick++));
    }

    public void Dispose() => _t.Dispose();

    private string[] Backups(string name) => Directory.Exists(_t.File("backups", name)) ? Directory.GetFiles(_t.File("backups", name)) : Array.Empty<string>();

    [Fact]
    public void First_list_creates_default_profile()
    {
        Assert.Equal(new[] { "Default" }, _store.List());
        Assert.Equal("Default", _store.ActiveName);
    }

    [Fact]
    public void Save_then_load_round_trips()
    {
        var p = new Profile { Name = "Comp" }; p.Ui.Scale = 1.4f;
        _store.Save(p);
        Assert.Equal(1.4f, _store.Load("Comp").Ui.Scale);
        Assert.Contains("Comp", _store.List());
    }

    [Fact]
    public void Second_save_creates_exactly_one_backup_of_the_previous_content()
    {
        var p = new Profile { Name = "A" }; p.Ui.Scale = 1f; _store.Save(p);
        Assert.Empty(Backups("A"));
        p.Ui.Scale = 2f; _store.Save(p);
        var b = Assert.Single(Backups("A"));
        Assert.Contains("\"scale\": 1.0", File.ReadAllText(b));
    }

    [Fact]
    public void Saving_identical_content_makes_no_backup()
    {
        var p = new Profile { Name = "A" }; _store.Save(p); _store.Save(p);
        Assert.Empty(Backups("A"));
    }

    [Fact]
    public void Twelve_changes_leave_ten_backups()
    {
        var p = new Profile { Name = "A" };
        for (var i = 0; i < 13; i++) { p.Ui.Scale = 1f + i * 0.01f; _store.Save(p); }
        Assert.Equal(10, Backups("A").Length);
    }

    [Fact]
    public void Corrupt_file_throws_leaves_file_untouched_and_latest_backup_is_available()
    {
        var p = new Profile { Name = "A" }; p.Ui.Scale = 1f; _store.Save(p);
        p.Ui.Scale = 2f; _store.Save(p);
        var file = _t.File("profiles", "A.json");
        File.WriteAllText(file, "{ broken");
        var ex = Assert.Throws<ProfileCorruptException>(() => _store.Load("A"));
        Assert.Contains("A", ex.Message);
        Assert.Equal("{ broken", File.ReadAllText(file));
        var backup = _store.LatestBackup("A");
        Assert.NotNull(backup);
        Assert.Contains("\"scale\": 1.0", File.ReadAllText(backup!));
    }

    [Fact]
    public void Restore_backup_replaces_corrupt_file()
    {
        var p = new Profile { Name = "A" }; p.Ui.Scale = 1f; _store.Save(p);
        p.Ui.Scale = 2f; _store.Save(p);
        File.WriteAllText(_t.File("profiles", "A.json"), "{ broken");
        Assert.True(_store.RestoreLatestBackup("A"));
        Assert.Equal(1f, _store.Load("A").Ui.Scale);
    }

    [Fact]
    public void Load_of_missing_profile_throws_file_not_found()
        => Assert.Throws<FileNotFoundException>(() => _store.Load("Nope"));

    [Fact]
    public void Import_with_clashing_name_appends_number()
    {
        _store.Save(new Profile { Name = "A" });
        var export = _t.File("out.json");
        _store.Export("A", export);
        Assert.Equal("A (2)", _store.Import(export));
        Assert.Equal("A (3)", _store.Import(export));
        Assert.Equal("A (2)", _store.Load("A (2)").Name);
    }

    [Fact]
    public void Import_of_garbage_throws_and_adds_nothing()
    {
        var f = _t.File("bad.json"); File.WriteAllText(f, "nope");
        Assert.Throws<ProfileCorruptException>(() => _store.Import(f));
        Assert.Equal(new[] { "Default" }, _store.List());
    }

    [Theory]
    [InlineData("../x", "x")]
    [InlineData("a/b\\c:d", "abcd")]
    [InlineData("   ", "Profile")]
    [InlineData("CON", "CON_")]
    public void Names_are_sanitised(string raw, string expected) => Assert.Equal(expected, ProfileStore.Sanitize(raw));

    [Fact]
    public void Long_names_are_cut_to_forty_characters() => Assert.Equal(40, ProfileStore.Sanitize(new string('a', 90)).Length);

    [Fact]
    public void Traversal_name_cannot_escape_profiles_dir()
    {
        _store.Save(new Profile { Name = "../../evil" });
        Assert.True(File.Exists(_t.File("profiles", "evil.json")));
        Assert.False(File.Exists(_t.File("evil.json")));
    }

    [Fact]
    public void Active_name_persists_and_falls_back_when_profile_is_deleted()
    {
        _store.Save(new Profile { Name = "B" });
        _store.ActiveName = "B";
        var again = new ProfileStore(_t.File("profiles"), _t.File("backups"));
        Assert.Equal("B", again.ActiveName);
        again.Delete("B");
        Assert.Equal("Default", again.ActiveName);
    }

    [Fact]
    public void Rename_moves_profile_and_keeps_active()
    {
        _store.Save(new Profile { Name = "B" }); _store.ActiveName = "B";
        Assert.Equal("C", _store.Rename("B", "C"));
        Assert.DoesNotContain("B", _store.List());
        Assert.Equal("C", _store.Load("C").Name);
        Assert.Equal("C", _store.ActiveName);
    }
}

public class DamagedProfileBackupTests : IDisposable
{
    private readonly TempDir _t = new();
    public void Dispose() => _t.Dispose();

    [Fact]
    public void Saving_over_a_damaged_file_never_makes_the_damage_the_newest_backup()
    {
        var tick = 0; var start = new DateTime(2026, 1, 1, 12, 0, 0);
        var store = new ProfileStore(_t.File("profiles"), _t.File("backups"), () => start.AddSeconds(tick++));
        var one = new Profile { Name = "Default" }; one.Modules["A"] = new ModuleState { Enabled = true };
        store.Save(one);
        var two = new Profile { Name = "Default" }; two.Modules["B"] = new ModuleState { Enabled = true };
        store.Save(two);                                   // backs up "one"
        var file = Path.Combine(_t.File("profiles"), "Default.json");
        File.WriteAllText(file, "{ this is not json");

        store.Save(new Profile { Name = "Default" });      // must not back up the damaged bytes as a profile

        var latest = store.LatestBackup("Default");
        Assert.NotNull(latest);
        Assert.Contains("\"A\"", File.ReadAllText(latest!));
        Assert.Contains(Directory.GetFiles(Path.Combine(_t.File("backups"), "Default")), f => f.EndsWith(".corrupt"));
    }
}
