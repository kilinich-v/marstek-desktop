using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Marstek.Core;

namespace Marstek.Desktop;

public partial class MainWindow : Window
{
    private readonly string _settingsPath;
    private readonly string _historyFolder;
    private readonly Settings _settings;
    private readonly HistoryStore _history;
    private readonly TrayIcon _tray;
    private StationMonitor? _monitor;
    private bool _exiting;
    private int _rangeHours = 24;
    private IInputElement? _drawerOpener;
    private bool _drawerOpen;
    private bool? _live;
    private AnimationClock? _pulse;
    private bool _fromGrid;

    public MainWindow(string dataFolder)
    {
        InitializeComponent();
        _settingsPath = Path.Combine(dataFolder, "settings.json");
        _historyFolder = Path.Combine(dataFolder, "history");
        _settings = Settings.Load(_settingsPath);
        _history = new(_historyFolder);
        _tray = new(ShowFromTray, () => _ = RefreshAsync(), Exit);
        HostBox.Text = _settings.Host;
        PortBox.Text = _settings.Port.ToString();
        AutostartBox.IsChecked = Autostart.IsEnabled;
        PinBox.IsChecked = TrayPin.IsPinned;
        // Checked and Unchecked, unlike Click, also fire for screen readers.
        AutostartBox.Checked += OnAutostart;
        AutostartBox.Unchecked += OnAutostart;
        PinBox.Checked += OnPin;
        PinBox.Unchecked += OnPin;
        Loaded += (_, _) => PlayEntrance();
        IsVisibleChanged += (_, _) =>
        {
            ShowLive(_live);
            if (_monitor is not null) _monitor.Fast = IsVisible;
        };
    }

    public async void Start()
    {
        DrawHistory(animate: true);
        if (string.IsNullOrWhiteSpace(_settings.Host)) await FindAsync();
        else Connect(_settings.Host, _settings.Port);
    }

