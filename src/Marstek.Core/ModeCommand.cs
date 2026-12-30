using System.Globalization;
using System.Text.Json.Nodes;

namespace Marstek.Core;

/// <summary>A validated ES.SetMode configuration. Negative power charges, positive discharges.</summary>
public sealed class ModeCommand
{
    public const int MaxWatts = 2500;
    public const int SlotCount = 10;
    public static readonly TimeSpan MaxPassiveDuration = TimeSpan.FromHours(24);

    private readonly string _configName;
    private readonly JsonObject _config;

    private ModeCommand(string mode, string configName, JsonObject config)
    {
        Mode = mode;
        _configName = configName;
        _config = config;
    }

    public string Mode { get; }

    public static ModeCommand Auto() => new("Auto", "auto_cfg", new() { ["enable"] = 1 });
    public static ModeCommand Ai() => new("AI", "ai_cfg", new() { ["enable"] = 1 });
    public static ModeCommand Ups() => new("UPS", "ups_cfg", new() { ["enable"] = 1 });

    public static ModeCommand Passive(int watts, TimeSpan duration)
    {
        CheckWatts(watts);
        if (duration < TimeSpan.FromMinutes(1) || duration > MaxPassiveDuration)
            throw new ArgumentOutOfRangeException(nameof(duration), "Тривалість має бути від 1 хвилини до 24 годин.");
        return new("Passive", "passive_cfg", new() { ["power"] = watts, ["cd_time"] = (int)duration.TotalSeconds });
    }

    public static ModeCommand Manual(ScheduleSlot slot)
    {
        CheckWatts(slot.Watts);
        if (slot.Index is < 0 or >= SlotCount)
            throw new ArgumentOutOfRangeException(nameof(slot), "Номер періоду має бути від 1 до 10.");
        if (slot.Days is < 0 or > 127 || slot.Enabled && slot.Days == 0)
            throw new ArgumentOutOfRangeException(nameof(slot), "Виберіть хоча б один день.");
        if (slot.Enabled && slot.End <= slot.Start)
            throw new ArgumentException("Кінець має бути пізніше за початок. Для періоду через північ створіть два періоди.");
        return new("Manual", "manual_cfg", new()
        {
            ["time_num"] = slot.Index,
            ["start_time"] = slot.Start.ToString("HH:mm", CultureInfo.InvariantCulture),
            ["end_time"] = slot.End.ToString("HH:mm", CultureInfo.InvariantCulture),
            ["week_set"] = slot.Days,
            ["power"] = slot.Watts,
            ["enable"] = slot.Enabled ? 1 : 0,
        });
    }

    internal JsonObject ToParams() => new()
    {
        ["id"] = 0,
        ["config"] = new JsonObject { ["mode"] = Mode, [_configName] = _config.DeepClone() },
    };

    private static void CheckWatts(int watts)
    {
        if (watts is < -MaxWatts or > MaxWatts)
            throw new ArgumentOutOfRangeException(nameof(watts), $"Потужність не може перевищувати {MaxWatts} Вт.");
    }
}
