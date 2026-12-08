using Aether.Runtime;
using Aether.Runtime.Events;
using Aether.Runtime.Logging;
using Aether.Runtime.Modules;
using Aether.Shared.Models;

namespace Aether.Tests.Runtime;

internal class Probe : Module
{
    private readonly string _name;
    public List<string> Calls = new();
    public bool ThrowOnUpdate, ThrowOnEnable;
    public int Updates;
    public FloatSetting Size;
    public BoolSetting Flag;
    public ChoiceSetting Mode;
    public ColorSetting Tint;

    public Probe(string name = "Probe")
    {
        _name = name;
        Size = Register(new FloatSetting("size", "Size", 1f, 0.5f, 2f, 0.1f));
        Flag = Register(new BoolSetting("flag", "Flag", false));
        Mode = Register(new ChoiceSetting("mode", "Mode", new[] { "A", "B", "C" }, "A"));
        Tint = Register(new ColorSetting("tint", "Tint", "#FFFFFF"));
    }

    public override string Name => _name;
    public override string Description => "A probe";
    public override Category Category => Category.Utility;
    public override void OnInit() => Calls.Add("init");
    public override void OnEnable() { if (ThrowOnEnable) throw new InvalidOperationException("enable boom"); Calls.Add("enable"); }
    public override void OnDisable() => Calls.Add("disable");
    public override void OnUpdate(float dt) { Updates++; if (ThrowOnUpdate) throw new InvalidOperationException("update boom"); }
    public override void OnCleanup() => Calls.Add("cleanup");
}

/// <summary>Log is process-wide and test classes run in parallel, so lines arrive from other threads while one test reads.</summary>
internal class CaptureSink : ILogSink
{
    private readonly List<(LogLevel level, string source, string message, Exception? ex)> _lines = new();
    public List<(LogLevel level, string source, string message, Exception? ex)> Lines { get { lock (_lines) return _lines.ToList(); } }
    public void Write(LogLevel level, string source, string message, Exception? ex) { lock (_lines) _lines.Add((level, source, message, ex)); }
}

public class ModuleRegistryTests
{
    [Fact]
    public void Enable_and_disable_call_callbacks_once_in_order()
    {
        var reg = new ModuleRegistry(); var m = new Probe();
        reg.Register(m);
        reg.SetEnabled(m, true); reg.SetEnabled(m, true);
        reg.SetEnabled(m, false); reg.SetEnabled(m, false);
        Assert.Equal(new[] { "init", "enable", "disable" }, m.Calls);
    }

    [Fact]
    public void Only_enabled_modules_tick()
    {
        var reg = new ModuleRegistry(); var on = new Probe("on"); var off = new Probe("off");
        reg.Register(on); reg.Register(off);
        reg.SetEnabled(on, true);
        reg.Tick(0.016f);
        Assert.Equal(1, on.Updates);
        Assert.Equal(0, off.Updates);
    }

    [Fact]
    public void Module_throwing_three_updates_in_a_row_is_disabled_and_others_keep_ticking()
    {
        var reg = new ModuleRegistry(); var bad = new Probe("bad") { ThrowOnUpdate = true }; var good = new Probe("good");
        reg.Register(bad); reg.Register(good);
        reg.SetEnabled(bad, true); reg.SetEnabled(good, true);
        var faults = new List<Module>();
        reg.ModuleFaulted += (mod, _) => faults.Add(mod);

        reg.Tick(0.01f); reg.Tick(0.01f);
        Assert.True(bad.Enabled);
        reg.Tick(0.01f);
        Assert.False(bad.Enabled);
        Assert.Single(faults);
        Assert.Same(bad, faults[0]);
        reg.Tick(0.01f);
        Assert.Equal(3, bad.Updates);
        Assert.Equal(4, good.Updates);
        Assert.Contains("disable", bad.Calls);
    }

    [Fact]
    public void A_successful_update_resets_the_failure_count()
    {
        var reg = new ModuleRegistry(); var m = new Probe { ThrowOnUpdate = true };
        reg.Register(m); reg.SetEnabled(m, true);
        reg.Tick(0.01f); reg.Tick(0.01f);
        m.ThrowOnUpdate = false; reg.Tick(0.01f);
        m.ThrowOnUpdate = true; reg.Tick(0.01f); reg.Tick(0.01f);
        Assert.True(m.Enabled);
    }

    [Fact]
    public void Throw_in_enable_leaves_module_disabled_and_reports_fault()
    {
        var reg = new ModuleRegistry(); var m = new Probe { ThrowOnEnable = true };
        reg.Register(m);
        Exception? seen = null;
        reg.ModuleFaulted += (_, ex) => seen = ex;
        reg.SetEnabled(m, true);
        Assert.False(m.Enabled);
        Assert.Equal("enable boom", seen?.Message);
    }

