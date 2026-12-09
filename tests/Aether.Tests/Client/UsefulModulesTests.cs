#if HAVE_GAME
using Aether.Client;
using Aether.Client.Modules;

namespace Aether.Tests.Client;

public class TimeTextTests
{
    [Theory]
    [InlineData(0f, "0:00.0")]
    [InlineData(65.34f, "1:05.3")]
    [InlineData(599.96f, "9:59.9")]   // never rounds up into a time that has not happened
    [InlineData(3723.5f, "1:02:03.5")]
    [InlineData(-4f, "0:00.0")]
    public void Stopwatch_time_reads_naturally(float seconds, string expected) => Assert.Equal(expected, TimeText.Stopwatch(seconds));
}

public class SpeedMeterTests
{
    [Fact]
    public void Steady_movement_settles_on_the_real_speed()
    {
        var meter = new SpeedMeter();
        for (var i = 0; i < 200; i++) meter.Add(0.05f, 0.01f); // 5 m/s
        Assert.InRange(meter.Speed, 4.9f, 5.1f);
        Assert.InRange(meter.Top, 4.9f, 5.1f);
    }

    [Fact]
    public void A_teleport_is_not_counted_as_speed()
    {
        var meter = new SpeedMeter();
        for (var i = 0; i < 100; i++) meter.Add(0.02f, 0.01f);
        meter.Add(300f, 0.01f); // respawn across the map
        Assert.InRange(meter.Top, 1.9f, 2.1f);
        Assert.InRange(meter.Speed, 1.9f, 2.1f);
    }

    [Fact]
    public void Standing_still_falls_back_to_zero_but_keeps_the_top_speed()
    {
        var meter = new SpeedMeter();
        for (var i = 0; i < 100; i++) meter.Add(0.03f, 0.01f);
        for (var i = 0; i < 300; i++) meter.Add(0f, 0.01f);
        Assert.InRange(meter.Speed, 0f, 0.05f);
        Assert.InRange(meter.Top, 2.9f, 3.1f);
        meter.Reset();
        Assert.Equal(0f, meter.Top);
    }

    [Fact] public void A_zero_length_frame_is_ignored() { var m = new SpeedMeter(); m.Add(1f, 0f); Assert.Equal(0f, m.Speed); }

    [Theory]
    [InlineData(5f, "m/s", "5.0 m/s")]
    [InlineData(5f, "km/h", "18.0 km/h")]
    [InlineData(5f, "mph", "11.2 mph")]
    public void Speed_is_shown_in_the_chosen_unit(float metresPerSecond, string unit, string expected) => Assert.Equal(expected, SpeedMeter.Format(metresPerSecond, unit));
}

public class CompassTests
{
    [Theory]
    [InlineData(0f, "N")] [InlineData(44f, "NE")] [InlineData(90f, "E")] [InlineData(180f, "S")]
    [InlineData(270f, "W")] [InlineData(350f, "N")] [InlineData(-90f, "W")] [InlineData(720f, "N")]
    public void Heading_names_the_nearest_of_eight_points(float yaw, string expected) => Assert.Equal(expected, Compass.Point(yaw));
}

public class BreakTimerTests
{
    [Fact]
    public void Fires_once_each_time_the_interval_passes()
    {
        var timer = new BreakTimer();
        var fired = 0;
        for (var i = 0; i < 250; i++) if (timer.Tick(1f, 100f)) fired++;
        Assert.Equal(2, fired);
        Assert.Equal(250, timer.PlayedSeconds, 0);
    }

    [Fact]
    public void Shortening_the_interval_does_not_fire_a_burst()
    {
        var timer = new BreakTimer();
        for (var i = 0; i < 90; i++) timer.Tick(1f, 100f);
        Assert.True(timer.Tick(1f, 10f));
        Assert.False(timer.Tick(1f, 10f));
    }
}

public class RoomWatcherTests
{
    [Fact] public void Starting_outside_a_room_says_nothing() => Assert.Null(new RoomWatcher().Update(false, null, false, 0));

    [Fact]
    public void Joining_and_leaving_are_announced()
    {
        var w = new RoomWatcher();
        w.Update(false, null, false, 0);
        Assert.Equal("Joined private room ABCD (3 players)", w.Update(true, "ABCD", true, 3));
        Assert.Null(w.Update(true, "ABCD", true, 3));
        Assert.Equal("Left room ABCD", w.Update(false, null, false, 0));
    }

    [Fact]
    public void Players_coming_and_going_are_announced_with_the_new_count()
    {
        var w = new RoomWatcher();
        w.Update(true, "ABCD", false, 3);
        Assert.Equal("A player joined (4 players)", w.Update(true, "ABCD", false, 4));
        Assert.Equal("2 players left (2 players)", w.Update(true, "ABCD", false, 2));
        Assert.Equal("A player left (1 player)", w.Update(true, "ABCD", false, 1));
    }

    [Fact]
    public void Hopping_straight_to_another_room_announces_the_new_one()
    {
        var w = new RoomWatcher();
        w.Update(true, "ABCD", false, 3);
        Assert.Equal("Joined public room WXYZ (1 player)", w.Update(true, "WXYZ", false, 1));
    }
}

public class BatteryTextTests
{
    [Fact] public void Lists_each_device_that_reports_a_level() => Assert.Equal("L 80%  R 7%", BatteryText.Format(0.8f, 0.07f, null));
    [Fact] public void Includes_the_headset_when_it_reports() => Assert.Equal("L 100%  R 50%  Headset 25%", BatteryText.Format(1f, 0.5f, 0.25f));
    [Fact] public void Says_so_when_nothing_reports() => Assert.Equal("Battery: not reported", BatteryText.Format(null, null, null));
    [Fact] public void Low_means_any_device_at_or_under_the_threshold() { Assert.True(BatteryText.AnyLow(0.8f, 0.1f, null, 0.15f)); Assert.False(BatteryText.AnyLow(0.8f, 0.5f, null, 0.15f)); Assert.False(BatteryText.AnyLow(null, null, null, 0.15f)); }
}

public class ScreenshotNameTests
{
    [Fact]
    public void Names_sort_by_time_and_never_collide()
    {
        var when = new DateTime(2026, 12, 9, 14, 3, 7);
        Assert.Equal("aether-2026-12-09_14-03-07.png", ScreenshotName.For(when, _ => false));
        Assert.Equal("aether-2026-12-09_14-03-07-2.png", ScreenshotName.For(when, n => n == "aether-2026-12-09_14-03-07.png"));
    }
}

public class NewModuleCatalogTests
{
    [Fact]
    public void The_new_modules_are_shipped()
    {
        var names = ClientBootstrap.DiscoverModules(typeof(ClientBootstrap).Assembly).Select(m => m.Name).ToList();
        foreach (var expected in new[] { "Speedometer", "Battery", "Position", "Stopwatch", "Volume", "Screenshot", "Break Reminder", "Desktop FOV", "Frame Limit", "Room Alerts" })
            Assert.Contains(expected, names);
    }
}
#endif
