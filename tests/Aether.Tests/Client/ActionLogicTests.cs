#if HAVE_GAME
using Aether.Client.Modules;

namespace Aether.Tests.Client;

public class CountdownTests
{
    [Fact]
    public void Announces_each_whole_second_then_finishes()
    {
        var c = new Countdown(3f);
        Assert.Equal(3, c.Remaining);
        var said = new List<int>();
        for (var i = 0; i < 40; i++) { if (c.Tick(0.1f, out var s)) said.Add(s); if (c.Done) break; }
        Assert.Equal(new[] { 2, 1 }, said);
        Assert.True(c.Done);
    }

    [Fact]
    public void Zero_seconds_is_done_straight_away()
        => Assert.True(new Countdown(0f).Done);

    [Fact]
    public void A_big_frame_finishes_it_without_announcing_skipped_seconds_twice()
    {
        var c = new Countdown(2f);
        Assert.False(c.Tick(5f, out _));
        Assert.True(c.Done);
    }
}

public class ConfirmPressTests
{
    [Fact]
    public void First_press_asks_and_a_second_press_in_time_confirms()
    {
        var c = new ConfirmPress(3f);
        Assert.False(c.Press(10f));
        Assert.True(c.Press(12f));
    }

    [Fact]
    public void A_second_press_too_late_only_asks_again()
    {
        var c = new ConfirmPress(3f);
        Assert.False(c.Press(10f));
        Assert.False(c.Press(14f));
        Assert.True(c.Press(15f));
    }

    [Fact]
    public void After_confirming_it_starts_over()
    {
        var c = new ConfirmPress(3f);
        c.Press(1f); Assert.True(c.Press(2f));
        Assert.False(c.Press(2.5f));
    }
}

public class ClickTargetTests
{
    private sealed class GameButton { public bool Pressed; public void Click(bool leftHand = false) => Pressed = true; }
    private sealed class NotAButton { public void Click() { } public void Click(int x) { } }
    private sealed class PrivateClick { private void Click(bool b) { } }

    [Fact]
    public void Finds_a_public_Click_that_takes_the_hand()
    {
        var method = ClickTarget.ClickMethod(typeof(GameButton));
        Assert.NotNull(method);
        var b = new GameButton();
        method!.Invoke(b, new object[] { false });
        Assert.True(b.Pressed);
    }

    [Fact]
    public void Ignores_types_without_a_matching_Click()
    {
        Assert.Null(ClickTarget.ClickMethod(typeof(NotAButton)));
        Assert.Null(ClickTarget.ClickMethod(typeof(PrivateClick)));
    }
}
#endif