    public void ShowFromTray()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        PlayEntrance();
        DrawHistory(animate: true);
    }

    public void DisposeTray() => _tray.Dispose();

    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        if (WindowState == WindowState.Minimized) HideToTray();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_exiting)
        {
            e.Cancel = true;
            HideToTray();
        }
        base.OnClosing(e);
    }

    private void HideToTray()
    {
        Hide();
        if (_settings.TrayHintShown) return;
        _tray.Notify("Marstek працює в треї", "Щоб закрити додаток, виберіть «Вийти» в меню іконки.");
        _settings.TrayHintShown = true;
        SaveSettings();
    }

    private void Exit()
    {
        _exiting = true;
        _monitor?.Dispose();
        Application.Current.Shutdown();
    }

    private void Connect(string host, int port)
    {
        _monitor?.Dispose();
        var monitor = new StationMonitor(new MarstekClient(host, port)) { Fast = IsVisible };
        monitor.Polled += ok => { if (monitor == _monitor) OnPolled(monitor, ok); };
        _monitor = monitor;
        SetStatus($"Підключення до {host}…");
        RefreshButton.IsEnabled = true;
        ControlPanel.IsEnabled = false;
        _ = monitor.RunAsync();
    }

    private void OnPolled(StationMonitor monitor, bool ok)
    {
        if (monitor.Device is { } device)
        {
            DeviceText.Text = $"Marstek {device.Model}, прошивка {device.Firmware}";
            UpsButton.IsEnabled = device.SupportsUps;
            UpsButton.ToolTip = device.SupportsUps ? null : "Потрібна прошивка 150 або новіша";
        }
        ControlPanel.IsEnabled = ok;

        var last = monitor.Last;
        var stale = !ok;
        SetStatus(ok
            ? $"На зв’язку, оновлено о {last!.Time:HH:mm:ss}"
            : $"{monitor.Error} {(last is null ? "Перевірте IP і чи ввімкнено Local API." : $"Останні дані о {last.Time:HH:mm:ss}.")}");

        // The file keeps what the station said. What it means is worked out on reading.
        string? historyError = null;
        if (ok)
        {
            var raw = last!.Energy;
            try { _history.Append(new(last.Time, raw.Soc, raw.BatteryOutW, raw.GridW, raw.BackupW)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { historyError = e.Message; }
            _fromGrid = IsFedFromGrid(last);
        }
        var energy = _fromGrid ? last?.Energy.FedFromGrid() : last?.Energy;
        SocText.Text = Display.Percent(energy?.Soc);
        SocBar.Show(energy?.Soc ?? 0, stale ? 0 : energy?.BatteryOutW ?? 0);
        Scene.Show(energy, stale, _fromGrid);
        StoredText.Text = energy is null ? "" : $"{Display.KiloWattHours(energy.StoredWh)} з {Display.KiloWattHours(energy.CapacityWh)}";
        var battery = _fromGrid ? "Очікування, будинок живиться від мережі" : Display.Battery(energy?.BatteryOutW);
        FlowText.Text = energy is null ? "" : battery;
        // Same colours as in the chart.
        FlowText.Foreground = (Brush)FindResource(Display.Direction(energy?.BatteryOutW) switch { > 0 => "ChargingBrush", < 0 => "DischargingBrush", _ => "MutedBrush" });
        ShowLive(ok);
        ModeText.Text = Display.Mode(last?.Mode);
        foreach (var (button, mode) in new[] { (AutoButton, "Auto"), (AiButton, "AI"), (UpsButton, "UPS"), (ManualButton, "Manual") })
            button.Tag = last?.Mode == mode ? "active" : null;

        _tray.Update(energy?.Soc, stale, energy is null
            ? "Marstek: немає зв’язку"
            : $"Marstek {Display.Percent(energy.Soc)}, {Display.KiloWattHours(energy.StoredWh)}\n{battery}"
              + (stale ? $"\nНемає зв’язку з {last!.Time:HH:mm}" : ""));

        if (!ok) return;
        if (historyError is not null) SetStatus(StatusText.Text + $". Історію не записано: {historyError}");
        if (IsVisible) DrawHistory();
    }

    private bool IsFedFromGrid(Snapshot last)
    {
        try { return LoadHistory(last.Time, last.Time) is [.., { FromGrid: true }]; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    private List<HistoryPoint> LoadHistory(DateTimeOffset from, DateTimeOffset to)
    {
        // Earlier readings are needed to judge the first ones. The file has whole seconds.
        var points = Bypass.Mark(_history.Load(from.AddHours(-6), to), _monitor?.Last?.Energy.CapacityWh ?? 5120);
        return [.. points.Where(p => p.Time >= from.AddSeconds(-1))];
    }

    private void DrawHistory(bool animate = false)
    {
        var hours = _rangeHours;
        var now = DateTimeOffset.Now;
        try { Chart.Show(LoadHistory(now.AddHours(-hours), now), now.AddHours(-hours), now, animate); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { SetStatus($"Не вдалося прочитати історію: {e.Message}"); }
    }

    private async Task RefreshAsync()
    {
        if (_monitor is null) return;
        RefreshButton.IsEnabled = false;
        var spin = StartEndless(RefreshSpin, RotateTransform.AngleProperty, new(0, 360, TimeSpan.FromMilliseconds(900)));
        try { await _monitor.RefreshAsync(); }
        catch (OperationCanceledException) { }
        finally
        {
            StopEndless(RefreshSpin, RotateTransform.AngleProperty, ref spin);
            RefreshButton.IsEnabled = true;
        }
    }

    private async Task FindAsync()
    {
        FindButton.IsEnabled = false;
        SetStatus("Шукаю станцію в мережі…");
        try
        {
            if (!TryReadPort(out var port)) return;
            var found = await Discovery.FindAsync(port);
            if (found.Count == 0)
            {
                SetStatus("Станцію не знайдено. Увімкніть Local API у застосунку Marstek або введіть IP вручну.");
                return;
            }
            HostBox.Text = found[0].Host;
            SaveAndConnect(found[0].Host, port);
        }
        finally { FindButton.IsEnabled = true; }
    }

    private bool TryReadPort(out int port)
    {
        if (int.TryParse(PortBox.Text, out port) && port is > 0 and <= 65535) return true;
        SetStatus("Порт має бути числом від 1 до 65535.");
        return false;
    }

    private void SaveAndConnect(string host, int port)
    {
        _settings.Host = host;
        _settings.Port = port;
        SaveSettings();
        Connect(host, port);
    }

    private void SaveSettings()
    {
        try { _settings.Save(_settingsPath); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { SetStatus($"Налаштування не збережено: {e.Message}"); }
    }

    /// <summary>Asks for confirmation, sends the command and reads the result back.</summary>
    private async Task<bool> ApplyAsync(Func<ModeCommand> create, string question)
    {
        if (_monitor is not { } monitor) return false;
        ModeCommand command;
        try { command = create(); }
        catch (ArgumentException e)
        {
            CommandText.Text = FirstLine(e.Message);
            return false;
        }
        if (!ConfirmWindow.Ask(this, question)) return false;

        ControlPanel.IsEnabled = false;
        CommandText.Text = "Надсилаю команду…";
        var sent = false;
        try
        {
            await monitor.Client.SetModeAsync(command);
            sent = true;
            CommandText.Text = $"Станція прийняла режим «{Display.Mode(command.Mode)}» о {DateTime.Now:HH:mm:ss}.";
        }
        catch (StationTimeoutException) { CommandText.Text = "Станція не підтвердила команду. Перевірте режим вище, перш ніж повторювати."; }
        catch (StationException e) { CommandText.Text = $"Режим не змінено. {e.Message}"; }
        finally { ControlPanel.IsEnabled = true; }
        // The result stays readable on the main screen after the panel is closed.
        ResultText.Text = CommandText.Text;
        ResultText.Visibility = Visibility.Visible;
        await RefreshAsync();
        return sent;
    }

    // ArgumentException appends the parameter name to its message.
    private static string FirstLine(string message)
    {
        var end = message.IndexOf(" (Parameter", StringComparison.Ordinal);
        return end < 0 ? message : message[..end];
    }

    private async void OnRefresh(object sender, RoutedEventArgs e) => await RefreshAsync();
    private async void OnFind(object sender, RoutedEventArgs e) => await FindAsync();
    private async void OnAuto(object sender, RoutedEventArgs e) => await ApplyAsync(ModeCommand.Auto, "Перемкнути станцію в режим «Авто»?");
    private async void OnAi(object sender, RoutedEventArgs e) => await ApplyAsync(ModeCommand.Ai, "Перемкнути станцію в режим «AI»?");
    private async void OnUps(object sender, RoutedEventArgs e) => await ApplyAsync(ModeCommand.Ups, "Перемкнути станцію в режим «UPS»?");

    private async void OnPassive(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(WattsBox.Text, out var watts) || watts < 0 || !int.TryParse(MinutesBox.Text, out var minutes))
        {
            CommandText.Text = "Введіть потужність і тривалість цілими додатними числами.";
            return;
        }
        if (ChargeChoice.IsChecked == true) watts = -watts;
        await ApplyAsync(() => ModeCommand.Passive(watts, TimeSpan.FromMinutes(minutes)),
            $"Перемкнути станцію на задану потужність: {Display.Command(watts)} протягом {minutes} хв?");
    }

    private async void OnSchedule(object sender, RoutedEventArgs e)
    {
        var dialog = new ScheduleWindow(_settings.Schedule) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        var slot = dialog.Slot!;
        var action = slot.Enabled
            ? $"Період {slot.Index + 1}: {slot.Start:HH:mm}–{slot.End:HH:mm}, {Display.Command(slot.Watts)}."
            : $"Період {slot.Index + 1} буде вимкнено.";
        if (!await ApplyAsync(() => ModeCommand.Manual(slot),
            $"{action}\n\nСтанція перейде в режим «Розклад», а період {slot.Index + 1}, заданий у телефоні, буде замінено. Продовжити?")) return;
        _settings.Schedule.RemoveAll(s => s.Index == slot.Index);
        _settings.Schedule.Add(slot);
        SaveSettings();
    }

    private void OnConnect(object sender, RoutedEventArgs e)
    {
        var host = HostBox.Text.Trim();
        if (host.Length == 0) SetStatus("Введіть IP станції.");
        else if (TryReadPort(out var port)) SaveAndConnect(host, port);
    }

    private void OnRangeChanged(object sender, RoutedEventArgs e)
    {
        _rangeHours = int.Parse((string)((RadioButton)sender).Tag);
        if (IsInitialized) DrawHistory(animate: true);
    }

    private void OnOpenHistory(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(_historyFolder);
        Process.Start(new ProcessStartInfo(_historyFolder) { UseShellExecute = true });
    }

    private void OnAutostart(object sender, RoutedEventArgs e) => Autostart.IsEnabled = AutostartBox.IsChecked == true;

    private void OnPin(object sender, RoutedEventArgs e)
    {
        var wanted = PinBox.IsChecked == true;
        if (wanted == TrayPin.IsPinned || TrayPin.TrySet(wanted)) return;
        PinBox.IsChecked = TrayPin.IsPinned;
        MessageBox.Show(this,
            "Windows не дозволила змінити показ іконки. Натисніть стрілку ^ біля годинника й перетягніть іконку на панель завдань.",
            "Іконка в треї", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void SetStatus(string text)
    {
        StatusText.Text = text;
        ConnectionText.Text = text;
    }

    private void ShowLive(bool? live)
    {
        _live = live;
        if (live is null) return;
        StatusDot.Fill = new SolidColorBrush(live == true ? Color.FromRgb(0x2f, 0xd4, 0x67) : Color.FromRgb(0xeb, 0x62, 0x63));
        // An endless animation keeps the renderer awake, so it stops in the tray.
        if (live != true || !IsVisible) StopEndless(StatusDot, OpacityProperty, ref _pulse);
        else _pulse ??= StartEndless(StatusDot, OpacityProperty, new(1, 0.35, TimeSpan.FromMilliseconds(1100)) { AutoReverse = true });
    }

    private void PlayEntrance()
    {
        FrameworkElement[] cards = [Scene, ChargeCard, ModeButton, ChartCard];
        for (var i = 0; i < cards.Length; i++)
        {
            var shift = new TranslateTransform();
            cards[i].RenderTransform = shift;
            Animate(cards[i], OpacityProperty, 1, 350, from: 0, delay: i * 70);
            Animate(shift, TranslateTransform.YProperty, 0, 450, from: 24, delay: i * 70);
        }
    }

    /// <summary>Keeps the picture close to its own shape, so that no part of the scene is cut off.</summary>
    private void OnOverviewSized(object sender, SizeChangedEventArgs e)
    {
        const double cardWidth = 336, tallest = 1.6, widest = 1.95;
        var room = Math.Max(0, Overview.ActualWidth - cardWidth);
        SceneRow.MaxHeight = Math.Max(200, room / tallest);
        SceneColumn.Width = new GridLength(Math.Min(room, Overview.ActualHeight * widest));
    }

    private void OnOpenMode(object sender, RoutedEventArgs e) => OpenDrawer("Режим", ModePanel, (IInputElement)sender);
    private void OnOpenSettings(object sender, RoutedEventArgs e) => OpenDrawer("Налаштування", SettingsPanel, (IInputElement)sender);

    private void OpenDrawer(string title, UIElement panel, IInputElement opener)
    {
        _drawerOpener = opener;
        _drawerOpen = true;
        DrawerTitle.Text = title;
        ModePanel.Visibility = panel == ModePanel ? Visibility.Visible : Visibility.Collapsed;
        SettingsPanel.Visibility = panel == SettingsPanel ? Visibility.Visible : Visibility.Collapsed;
        Overlay.Visibility = Visibility.Visible;
        Animate(Scrim, OpacityProperty, 1, 200, from: 0);
        Animate(DrawerSlide, TranslateTransform.XProperty, 0, 280, from: Drawer.Width);
        CloseButton.Focus();
    }

    private void CloseDrawer()
    {
        _drawerOpen = false;
        Animate(Scrim, OpacityProperty, 0, 180);
        Animate(DrawerSlide, TranslateTransform.XProperty, Drawer.Width, 200, done: () => { if (!_drawerOpen) Overlay.Visibility = Visibility.Collapsed; });
        _drawerOpener?.Focus();
    }

    private void OnCloseDrawer(object sender, RoutedEventArgs e) => CloseDrawer();
    private void OnScrimClick(object sender, MouseButtonEventArgs e) => CloseDrawer();

    private void OnOverlayKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        CloseDrawer();
    }

    private static AnimationClock? StartEndless(IAnimatable target, DependencyProperty property, DoubleAnimation animation)
    {
        if (!SystemParameters.ClientAreaAnimation) return null;
        animation.RepeatBehavior = RepeatBehavior.Forever;
        var clock = animation.CreateClock();
        target.ApplyAnimationClock(property, clock);
        return clock;
    }

    /// <summary>Stops the clock itself. One that is only detached keeps ticking, and using the CPU, until it is collected.</summary>
    private static void StopEndless(IAnimatable target, DependencyProperty property, ref AnimationClock? clock)
    {
        clock?.Controller?.Stop();
        target.ApplyAnimationClock(property, null);
        clock = null;
    }

    /// <summary>Animates a property, or sets it at once when animations are turned off in Windows.</summary>
    private static void Animate(IAnimatable target, DependencyProperty property, double to, double milliseconds,
        double? from = null, double delay = 0, Action? done = null)
    {
        if (!SystemParameters.ClientAreaAnimation)
        {
            target.BeginAnimation(property, null);
            ((DependencyObject)target).SetValue(property, to);
            done?.Invoke();
            return;
        }
        var animation = new DoubleAnimation
        {
            From = from, To = to, Duration = TimeSpan.FromMilliseconds(milliseconds), BeginTime = TimeSpan.FromMilliseconds(delay),
            EasingFunction = new CubicEase(),
        };
        if (done is not null) animation.Completed += (_, _) => done();
        target.BeginAnimation(property, animation);
        // A delayed animation would otherwise show the final value until it begins.
        if (delay > 0 && from is { } start)
            target.BeginAnimation(property, new DoubleAnimationUsingKeyFrames
            {
                KeyFrames =
                {
                    new DiscreteDoubleKeyFrame(start, TimeSpan.Zero),
                    new DiscreteDoubleKeyFrame(start, TimeSpan.FromMilliseconds(delay)),
                    new EasingDoubleKeyFrame(to, TimeSpan.FromMilliseconds(delay + milliseconds), new CubicEase()),
                },
            });
    }
}
