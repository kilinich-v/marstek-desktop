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

    [Fact]
    public async Task Never_asks_for_the_battery_component()
    {
        using var station = new FakeStation();
        using var monitor = Monitor(station);
        await monitor.RefreshAsync();
        Assert.DoesNotContain(station.Requests, r => r["method"]!.ToString().StartsWith("Bat."));
    }
}
