#if HAVE_GAME
using Aether.Client.Modules;

namespace Aether.Tests.Client;

public class WasdRulesTests
{
    [Fact] public void Works_on_desktop_outside_a_room() => Assert.Equal(WasdState.Active, WasdRules.Check(headset: false, inRoom: false, roomIsPrivate: false));
    [Fact] public void Works_on_desktop_in_a_private_room() => Assert.Equal(WasdState.Active, WasdRules.Check(false, true, true));
    [Fact] public void Stops_in_a_public_room() => Assert.Equal(WasdState.PublicRoom, WasdRules.Check(false, true, false));
    [Fact] public void Stops_while_a_headset_is_worn() => Assert.Equal(WasdState.Headset, WasdRules.Check(true, false, false));
    [Fact] public void A_headset_in_a_public_room_reports_the_room() => Assert.Equal(WasdState.PublicRoom, WasdRules.Check(true, true, false));

    [Theory]
    [InlineData(WasdState.PublicRoom)]
    [InlineData(WasdState.Headset)]
    public void Every_stopped_state_tells_the_player_why(WasdState state) => Assert.False(string.IsNullOrWhiteSpace(WasdRules.Explain(state)));
}

public class WasdMathTests
{
    private static void Near(float expected, float actual) => Assert.InRange(actual, expected - 1e-4f, expected + 1e-4f);

    [Fact]
    public void Forward_follows_where_the_camera_faces()
    {
        var north = WasdMath.Step(yawDegrees: 0, forward: 1, right: 0, speed: 3, dt: 0.1f);
        Near(0, north.x); Near(0.3f, north.z);
        var east = WasdMath.Step(90, 1, 0, 3, 0.1f);
        Near(0.3f, east.x); Near(0, east.z);
    }

    [Fact]
    public void Right_is_a_quarter_turn_from_forward()
    {
        var step = WasdMath.Step(0, 0, 1, 2, 0.1f);
        Near(0.2f, step.x); Near(0, step.z);
    }

    [Fact]
    public void Diagonal_is_no_faster_than_straight()
    {
        var step = WasdMath.Step(0, 1, 1, 3, 0.1f);
        Near(0.3f, MathF.Sqrt(step.x * step.x + step.z * step.z));
    }

    [Fact]
    public void No_keys_means_no_movement()
    {
        var step = WasdMath.Step(37, 0, 0, 3, 1f);
        Assert.Equal(0, step.x); Assert.Equal(0, step.z);
    }

    [Fact]
    public void A_long_frame_cannot_throw_the_camera_across_the_map()
    {
        var step = WasdMath.Step(0, 1, 0, 5, 3f);
        Near(5 * WasdMath.MaxStepSeconds, step.z);
    }

    [Theory]
    [InlineData(80f, 5f, 85f)]
    [InlineData(80f, 30f, 85f)]
    [InlineData(-80f, -30f, -85f)]
    [InlineData(350f, 5f, -5f)]   // Unity reports a slight upward tilt as 350 degrees
    public void Looking_up_and_down_stops_before_flipping_over(float pitch, float delta, float expected)
        => Near(expected, WasdMath.Pitch(pitch, delta));
}
#endif
