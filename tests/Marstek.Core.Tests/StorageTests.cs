using Marstek.Core;

namespace Marstek.Core.Tests;

public sealed class StorageTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("marstek-tests").FullName;
    public void Dispose() => Directory.Delete(_folder, true);

    [Fact]
    public void Settings_round_trip()
    {
        var path = Path.Combine(_folder, "sub", "settings.json");
        var slot = new ScheduleSlot(2, new(1, 0), new(5, 30), 31, -800, true);
        new Settings { Host = "192.0.2.1", Schedule = [slot] }.Save(path);
        var loaded = Settings.Load(path);
        Assert.Equal("192.0.2.1", loaded.Host);
        Assert.Equal(slot, Assert.Single(loaded.Schedule));
    }

    [Fact]
    public void Broken_or_missing_settings_give_defaults()
    {
        var path = Path.Combine(_folder, "settings.json");
        Assert.Null(Settings.Load(path).Host);
        File.WriteAllText(path, "{ broken");
        Assert.Equal(30000, Settings.Load(path).Port);
    }

    [Fact]
    public void History_spans_days_and_skips_broken_lines()
    {
        var store = new HistoryStore(_folder);
        var t = new DateTimeOffset(2026, 1, 1, 23, 59, 0, TimeSpan.Zero);
        store.Append(new(t, 41.5, -206, null, 0));
        store.Append(new(t.AddMinutes(2), 40, 1, 2, 3));
        File.AppendAllText(Path.Combine(_folder, "2026-01-02.csv"), "2026-01-02T00:0");
        var all = store.Load(t.AddHours(-1), t.AddHours(1));
        Assert.Equal(new HistoryPoint(t, 41.5, -206, null, 0), all[0]);
        Assert.Equal(2, all.Count);
        Assert.Single(store.Load(t.AddMinutes(1), t.AddHours(1)));
    }

    [Fact]
    public void Energy_splits_charge_and_discharge_and_skips_gaps()
    {
        var t = new DateTimeOffset(2026, 1, 2, 0, 0, 0, TimeSpan.Zero);
        HistoryPoint At(double minutes, double? watts) => new(t.AddMinutes(minutes), 50, watts, null, null);
        var (charged, discharged) = HistoryPoint.Energy(
            [At(0, -1200), At(3, -1200), At(4, null), At(5, 600), At(8, 600), At(60, 600), At(63, 600)]);
        Assert.Equal(60, charged, 3);
        Assert.Equal(60, discharged, 3);
        Assert.Equal((0, 0), HistoryPoint.Energy([]));
    }
}
