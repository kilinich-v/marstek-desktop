using Marstek.Core;
using Marstek.Emulator;

namespace Marstek.Core.Tests;

public class MonitorTests
{
    private static StationMonitor Monitor(FakeStation s) => new(new("127.0.0.1", s.Port)
    {
        Timeout = TimeSpan.FromMilliseconds(200), MinGap = TimeSpan.Zero, ReadAttempts = 1,
    });

    [Fact]
    public async Task Keeps_last_reading_while_offline_and_recovers()
    {
        using var station = new FakeStation();
        using var monitor = Monitor(station);
        await monitor.RefreshAsync();
        Assert.Null(monitor.Error);
        station.Override = _ => null;
        await monitor.RefreshAsync();
        Assert.NotNull(monitor.Error);
        Assert.Equal(41, monitor.Last!.Energy.Soc);
        station.Override = null;
        station.Soc = 50;
        await monitor.RefreshAsync();
        Assert.Null(monitor.Error);
        Assert.Equal(50, monitor.Last!.Energy.Soc);
    }

    [Fact]
    public async Task Secondary_failures_do_not_hide_the_charge()
    {
        using var station = new FakeStation();
        station.Override = r => r["method"]!.ToString() is "ES.GetMode" or "EM.GetStatus" ? null : [station.Reply(r)];
        using var monitor = Monitor(station);
        await monitor.RefreshAsync();
        Assert.Null(monitor.Error);
        Assert.Equal(41, monitor.Last!.Energy.Soc);
        Assert.Null(monitor.Last.Mode);
    }

    private static StationMonitor Paced(FakeStation s, int slowMs, int fastMs) => new(new("127.0.0.1", s.Port)
    {
        Timeout = TimeSpan.FromMilliseconds(100), MinGap = TimeSpan.Zero, ReadAttempts = 1,
    }, TimeSpan.FromMilliseconds(slowMs), TimeSpan.FromMilliseconds(fastMs));

    private static int Count(FakeStation s, string method) => s.Requests.Count(r => r["method"]!.ToString() == method);

    [Fact]
    public async Task Fast_pace_reads_only_the_energy_and_keeps_the_mode()
    {
        using var station = new FakeStation();
        using var monitor = Paced(station, 60_000, 50);
        monitor.Fast = true;
        var run = monitor.RunAsync();
        await Task.Delay(1000);
        monitor.Dispose();
        await run;
        Assert.InRange(Count(station, "ES.GetStatus"), 4, 21);
        Assert.Equal(1, Count(station, "ES.GetMode"));
        Assert.Equal(1, Count(station, "EM.GetStatus"));
        Assert.Equal("Manual", monitor.Last!.Mode);
    }

    [Fact]
    public async Task Mode_is_still_read_at_the_slow_pace()
    {
        using var station = new FakeStation();
        using var monitor = Paced(station, 400, 50);
        monitor.Fast = true;
        var run = monitor.RunAsync();
        await Task.Delay(1500);
        monitor.Dispose();
        await run;
        Assert.InRange(Count(station, "ES.GetMode"), 2, 5);
    }

    [Fact]
    public async Task Turning_fast_on_wakes_a_waiting_monitor_and_off_slows_it()
    {
        using var station = new FakeStation();
        using var monitor = Paced(station, 60_000, 50);
        var run = monitor.RunAsync();
        await Task.Delay(400);
        Assert.Equal(1, Count(station, "ES.GetStatus"));
        monitor.Fast = true;
        await Task.Delay(600);
        Assert.True(Count(station, "ES.GetStatus") > 2);
        monitor.Fast = false;
        await Task.Delay(200);
        var after = Count(station, "ES.GetStatus");
        await Task.Delay(400);
        Assert.Equal(after, Count(station, "ES.GetStatus"));
        monitor.Dispose();
        await run;
    }

    [Fact]
    public async Task Silent_station_is_polled_at_the_slow_pace()
    {
        using var station = new FakeStation { Override = _ => null };
        using var monitor = Paced(station, 60_000, 50);
        monitor.Fast = true;
        var run = monitor.RunAsync();
        await Task.Delay(800);
        Assert.NotNull(monitor.Error);
        Assert.Single(station.Requests);
        monitor.Dispose();
        await run;
    }

    [Fact]
    public async Task Never_asks_for_the_battery_component()
    {
        using var station = new FakeStation();
        using var monitor = Monitor(station);
        await monitor.RefreshAsync();
        Assert.DoesNotContain(station.Requests, r => r["method"]!.ToString().StartsWith("Bat."));
    }
}
