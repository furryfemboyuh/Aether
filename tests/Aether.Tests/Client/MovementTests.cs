#if HAVE_GAME
using Aether.Client;
using Aether.Client.Modules;
using Aether.Runtime.Modules;

namespace Aether.Tests.Client;

public class MovementRulesTests
{
    [Fact] public void Allowed_outside_a_room() => Assert.Equal(MovementState.Active, MovementRules.Check(inRoom: false, roomIsPrivate: false));
    [Fact] public void Allowed_in_a_private_room() => Assert.Equal(MovementState.Active, MovementRules.Check(true, true));
    [Fact] public void Stopped_in_a_public_room() => Assert.Equal(MovementState.PublicRoom, MovementRules.Check(true, false));
    [Fact] public void The_stop_is_explained() => Assert.Contains("public", MovementRules.Explain(MovementState.PublicRoom));

    [Fact]
    public void Every_movement_module_is_gated()
    {
        var movement = ClientBootstrap.DiscoverModules(typeof(ClientBootstrap).Assembly).Where(m => m.Category == Category.Movement).ToList();
        Assert.All(movement, m => Assert.True(m is MovementModule || m is WasdModule, $"{m.Name} must derive from MovementModule so it stops in public rooms"));
        Assert.All(movement, m => Assert.False(m.EnabledByDefault, $"{m.Name} must be off by default"));
    }

    [Fact]
    public void The_movement_modules_are_shipped()
    {
        var names = ClientBootstrap.DiscoverModules(typeof(ClientBootstrap).Assembly).Select(m => m.Name).ToList();
        foreach (var expected in new[] { "Fly", "Platforms", "Speed Boost", "Gravity", "Noclip", "Long Arms", "Checkpoint", "Dash", "Iron Man", "Rewind", "Elevator", "Slide Control", "Grapple", "Glide" })
            Assert.Contains(expected, names);
    }
}

public class MovementMathTests
{
    [Theory]
    [InlineData("Low", 6.66f)]
    [InlineData("Zero", 9.81f)]
    [InlineData("High", -7.77f)]
    [InlineData("nonsense", 0f)]
    public void Gravity_modes_push_up_or_down(string mode, float expected) => Assert.Equal(expected, MovementMath.GravityLift(mode, 9.81f), 3);

    [Fact]
    public void Speed_boost_scales_both_limits_and_never_goes_below_normal()
    {
        var (max, multiplier) = MovementMath.Boost(6.5f, 1.1f, 1.5f);
        Assert.Equal(9.75f, max, 3);
        Assert.Equal(1.65f, multiplier, 3);
        Assert.Equal((6.5f, 1.1f), MovementMath.Boost(6.5f, 1.1f, 0.2f));
    }

    [Theory]
    [InlineData(-10f, 2f, -2f)]
    [InlineData(-1f, 2f, -1f)]
    [InlineData(5f, 2f, 5f)]
    public void Glide_only_limits_falling(float vy, float maxFall, float expected) => Assert.Equal(expected, MovementMath.LimitFall(vy, maxFall));
}

public class EdgeTests
{
    [Fact]
    public void Fires_once_per_press()
    {
        var edge = new Edge();
        Assert.False(edge.Pressed(false));
        Assert.True(edge.Pressed(true));
        Assert.False(edge.Pressed(true));
        Assert.False(edge.Pressed(false));
        Assert.True(edge.Pressed(true));
    }
}

public class CooldownTests
{
    [Fact]
    public void Blocks_until_the_time_has_passed()
    {
        var cooldown = new Cooldown();
        Assert.True(cooldown.TryUse(now: 10f, seconds: 0.5f));
        Assert.False(cooldown.TryUse(10.3f, 0.5f));
        Assert.True(cooldown.TryUse(10.5f, 0.5f));
    }
}

public class HistoryTests
{
    [Fact]
    public void Gives_back_the_newest_first()
    {
        var history = new History<int>(10);
        history.Push(1); history.Push(2); history.Push(3);
        Assert.True(history.TryPop(out var a)); Assert.Equal(3, a);
        Assert.True(history.TryPop(out var b)); Assert.Equal(2, b);
        Assert.Equal(1, history.Count);
    }

    [Fact]
    public void Forgets_the_oldest_when_full()
    {
        var history = new History<int>(3);
        for (var i = 1; i <= 5; i++) history.Push(i);
        Assert.Equal(3, history.Count);
        var seen = new List<int>();
        while (history.TryPop(out var v)) seen.Add(v);
        Assert.Equal(new[] { 5, 4, 3 }, seen);
    }

    [Fact]
    public void Empty_history_has_nothing_to_give()
    {
        var history = new History<int>(3);
        Assert.False(history.TryPop(out _));
        history.Push(1); history.Clear();
        Assert.False(history.TryPop(out _));
    }

    [Fact]
    public void Keeps_working_after_wrapping_around_many_times()
    {
        var history = new History<int>(4);
        for (var i = 0; i < 100; i++) { history.Push(i); if (i % 3 == 0) history.TryPop(out _); }
        Assert.InRange(history.Count, 1, 4);
        Assert.True(history.TryPop(out var last));
        Assert.Equal(98, last);
    }
}
#endif