    [Fact]
    public void Recent_holds_last_five_toggled_newest_first_without_duplicates()
    {
        var reg = new ModuleRegistry();
        var mods = Enumerable.Range(0, 7).Select(i => new Probe("m" + i)).ToList();
        mods.ForEach(reg.Register);
        foreach (var m in mods) reg.SetEnabled(m, true);
        reg.SetEnabled(mods[4], false);
        Assert.Equal(new[] { "m4", "m6", "m5", "m3", "m2" }, reg.Recent.Select(m => m.Name));
    }

    [Fact]
    public void Duplicate_name_is_rejected()
    {
        var reg = new ModuleRegistry();
        reg.Register(new Probe("x"));
        Assert.Throws<InvalidOperationException>(() => reg.Register(new Probe("x")));
    }

    [Fact]
    public void Find_is_case_insensitive()
    {
        var reg = new ModuleRegistry(); var m = new Probe("Fps");
        reg.Register(m);
        Assert.Same(m, reg.Find("fps"));
        Assert.Null(reg.Find("nope"));
    }

    [Fact]
    public void Search_matches_name_and_description_case_insensitively()
    {
        var reg = new ModuleRegistry();
        reg.Register(new Probe("Alpha")); reg.Register(new Probe("Beta"));
        Assert.Equal(new[] { "Alpha" }, reg.Search("ALP").Select(m => m.Name));
        Assert.Equal(2, reg.Search("a probe").Count);
        Assert.Equal(2, reg.Search("  ").Count);
    }
}

public class SettingTests
{
    [Fact]
    public void Float_setting_clamps_and_raises_changed()
    {
        var s = new FloatSetting("k", "K", 1f, 0.5f, 2f, 0.1f);
        var n = 0; s.Changed += () => n++;
        s.Value = 5f;
        Assert.Equal(2f, s.Value);
        s.Value = 2f;
        Assert.Equal(1, n);
    }

    [Fact]
    public void Choice_setting_rejects_unknown_option()
    {
        var s = new ChoiceSetting("k", "K", new[] { "A", "B" }, "A");
        s.Value = "Z";
        Assert.Equal("A", s.Value);
        s.Value = "B";
        Assert.Equal("B", s.Value);
    }

    [Fact]
    public void Color_setting_rejects_malformed_hex()
    {
        var s = new ColorSetting("k", "K", "#FFFFFF");
        s.Value = "purple";
        Assert.Equal("#FFFFFF", s.Value);
        s.Value = "#7c6cff";
        Assert.Equal("#7C6CFF", s.Value);
    }

    [Fact]
    public void Load_of_wrong_json_type_keeps_current_value()
    {
        var s = new FloatSetting("k", "K", 1f, 0f, 2f, 0.1f);
        s.Load(Newtonsoft.Json.Linq.JToken.Parse("\"hello\""));
        Assert.Equal(1f, s.Value);
    }
}

public class EventBusTests
{
    private record Ping(int N);

    [Fact]
    public void Throwing_subscriber_does_not_stop_others()
    {
        var bus = new EventBus(); var got = 0;
        bus.Subscribe<Ping>(_ => throw new Exception("x"));
        bus.Subscribe<Ping>(p => got = p.N);
        bus.Publish(new Ping(7));
        Assert.Equal(7, got);
    }

    [Fact]
    public void Disposed_subscription_no_longer_receives()
    {
        var bus = new EventBus(); var got = 0;
        var sub = bus.Subscribe<Ping>(p => got += p.N);
        bus.Publish(new Ping(1)); sub.Dispose(); bus.Publish(new Ping(1));
        Assert.Equal(1, got);
    }
}

[Collection("log")]
public class RuntimeProfileTests
{
    [Fact]
    public void Apply_then_capture_round_trips_state_and_settings()
    {
        var rt = new AetherRuntime("0.1.0", "100"); var m = new Probe();
        rt.Modules.Register(m); rt.Start();
        var p = new Profile { Name = "P" };
        p.Modules["Probe"] = new ModuleState { Enabled = true, Favorite = true, Keybind = "F5" };
        p.Modules["Probe"].Settings["size"] = 1.5f;
        p.Modules["Probe"].Settings["flag"] = true;
        p.Modules["Probe"].Settings["mode"] = "C";
        p.Modules["Probe"].Settings["tint"] = "#102030";
        rt.ApplyProfile(p);

        Assert.True(m.Enabled); Assert.True(m.Favorite); Assert.Equal("F5", m.Keybind);
        Assert.Equal(1.5f, m.Size.Value); Assert.True(m.Flag.Value); Assert.Equal("C", m.Mode.Value);

        var back = rt.CaptureProfile("Q");
        Assert.Equal("Q", back.Name);
        var s = back.Modules["Probe"];
        Assert.True(s.Enabled); Assert.True(s.Favorite); Assert.Equal("F5", s.Keybind);
        Assert.Equal("#102030", (string?)s.Settings["tint"]);
        Assert.Equal(1.5f, (float)s.Settings["size"]);
    }

