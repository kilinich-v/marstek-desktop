namespace Marstek.Core;

/// <summary>
/// Tells "the grid feeds the backup output directly" from "the battery feeds it".
/// The station reports both the same way, grid 0 W and backup N W, and only the charge shows the difference.
/// </summary>
public static class Bypass
{
    private const double IdleWatts = 5;

    /// <summary>The charge comes in whole percents, so a shorter stretch says nothing.</summary>
    private const double EnoughPercent = 3;

    /// <summary>A station that still has the grid tops itself up before it falls below this.</summary>
    private const double FullPercent = 99;

    /// <summary>Returns the points with the battery at 0 W wherever its charge did not fall as the load would require.</summary>
    public static IReadOnlyList<HistoryPoint> Mark(IReadOnlyList<HistoryPoint> points, double capacityWh = 5120)
    {
        var result = points.ToArray();
        for (var start = 0; start < points.Count; start++)
        {
            if (!Unclear(points[start])) continue;
            var end = start;
            while (end + 1 < points.Count && Unclear(points[end + 1]) && points[end + 1].Time - points[end].Time <= HistoryPoint.MaxGap) end++;
            MarkStretch(points, result, start, end, capacityWh);
            start = end;
        }
        return result;
    }

    private static bool Unclear(HistoryPoint p) =>
        p.Soc is not null && p.GridW is { } grid && Math.Abs(grid) <= IdleWatts && p.BackupW > IdleWatts && p.BatteryW > IdleWatts;

    private static void MarkStretch(IReadOnlyList<HistoryPoint> points, HistoryPoint[] result, int start, int end, double capacityWh)
    {
        // Percent of charge the load would have taken since the start of the stretch.
        var needed = new double[end - start + 1];
        for (var i = start + 1; i <= end; i++)
            needed[i - start] = needed[i - start - 1]
                + (points[i].BatteryW!.Value + points[i - 1].BatteryW!.Value) / 2 * (points[i].Time - points[i - 1].Time).TotalHours / capacityWh * 100;

        for (var i = start; i <= end; i++)
        {
            var (a, b) = (i, i);
            double Load() => needed[b - start] - needed[a - start];
            while (Load() < EnoughPercent && (a > start || b < end))
            {
                if (a > start) a--;
                if (b < end) b++;
            }
            var bypass = Load() >= EnoughPercent
                ? points[a].Soc!.Value - points[b].Soc!.Value < Load() / 2
                : points[i].Soc >= FullPercent;
            if (bypass) result[i] = points[i] with { BatteryW = 0, GridW = -points[i].BackupW, FromGrid = true };
        }
    }
}
