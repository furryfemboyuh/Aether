using Aether.Runtime;
using Aether.Runtime.Modules;
using Aether.Shared.Models;

namespace Aether.Tests.Runtime;

internal sealed class OneShot : Module
{
    public int Runs;
    public bool FinishOnEnable = true;
    public override string Name => "One Shot";
    public override string Description => "A button module";
    public override Category Category => Category.Misc;
    public override bool IsAction => true;
    public override void OnEnable()
    {
        Runs++;
        if (FinishOnEnable) Finish();
    }
}

public class ActionModuleTests
{
    [Fact]
    public void Activating_an_action_runs_it_once_and_it_ends_up_off()
    {
        var reg = new ModuleRegistry(); var m = new OneShot();
        reg.Register(m);
        reg.Activate(m);
        Assert.Equal(1, m.Runs);
        Assert.False(m.Enabled);
        reg.Activate(m);
        Assert.Equal(2, m.Runs);
    }

    [Fact]
    public void Activating_an_action_that_is_still_running_does_not_start_it_again()
    {
        var reg = new ModuleRegistry(); var m = new OneShot { FinishOnEnable = false };
        reg.Register(m);
        reg.Activate(m); reg.Activate(m);
        Assert.Equal(1, m.Runs);
        Assert.True(m.Enabled);
    }

    [Fact]
    public void Activating_a_normal_module_toggles_it()
    {
        var reg = new ModuleRegistry(); var m = new Probe();
        reg.Register(m);
        reg.Activate(m); Assert.True(m.Enabled);
        reg.Activate(m); Assert.False(m.Enabled);
    }

    [Fact]
    public void Profiles_never_save_or_start_an_action_as_on()
    {
        var rt = new AetherRuntime("0.1.0", "100"); var m = new OneShot { FinishOnEnable = false };
        rt.Modules.Register(m); rt.Start();
        rt.Modules.Activate(m);
        Assert.False(rt.CaptureProfile("P").Modules["One Shot"].Enabled);

        var p = new Profile { Name = "P" };
        p.Modules["One Shot"] = new ModuleState { Enabled = true };
        rt.Modules.SetEnabled(m, false);
        rt.ApplyProfile(p);
        Assert.Equal(1, m.Runs);
        Assert.False(m.Enabled);
    }
}
