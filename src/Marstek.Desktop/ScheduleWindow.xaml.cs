using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Marstek.Core;

namespace Marstek.Desktop;

public partial class ScheduleWindow : Window
{
    private static readonly string[] DayNames = ["Пн", "Вт", "Ср", "Чт", "Пт", "Сб", "Нд"];
    private readonly IReadOnlyList<ScheduleSlot> _sent;
    private readonly List<ToggleButton> _days = [];

    public ScheduleWindow(IReadOnlyList<ScheduleSlot> sent)
    {
        InitializeComponent();
        _sent = sent;
        foreach (var name in DayNames)
        {
            var day = new ToggleButton { Content = name, Width = 46, Margin = new(0, 0, 6, 0), Padding = new(0, 5, 0, 5) };
            _days.Add(day);
            DaysPanel.Children.Add(day);
        }
        for (var i = 1; i <= ModeCommand.SlotCount; i++) SlotBox.Items.Add(i);
        SlotBox.SelectedIndex = 0;
    }

    public ScheduleSlot? Slot { get; private set; }

    private void OnSlotChanged(object sender, SelectionChangedEventArgs e)
    {
        var sent = _sent.FirstOrDefault(s => s.Index == SlotBox.SelectedIndex);
        SourceText.Text = sent is null
            ? "Станція не повідомляє свій розклад. Цей період ще не надсилали з ПК, тож він може бути вже зайнятий у телефоні."
            : "Показано те, що востаннє надіслано з ПК. Зміни, зроблені в телефоні, тут не видно.";
        var slot = sent ?? new ScheduleSlot(SlotBox.SelectedIndex, new(1, 0), new(6, 0), 127, 0, true);
        EnabledBox.IsChecked = slot.Enabled;
        StartBox.Text = slot.Start.ToString("HH:mm", CultureInfo.InvariantCulture);
        EndBox.Text = slot.End.ToString("HH:mm", CultureInfo.InvariantCulture);
        for (var i = 0; i < _days.Count; i++) _days[i].IsChecked = (slot.Days >> i & 1) == 1;
        DirectionBox.SelectedIndex = slot.Watts <= 0 ? 0 : 1;
        WattsBox.Text = sent is null ? "" : Math.Abs(slot.Watts).ToString();
        ErrorText.Text = "";
    }

    private void OnSend(object sender, RoutedEventArgs e)
    {
        if (!TryTime(StartBox.Text, out var start) || !TryTime(EndBox.Text, out var end))
        {
            ErrorText.Text = "Введіть час у форматі 08:30.";
            return;
        }
        // Switching a slot off does not need a power value.
        var watts = 0;
        var powerMissing = EnabledBox.IsChecked != true && WattsBox.Text.Trim().Length == 0;
        if (!powerMissing && (!int.TryParse(WattsBox.Text, out watts) || watts < 0))
        {
            ErrorText.Text = "Введіть потужність цілим додатним числом.";
            return;
        }
        var days = _days.Select((d, i) => d.IsChecked == true ? 1 << i : 0).Sum();
        var slot = new ScheduleSlot(SlotBox.SelectedIndex, start, end, days, DirectionBox.SelectedIndex == 0 ? -watts : watts, EnabledBox.IsChecked == true);
        try { ModeCommand.Manual(slot); }
        catch (ArgumentException ex)
        {
            ErrorText.Text = ex.Message.Split(" (Parameter")[0];
            return;
        }
        Slot = slot;
        DialogResult = true;
    }

    private static bool TryTime(string text, out TimeOnly time) =>
        TimeOnly.TryParseExact(text.Trim(), ["HH:mm", "H:mm"], CultureInfo.InvariantCulture, DateTimeStyles.None, out time);
}
