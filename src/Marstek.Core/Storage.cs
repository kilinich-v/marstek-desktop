using System.Globalization;
using System.Text.Json;

namespace Marstek.Core;

public sealed class Settings
{
    public string? Host { get; set; }
    public int Port { get; set; } = MarstekClient.DefaultPort;
    public bool TrayHintShown { get; set; }

    /// <summary>Slots last sent from this app. The station does not report its schedule.</summary>
    public List<ScheduleSlot> Schedule { get; set; } = [];

    public static Settings Load(string path)
    {
        try { return JsonSerializer.Deserialize<Settings>(File.ReadAllText(path)) ?? new(); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return new(); }
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temp, path, overwrite: true);
    }
}

public sealed record HistoryPoint(DateTimeOffset Time, double? Soc, double? BatteryW, double? GridW, double? BackupW)
{
    /// <summary>The grid fed the backup output directly. Worked out by <see cref="Bypass"/>, not stored.</summary>
    public bool FromGrid { get; init; }

    /// <summary>Readings further apart than this have a gap between them: nothing is known about that time.</summary>
    public static readonly TimeSpan MaxGap = TimeSpan.FromMinutes(5);

    /// <summary>Energy that went into and out of the battery while readings were being recorded.</summary>
    public static (double ChargedWh, double DischargedWh) Energy(IReadOnlyList<HistoryPoint> points)
    {
        var (charged, discharged) = (0d, 0d);
        for (var i = 1; i < points.Count; i++)
        {
            var span = points[i].Time - points[i - 1].Time;
            if (span > MaxGap || points[i - 1].BatteryW is not { } a || points[i].BatteryW is not { } b) continue;
            var half = span.TotalHours / 2;
            charged += (Math.Max(0, -a) + Math.Max(0, -b)) * half;
            discharged += (Math.Max(0, a) + Math.Max(0, b)) * half;
        }
        return (charged, discharged);
    }
}

/// <summary>One CSV file per UTC day, one line per reading.</summary>
public sealed class HistoryStore(string folder)
{
    private const string Header = "time_utc,soc_percent,battery_w,grid_w,backup_w";

    public void Append(HistoryPoint p)
    {
        Directory.CreateDirectory(folder);
        var file = FileFor(p.Time.UtcDateTime);
        var line = string.Join(',', p.Time.UtcDateTime.ToString("s", CultureInfo.InvariantCulture) + "Z",
            Format(p.Soc), Format(p.BatteryW), Format(p.GridW), Format(p.BackupW));
        File.AppendAllLines(file, File.Exists(file) ? [line] : [Header, line]);
    }

    public IReadOnlyList<HistoryPoint> Load(DateTimeOffset from, DateTimeOffset to)
    {
        var points = new List<HistoryPoint>();
        for (var day = from.UtcDateTime.Date; day <= to.UtcDateTime.Date; day = day.AddDays(1))
        {
            var file = FileFor(day);
            if (!File.Exists(file)) continue;
            points.AddRange(File.ReadLines(file).Select(Parse).OfType<HistoryPoint>().Where(p => p.Time >= from && p.Time <= to));
        }
        return points;
    }

    private string FileFor(DateTime utc) =>
        Path.Combine(folder, utc.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".csv");

    private static HistoryPoint? Parse(string line)
    {
        var f = line.Split(',');
        return f.Length == 5 && DateTimeOffset.TryParse(f[0], CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time)
            ? new(time, Number(f[1]), Number(f[2]), Number(f[3]), Number(f[4]))
            : null;
    }

    private static string Format(double? v) => v?.ToString("0.#", CultureInfo.InvariantCulture) ?? "";

    private static double? Number(string s) =>
        double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;
}
