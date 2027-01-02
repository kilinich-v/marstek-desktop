using Marstek.Core;

namespace Marstek.Core.Tests;

public class BypassTests
{
    private static readonly DateTimeOffset T = new(2026, 1, 2, 0, 0, 0, TimeSpan.Zero);

    // 205 W takes 4 % of 5120 Wh an hour.
    private static List<HistoryPoint> Run(int minutes, Func<int, double> soc, double watts = 205) =>
        [.. Enumerable.Range(0, minutes).Select(m => new HistoryPoint(T.AddMinutes(m), Math.Round(soc(m)), watts, 0, watts))];

    [Fact]
    public void Steady_charge_means_the_grid_feeds_the_load()
    {
        var marked = Bypass.Mark(Run(120, m => m < 60 ? 100 : 99));
        Assert.All(marked, p => Assert.True(p.FromGrid));
        Assert.All(marked, p => Assert.Equal((0d, -205d, 205d), (p.BatteryW, p.GridW, p.BackupW)));
        Assert.Equal((0, 0), HistoryPoint.Energy(marked));
    }

    [Fact]
    public void Steady_charge_is_recognised_below_full_too() =>
        Assert.All(Bypass.Mark(Run(120, _ => 60)), p => Assert.True(p.FromGrid));

    [Fact]
    public void Falling_charge_is_a_discharge()
    {
        var points = Run(180, m => 99 - m * 4 / 60d);
        Assert.Equal(points, Bypass.Mark(points));
    }

    [Fact]
    public void Outage_after_bypass_is_found_near_its_start_and_while_it_lasts()
    {
        var points = Run(300, m => m < 120 ? 100 : 100 - (m - 120) * 4 / 60d);
        var marked = Bypass.Mark(points);
        Assert.All(marked.Take(95), p => Assert.True(p.FromGrid));
        Assert.All(marked.Skip(145), p => Assert.False(p.FromGrid));
        // Live: only the readings so far are known.
        Assert.True(Bypass.Mark(points[..121])[^1].FromGrid);
        Assert.False(Bypass.Mark(points[..160])[^1].FromGrid);
    }

    [Fact]
    public void Short_stretch_is_judged_by_the_charge()
    {
        Assert.All(Bypass.Mark(Run(5, _ => 99)), p => Assert.True(p.FromGrid));
        Assert.All(Bypass.Mark(Run(5, _ => 70)), p => Assert.False(p.FromGrid));
    }

    [Fact]
    public void Power_to_or_from_the_grid_is_left_alone()
    {
        HistoryPoint[] points = [new(T, 100, -1300, -1500, 200), new(T.AddMinutes(1), 100, 800, 600, 200), new(T.AddMinutes(2), 100, 0, 0, 0), new(T.AddMinutes(3), 100, null, null, 200)];
        Assert.Equal(points, Bypass.Mark(points));
        Assert.Empty(Bypass.Mark([]));
    }
}
