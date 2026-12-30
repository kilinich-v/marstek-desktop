using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Marstek.Core;

namespace Marstek.Desktop;

/// <summary>Two stacked line plots over one time axis: charge in percent, battery power in watts.</summary>
public sealed class HistoryChart : FrameworkElement
{
    private const double Left = 56, Right = 12, TitleHeight = 22, AxisHeight = 22, Gap = 14;
    private static readonly TimeSpan MaxGap = TimeSpan.FromMinutes(5);
    private static readonly CultureInfo Uk = CultureInfo.GetCultureInfo("uk-UA");

    private IReadOnlyList<HistoryPoint> _points = [];
    private DateTimeOffset _from, _to;
    private Point? _mouse;

    public HistoryChart()
    {
        MouseMove += (_, e) => { _mouse = e.GetPosition(this); InvalidateVisual(); };
        MouseLeave += (_, _) => { _mouse = null; InvalidateVisual(); };
        ClipToBounds = true;
    }

    public void Show(IReadOnlyList<HistoryPoint> points, DateTimeOffset from, DateTimeOffset to)
    {
        (_points, _from, _to) = (points, from, to);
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
        var line = Pen(dark ? "#338ced" : "#257de0", 2);

        var plotHeight = (ActualHeight - 2 * TitleHeight - Gap - AxisHeight) / 2;
        var width = ActualWidth - Left - Right;
        var soc = new Rect(Left, TitleHeight, width, plotHeight);
        var power = new Rect(Left, soc.Bottom + Gap + TitleHeight, width, plotHeight);

        Text(dc, "Заряд, %", 0, 0, ink, 12);
        Text(dc, "Потужність батареї, Вт (вище нуля – розряд, нижче – заряджання)", 0, soc.Bottom + Gap, ink, 12);

        var values = _points.Where(p => p.BatteryW is not null).Select(p => p.BatteryW!.Value).ToList();
        var (low, high, step) = Scale(values);
        Plot(dc, soc, 0, 100, 50, p => p.Soc, grid, axis, line, muted);
        Plot(dc, power, low, high, step, p => p.BatteryW, grid, axis, line, muted);
        TimeAxis(dc, power, muted);

        if (_points.Count == 0)
        {
            Text(dc, "Дані з’являться після перших опитувань", soc.X + 12, soc.Y + soc.Height / 2 - 8, muted, 12);
            return;
        }
        Hover(dc, soc, power, low, high, ink, axis, line, dark);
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

    private void Plot(DrawingContext dc, Rect plot, double low, double high, double step,
        Func<HistoryPoint, double?> value, Pen grid, Pen axis, Pen line, Brush muted)
    {
        for (var v = low; v <= high + 0.001; v += step)
        {
            var y = Math.Round(Y(v, low, high, plot)) + 0.5;
            dc.DrawLine(v == 0 ? axis : grid, new(plot.X, y), new(plot.Right, y));
            var label = Format(v.ToString("#,0", Uk), muted, 11);
            dc.DrawText(label, new(plot.X - 8 - label.Width, y - label.Height / 2));
        }

        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            HistoryPoint? previous = null;
            foreach (var p in _points)
            {
                if (value(p) is not { } v) { previous = null; continue; }
                var at = new Point(X(p.Time, plot), Y(v, low, high, plot));
                // A gap in the data stays a gap; a lone reading still gets a visible dot.
                if (previous is null || p.Time - previous.Time > MaxGap)
                {
                    g.BeginFigure(at, false, false);
                    g.LineTo(new(at.X + 0.1, at.Y), true, true);
                }
                else g.LineTo(at, true, true);
                previous = p;
            }
        }
        geometry.Freeze();
        dc.PushClip(new RectangleGeometry(Rect.Inflate(plot, 2, 2)));
        dc.DrawGeometry(null, line, geometry);
        dc.Pop();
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

    private void Hover(DrawingContext dc, Rect soc, Rect power, double low, double high, Brush ink, Pen axis, Pen line, bool dark)
    {
        if (_mouse is not { } mouse || mouse.X < soc.X || mouse.X > soc.Right) return;
        var nearest = _points.MinBy(p => Math.Abs(X(p.Time, soc) - mouse.X))!;
        var x = X(nearest.Time, soc);
        if (Math.Abs(x - mouse.X) > 24) return;

        dc.DrawLine(axis, new(x, soc.Y), new(x, power.Bottom));
        var surface = Brush(dark ? "#2b2b2b" : "#ffffff");
        var ring = new Pen(surface, 2);
        if (nearest.Soc is { } s) dc.DrawEllipse(line.Brush, ring, new(x, Y(s, 0, 100, soc)), 5, 5);
        if (nearest.BatteryW is { } w) dc.DrawEllipse(line.Brush, ring, new(x, Y(w, low, high, power)), 5, 5);

        var text = Format($"{nearest.Time.ToLocalTime().ToString("dd.MM HH:mm", Uk)}\nЗаряд: {Display.Percent(nearest.Soc)}\n{Display.Battery(nearest.BatteryW)}", ink, 12);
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
