using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Marstek.Core;

namespace Marstek.Desktop;

/// <summary>Two stacked line plots over one time axis: charge in percent, battery power in watts.</summary>
public sealed class HistoryChart : FrameworkElement
{
    private const double Left = 56, Right = 12, TitleHeight = 22, AxisHeight = 22, Gap = 14;
    private static readonly CultureInfo Uk = CultureInfo.GetCultureInfo("uk-UA");

    private IReadOnlyList<HistoryPoint> _points = [];
    private DateTimeOffset _from, _to;
    private Point? _mouse;

    /// <summary>Share of the time axis already drawn, animated from 0 to 1.</summary>
    public static readonly DependencyProperty RevealProperty = DependencyProperty.Register(
        nameof(Reveal), typeof(double), typeof(HistoryChart), new FrameworkPropertyMetadata(1d, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Reveal { get => (double)GetValue(RevealProperty); set => SetValue(RevealProperty, value); }

    public HistoryChart()
    {
        MouseMove += (_, e) => { _mouse = e.GetPosition(this); InvalidateVisual(); };
        MouseLeave += (_, _) => { _mouse = null; InvalidateVisual(); };
        ClipToBounds = true;
    }

    public void Show(IReadOnlyList<HistoryPoint> points, DateTimeOffset from, DateTimeOffset to, bool animate)
    {
        (_points, _from, _to) = (points, from, to);
        if (animate && SystemParameters.ClientAreaAnimation)
            BeginAnimation(RevealProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(900)) { EasingFunction = new CubicEase() });
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize)); // receives the mouse everywhere
        if (ActualWidth < 200 || ActualHeight < 160) return;

        var dark = TryFindResource("TextFillColorPrimaryBrush") is SolidColorBrush b && b.Color.R > 128;
        var ink = Brush(dark ? "#efefef" : "#191919");
        var muted = Brush(dark ? "#9c9c9c" : "#666666");
        var grid = Pen(dark ? "#303030" : "#e7e7e7", 1);
        var axis = Pen(dark ? "#474747" : "#c2c2c2", 1);
        // One colour per battery state, the same in both plots.
        var states = new States(Pen(dark ? "#00a888" : "#00b894", 2), Pen(dark ? "#338ced" : "#257de0", 2), Pen(dark ? "#8b98a5" : "#77828c", 2));

        var plotHeight = (ActualHeight - 2 * TitleHeight - Gap - AxisHeight) / 2;
        var width = ActualWidth - Left - Right;
        var soc = new Rect(Left, TitleHeight, width, plotHeight);
        var power = new Rect(Left, soc.Bottom + Gap + TitleHeight, width, plotHeight);

        Text(dc, "Заряд, %", 0, 0, ink, 12);
        Text(dc, "Потужність батареї, Вт (вгору – заряджання, вниз – розряд)", 0, soc.Bottom + Gap, ink, 12);
        Legend(dc, states, ink);

        // Charging points up here, so both plots rise together. The stored sign is the opposite.
        var values = _points.Where(p => p.BatteryW is not null).Select(p => -p.BatteryW!.Value).ToList();
        var (low, high, step) = Scale(values);
        Grid(dc, soc, 0, 100, 50, grid, axis, muted);
        Grid(dc, power, low, high, step, grid, axis, muted);
        PlotCharge(dc, soc, states, muted);
        PlotPower(dc, power, low, high, states);
        TimeAxis(dc, power, muted);

