namespace Marstek.Core;

public sealed record DeviceInfo(string Model, int Firmware, string Host, int Port)
{
    public bool SupportsUps => Firmware >= 150;
}

/// <summary>Reply to ES.GetStatus. A field the station did not send is null.</summary>
public sealed record EnergyStatus(
    double? Soc, double? CapacityWh, double? SolarW, double? GridW, double? BackupW,
    double? GridOutputWh, double? GridInputWh, double? LoadWh)
{
    public double? StoredWh => Soc / 100 * CapacityWh;

    /// <summary>
    /// Power leaving the battery: positive while discharging, negative while charging.
    /// Derived from the outputs because some firmware omits bat_power. Ignores conversion losses.
    /// </summary>
    public double? BatteryOutW =>
        GridW is null && BackupW is null ? null : (GridW ?? 0) + (BackupW ?? 0) - (SolarW ?? 0);

    /// <summary>The same reading when the grid feeds the backup output directly, which the station reports as 0 W from the grid.</summary>
    public EnergyStatus FedFromGrid() => this with { GridW = -BackupW };
}

public sealed record MeterStatus(bool Connected, double? TotalW);

/// <summary>One line of the weekly schedule. Bit 0 of <paramref name="Days"/> is Monday.</summary>
public sealed record ScheduleSlot(int Index, TimeOnly Start, TimeOnly End, int Days, int Watts, bool Enabled);

public sealed record Snapshot(DateTimeOffset Time, EnergyStatus Energy, string? Mode, MeterStatus? Meter);

public class StationException(string message, Exception? inner = null) : Exception(message, inner);

public sealed class StationTimeoutException(string method)
    : StationException($"Станція не відповіла на {method}.");