    [Fact]
    public void Apply_disables_modules_the_profile_does_not_mention()
    {
        var rt = new AetherRuntime("0.1.0", "100"); var m = new Probe();
        rt.Modules.Register(m); rt.Start();
        rt.Modules.SetEnabled(m, true);
        rt.ApplyProfile(new Profile());
        Assert.False(m.Enabled);
    }

    [Fact]
    public void Unknown_modules_and_settings_in_profile_are_ignored_and_logged()
    {
        var sink = new CaptureSink(); Log.AddSink(sink);
        try
        {
            var rt = new AetherRuntime("0.1.0", "100"); var m = new Probe();
            rt.Modules.Register(m); rt.Start();
            var p = new Profile();
            p.Modules["Ghost"] = new ModuleState { Enabled = true };
            p.Modules["Probe"] = new ModuleState();
            p.Modules["Probe"].Settings["nonsense"] = 3;
            rt.ApplyProfile(p);
            Assert.Contains(sink.Lines, l => l.level == LogLevel.Warn && l.message.Contains("Ghost"));
            Assert.Contains(sink.Lines, l => l.level == LogLevel.Warn && l.message.Contains("nonsense"));
        }
        finally { Log.RemoveSink(sink); }
    }

    [Theory]
    [InlineData("", "100", true)]
    [InlineData("100", "100", true)]
    [InlineData("101", "100", false)]
    [InlineData("99", "100", true)]
    [InlineData("abc", "100", false)]
    public void Compatibility_compares_build_ids_numerically(string min, string game, bool expected)
        => Assert.Equal(expected, new AetherRuntime("0.1.0", game).IsCompatible(min));

    [Fact]
    public void Shutdown_disables_then_cleans_up_every_module()
    {
        var rt = new AetherRuntime("0.1.0", "100"); var m = new Probe();
        rt.Modules.Register(m); rt.Start();
        rt.Modules.SetEnabled(m, true);
        rt.Shutdown();
        Assert.Equal(new[] { "init", "enable", "disable", "cleanup" }, m.Calls);
    }

    [Fact]
    public void File_sink_writes_level_source_message_and_exception()
    {
        using var t = new TempDir(); var path = t.File("logs", "a.log");
        using (var sink = new FileLogSink(path))
            sink.Write(LogLevel.Error, "Src", "it broke", new InvalidOperationException("why"));
        var text = File.ReadAllText(path);
        Assert.Contains("[Error] [Src] it broke", text);
        Assert.Contains("InvalidOperationException: why", text);
    }
}

public class ModuleDefaultsTests
{
    [Fact]
    public void Modules_are_off_by_default_and_visible_unless_they_say_otherwise()
    {
        var m = new Probe();
        Assert.False(m.EnabledByDefault);
        Assert.False(m.Hidden);
        Assert.Equal("", m.Keybind);
    }
}

public class HandlerIsolationTests
{
    [Fact]
    public void A_setting_handler_that_throws_does_not_stop_the_change_or_the_other_handlers()
    {
        var setting = new BoolSetting("flag", "Flag", false);
        var later = 0;
        setting.Changed += () => throw new InvalidOperationException("handler boom");
        setting.Changed += () => later++;

        setting.Value = true;

        Assert.True(setting.Value);
        Assert.Equal(1, later);
    }

    [Fact]
    public void Applying_a_profile_carries_on_past_a_setting_whose_handler_throws()
    {
        var rt = new AetherRuntime("0.1.0", "100"); var m = new Probe();
        rt.Modules.Register(m); rt.Start();
        m.Flag.Changed += () => throw new InvalidOperationException("handler boom");
        var profile = new Profile { Name = "P" };
        var state = new ModuleState { Enabled = true };
        state.Settings["flag"] = true;
        state.Settings["size"] = 1.5f;
        profile.Modules["Probe"] = state;

        rt.ApplyProfile(profile);

        Assert.True(m.Enabled);
        Assert.Equal(1.5f, m.Size.Value);
    }

    [Fact]
    public void A_state_listener_that_throws_does_not_stop_the_toggle_or_the_other_listeners()
    {
        var registry = new ModuleRegistry(); var m = new Probe();
        registry.Register(m);
        var later = 0;
        registry.StateChanged += _ => throw new InvalidOperationException("listener boom");
        registry.StateChanged += _ => later++;

        registry.SetEnabled(m, true);

        Assert.True(m.Enabled);
        Assert.Equal(1, later);
    }
}