        if (_points.Count == 0)
        {
            Text(dc, "Дані з’являться після перших опитувань", soc.X + 12, soc.Y + soc.Height / 2 - 8, muted, 12);
            return;
        }
        Hover(dc, soc, power, low, high, ink, axis, states, dark);
    }

    private static (double Low, double High, double Step) Scale(List<double> values)
    {
        var min = Math.Min(0, values.Count > 0 ? values.Min() : 0);
        var max = Math.Max(0, values.Count > 0 ? values.Max() : 0);
        if (max - min < 100) max = min + 100;
        double[] steps = [50, 100, 200, 250, 500, 1000, 2000];
        var step = steps.FirstOrDefault(s => (max - min) / s <= 3, 2500);
        return (Math.Floor(min / step) * step, Math.Ceiling(max / step) * step, step);
    }

    private double X(DateTimeOffset t, Rect plot) => plot.X + (t - _from) / (_to - _from) * plot.Width;
    private static double Y(double v, double low, double high, Rect plot) => plot.Bottom - (v - low) / (high - low) * plot.Height;

    private sealed record States(Pen Charging, Pen Discharging, Pen Idle)
    {
        public Pen Of(int direction) => direction > 0 ? Charging : direction < 0 ? Discharging : Idle;
    }

    private void Legend(DrawingContext dc, States states, Brush ink)
    {
        var (charged, discharged) = HistoryPoint.Energy(_points);
        var x = ActualWidth - Right;
        foreach (var (pen, name) in new[]
        {
            (states.Idle, "Очікування"),
            (states.Discharging, $"Розряд {Display.KiloWattHours(discharged)}"),
            (states.Charging, $"Заряджання {Display.KiloWattHours(charged)}"),
        })
        {
            var text = Format(name, ink, 12);
            x -= text.Width;
            dc.DrawText(text, new(x, 0));
            dc.DrawRoundedRectangle(pen.Brush, null, new Rect(x - 16, 4, 10, 10), 2, 2);
            x -= 34;
        }
    }

    private void Grid(DrawingContext dc, Rect plot, double low, double high, double step, Pen grid, Pen axis, Brush muted)
    {
        for (var v = low; v <= high + 0.001; v += step)
        {
            var y = Math.Round(Y(v, low, high, plot)) + 0.5;
            dc.DrawLine(v == 0 ? axis : grid, new(plot.X, y), new(plot.Right, y));
            var label = Format(Math.Abs(v).ToString("#,0", Uk), muted, 11);
            dc.DrawText(label, new(plot.X - 8 - label.Width, y - label.Height / 2));
        }
    }

    private void PushReveal(DrawingContext dc, Rect plot) =>
        dc.PushClip(new RectangleGeometry(new Rect(plot.X - 2, plot.Y - 2, (plot.Width + 4) * Reveal, plot.Height + 4)));

    /// <summary>Charge line, coloured by what the battery was doing. Gaps are bridged with a dashed line.</summary>
    private void PlotCharge(DrawingContext dc, Rect plot, States states, Brush muted)
    {
        PushReveal(dc, plot);
        Point At(HistoryPoint p) => new(X(p.Time, plot), Y(p.Soc!.Value, 0, 100, plot));
        var dashed = new Pen(muted, 1.5) { DashStyle = new DashStyle([3, 3], 0) };
        HistoryPoint? last = null;
        foreach (var run in Runs(p => p.Soc))
        {
            if (last is not null)
            {
                var (from, to) = (At(last), At(run[0]));
                dc.DrawLine(dashed, from, to);
                var label = Format("немає даних", muted, 11);
                if (to.X - from.X > label.Width + 24)
                    dc.DrawText(label, new((from.X + to.X - label.Width) / 2, Math.Min((from.Y + to.Y) / 2 + 5, plot.Bottom - label.Height)));
            }
            for (var i = 0; i < run.Count;)
            {
                var direction = Display.Direction(run[i].BatteryW);
                var end = i;
                while (end + 1 < run.Count && Display.Direction(run[end + 1].BatteryW) == direction) end++;
                // Up to the first reading of the next state, so that the line has no breaks.
                var points = run.Skip(i).Take(Math.Min(end + 1, run.Count - 1) - i + 1).Select(At).ToList();
                if (points.Count == 1) points.Add(new(points[0].X + 0.1, points[0].Y));
                var pen = states.Of(direction);
                dc.DrawGeometry(Fade(pen, plot.Y, plot.Bottom), null, Shape([new(points[0].X, plot.Bottom), .. points, new(points[^1].X, plot.Bottom)], true));
                dc.DrawGeometry(null, pen, Shape(points, false));
                i = end + 1;
            }
            last = run[^1];
        }
        dc.Pop();
    }

    /// <summary>Power around zero: the part above is charging, the part below is discharging.</summary>
    private void PlotPower(DrawingContext dc, Rect plot, double low, double high, States states)
    {
        var zero = Y(0, low, high, plot);
        var parts = new[]
        {
            (Pen: states.Charging, Area: new Rect(plot.X - 2, plot.Y - 2, plot.Width + 4, Math.Max(0, zero - plot.Y + 2)), Far: plot.Y),
            (Pen: states.Discharging, Area: new Rect(plot.X - 2, zero, plot.Width + 4, Math.Max(0, plot.Bottom - zero + 2)), Far: plot.Bottom),
        };
        PushReveal(dc, plot);
        foreach (var run in Runs(p => p.BatteryW))
        {
            var points = run.Select(p => new Point(X(p.Time, plot), Y(-p.BatteryW!.Value, low, high, plot))).ToList();
            // A lone reading still gets a visible mark.
            if (points.Count == 1) points.Add(new(points[0].X + 0.1, points[0].Y));
            var area = Shape([new(points[0].X, zero), .. points, new(points[^1].X, zero)], true);
            var line = Shape(points, false);
            foreach (var part in parts)
            {
                if (Math.Abs(part.Far - zero) < 1) continue;
                dc.PushClip(new RectangleGeometry(part.Area));
                dc.DrawGeometry(Fade(part.Pen, part.Far, zero), null, area);
                dc.DrawGeometry(null, part.Pen, line);
                dc.Pop();
            }
            for (var i = 0; i < run.Count; i++)
            {
                var first = i;
                while (i < run.Count && Display.Direction(run[i].BatteryW) == 0) i++;
                if (i - first > 1) dc.DrawLine(states.Idle, points[first], points[i - 1]);
            }
        }
        dc.Pop();
    }

    /// <summary>Fill that is strongest far from the axis and fades towards it.</summary>
    private static LinearGradientBrush Fade(Pen pen, double strong, double weak)
    {
        var color = ((SolidColorBrush)pen.Brush).Color;
        return new(color with { A = 120 }, color with { A = 30 }, new Point(0, strong), new Point(0, weak)) { MappingMode = BrushMappingMode.Absolute };
    }

    /// <summary>Splits the data where readings are missing, so a gap stays a gap.</summary>
    private IEnumerable<List<HistoryPoint>> Runs(Func<HistoryPoint, double?> value)
    {
        var run = new List<HistoryPoint>();
        foreach (var p in _points)
        {
            var known = value(p) is not null;
            if (run.Count > 0 && (!known || p.Time - run[^1].Time > HistoryPoint.MaxGap))
            {
                yield return run;
                run = [];
            }
            if (known) run.Add(p);
        }
        if (run.Count > 0) yield return run;
    }

    private static StreamGeometry Shape(IReadOnlyList<Point> points, bool filled)
    {
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(points[0], filled, filled);
            g.PolyLineTo([.. points.Skip(1)], true, true);
        }
        geometry.Freeze();
        return geometry;
    }

    private void TimeAxis(DrawingContext dc, Rect plot, Brush muted)
    {
        const int ticks = 6;
        var format = _to - _from > TimeSpan.FromDays(2) ? "dd.MM" : "HH:mm";
        for (var i = 0; i <= ticks; i++)
        {
            var label = Format((_from + (_to - _from) * ((double)i / ticks)).ToLocalTime().ToString(format, Uk), muted, 11);
            var x = Math.Min(plot.X + plot.Width * i / ticks - label.Width / 2, ActualWidth - label.Width);
            dc.DrawText(label, new(x, plot.Bottom + 5));
        }
    }

    private void Hover(DrawingContext dc, Rect soc, Rect power, double low, double high, Brush ink, Pen axis, States states, bool dark)
    {
        if (_mouse is not { } mouse || mouse.X < soc.X || mouse.X > soc.Right) return;
        var nearest = _points.MinBy(p => Math.Abs(X(p.Time, soc) - mouse.X))!;
        var x = X(nearest.Time, soc);
        if (Math.Abs(x - mouse.X) > 24) return;

        dc.DrawLine(axis, new(x, soc.Y), new(x, power.Bottom));
        var surface = Brush(dark ? "#2b2b2b" : "#ffffff");
        var ring = new Pen(surface, 2);
        var state = states.Of(Display.Direction(nearest.BatteryW)).Brush;
        if (nearest.Soc is { } s) dc.DrawEllipse(state, ring, new(x, Y(s, 0, 100, soc)), 5, 5);
        if (nearest.BatteryW is { } w) dc.DrawEllipse(state, ring, new(x, Y(-w, low, high, power)), 5, 5);

        var text = Format($"{nearest.Time.ToLocalTime().ToString("dd.MM HH:mm", Uk)}\nЗаряд: {Display.Percent(nearest.Soc)}\n{Display.Battery(nearest.BatteryW)}{(nearest.FromGrid ? $"\nБудинок від мережі: {Display.Watts(nearest.BackupW)}" : "")}", ink, 12);
        var box = new Rect(x + 12, soc.Y, text.Width + 16, text.Height + 12);
        if (box.Right > ActualWidth) box.X = x - 12 - box.Width;
        dc.DrawRoundedRectangle(surface, axis, box, 4, 4);
        dc.DrawText(text, new(box.X + 8, box.Y + 6));
    }

    private void Text(DrawingContext dc, string s, double x, double y, Brush brush, double size) =>
        dc.DrawText(Format(s, brush, size), new(x, y));

    private FormattedText Format(string s, Brush brush, double size) => new(s, Uk, FlowDirection.LeftToRight,
        new Typeface("Segoe UI"), size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);

    private static SolidColorBrush Brush(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }

    private static Pen Pen(string hex, double width)
    {
        var pen = new Pen(Brush(hex), width) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        pen.Freeze();
        return pen;
    }
}
