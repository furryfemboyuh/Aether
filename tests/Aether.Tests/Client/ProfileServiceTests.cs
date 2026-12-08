#if HAVE_GAME
using Aether.Client.Configuration;
using Aether.Runtime;
using Aether.Runtime.Modules;
using Aether.Shared.Models;
using Aether.Shared.Profiles;
using Aether.Tests.Runtime;

namespace Aether.Tests.Client;

/// <summary>A profile that cannot be read must never be written over, and must not drag a healthy one down with it.</summary>
public class ProfileServiceTests : IDisposable
{
    private readonly TempDir _t = new();
    private readonly ProfileStore _store;
    private readonly AetherRuntime _runtime = new("0.1.0", "100");
    private readonly Probe _probe = new();
    private string FileOf(string name) => Path.Combine(_t.File("profiles"), name + ".json");

    public ProfileServiceTests()
    {
        _store = new ProfileStore(_t.File("profiles"), _t.File("backups"));
        _runtime.Modules.Register(_probe);
        _runtime.Start();
    }

    public void Dispose() => _t.Dispose();

    private void SaveHealthy(string name, bool probeOn)
    {
        var profile = new Profile { Name = name };
        profile.Modules["Probe"] = new ModuleState { Enabled = probeOn };
        _store.Save(profile);
    }

    [Fact]
    public void A_damaged_profile_with_no_backup_is_left_exactly_as_it_is()
    {
        Directory.CreateDirectory(_t.File("profiles"));
        File.WriteAllText(FileOf("Default"), "{ broken");
        var service = new ProfileService(_runtime, _store);

        service.LoadActive(_ => true);
        _runtime.Modules.SetEnabled(_probe, true);
        service.Tick(10f);
        service.SaveNow();

        Assert.True(service.SavingBlocked);
        Assert.Equal("{ broken", File.ReadAllText(FileOf("Default")));
    }

    [Fact]
    public void A_damaged_active_profile_does_not_overwrite_the_healthy_default()
    {
        SaveHealthy("Default", probeOn: true);
        var healthy = File.ReadAllText(FileOf("Default"));
        File.WriteAllText(FileOf("Comp"), "{ broken");
        _store.ActiveName = "Comp";
        var service = new ProfileService(_runtime, _store);

        service.LoadActive(_ => false);
        _probe.Flag.Value = true;
        service.Tick(10f);
        service.SaveNow();

        Assert.Equal(healthy, File.ReadAllText(FileOf("Default")));
        Assert.Equal("{ broken", File.ReadAllText(FileOf("Comp")));
    }

    [Fact]
    public void Switching_to_a_healthy_profile_makes_saving_work_again()
    {
        SaveHealthy("Good", probeOn: false);
        File.WriteAllText(FileOf("Default"), "{ broken");
        var service = new ProfileService(_runtime, _store);
        service.LoadActive(_ => true);
        Assert.True(service.SavingBlocked);

        Assert.True(service.Switch("Good", announce: false));
        _runtime.Modules.SetEnabled(_probe, true);
        service.SaveNow();

        Assert.False(service.SavingBlocked);
        Assert.True(_store.Load("Good").Modules["Probe"].Enabled);
    }
}
#endif
