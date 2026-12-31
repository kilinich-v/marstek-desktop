using System.Globalization;

namespace Marstek.Desktop;

/// <summary>Ukrainian wording for readings. A missing value is shown as a dash.</summary>
internal static class Display
{
    public static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("uk-UA");
    private const double IdleWatts = 5;

    /// <summary>1 while the battery charges, -1 while it discharges, 0 when idle or unknown.</summary>
    public static int Direction(double? outW) => outW switch { > IdleWatts => -1, < -IdleWatts => 1, _ => 0 };

    public static string Percent(double? v) => v is { } x ? $"{x.ToString("0", Culture)} %" : "–";
    public static string Watts(double? v) => v is { } x ? $"{x.ToString("#,0", Culture)} Вт" : "–";
    public static string KiloWattHours(double? wh) => wh is { } x ? $"{(x / 1000).ToString("0.00", Culture)} кВт·год" : "–";

    public static string Battery(double? outW) => outW switch
    {
        null => "Потужність: –",
        > IdleWatts => $"▼ Розряд: {Watts(outW)}",
        < -IdleWatts => $"▲ Заряджання: {Watts(-outW)}",
        _ => "Очікування: 0 Вт",
    };

    public static string Mode(string? mode) => mode switch
    {
        null => "–",
        "Auto" => "Авто",
        "AI" => "AI",
        "Manual" => "Розклад",
        "Passive" => "Задана потужність",
        "UPS" => "UPS",
        _ => mode,
    };

    public static string Command(int watts) => watts switch
    {
        0 => "утримувати 0 Вт",
        < 0 => $"заряджати {Watts(-watts)}",
        _ => $"розряджати {Watts(watts)}",
    };
}
