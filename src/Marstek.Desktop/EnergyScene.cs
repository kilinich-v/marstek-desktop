using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Marstek.Core;

namespace Marstek.Desktop;

/// <summary>Rendered 3D picture of the power line, battery and house, with energy running between them.</summary>
public sealed class EnergyScene : Animated
{
    private const double Idle = 5, SceneAspect = 16 / 9d;

    // Positions in the picture as shares of its size, printed by tools/Marstek.SceneRenderer.
    private static readonly Point[] GridRoute = [new(0.1061, 0.5313), new(0.1090, 0.7140), new(0.0365, 0.9388), new(0.4846, 0.8660), new(0.4664, 0.8327)];
    private static readonly Point[] HomeRoute = [new(0.4902, 0.8296), new(0.5100, 0.8624), new(0.7338, 0.8306), new(0.6932, 0.7951), new(0.6942, 0.6624)];
    // Past the battery: the grid feeds the house directly.
    private static readonly Point[] BypassRoute = [.. GridRoute.Take(4), .. HomeRoute.Skip(1)];
    private static readonly Point[] BatteryWindow = [new(0.4570, 0.7965), new(0.4999, 0.7913), new(0.4999, 0.6508), new(0.4567, 0.6542)];
    private static readonly Point PylonTop = new(0.1055, 0.18), BatteryTop = new(0.478, 0.60), HouseTop = new(0.838, 0.19);
    private static readonly Point[] Stars = 
    [
        new(0.338, 0.128), new(0.263, 0.281), new(0.596, 0.053), new(0.976, 0.167), new(0.070, 0.032), new(0.482, 0.069),
        new(0.964, 0.043), new(0.813, 0.113), new(0.481, 0.034), new(0.928, 0.049), new(0.033, 0.347), new(0.308, 0.051),
        new(0.344, 0.047), new(0.543, 0.089), new(0.254, 0.228), new(0.196, 0.119), new(0.696, 0.162), new(0.023, 0.220),
        new(0.084, 0.092), new(0.682, 0.226), new(0.981, 0.079), new(0.896, 0.007), new(0.907, 0.169), new(0.150, 0.021),
        new(0.117, 0.027), new(0.517, 0.361), new(0.918, 0.056), new(0.532, 0.310), new(0.082, 0.221), new(0.755, 0.152),
        new(0.135, 0.037), new(0.853, 0.060), new(0.076, 0.107), new(0.169, 0.202), new(0.248, 0.200), new(0.371, 0.011),
        new(0.688, 0.118), new(0.970, 0.132), new(0.823, 0.188), new(0.294, 0.272), new(0.844, 0.008), new(0.144, 0.136),
        new(0.984, 0.126), new(0.202, 0.044), new(0.956, 0.037), new(0.461, 0.046), new(0.773, 0.047), new(0.044, 0.133),
        new(0.163, 0.274), new(0.322, 0.304), new(0.526, 0.254), new(0.207, 0.157), new(0.586, 0.178), new(0.154, 0.087),
        new(0.833, 0.031),
    ];

    private static readonly ImageSource DarkHouse = Picture("scene-off.jpg"), LitHouse = Picture("scene-on.jpg");
    private static readonly Brush Ink = Solid("#ffffff"), Caption = Solid("#c9d6e6"), Star = Solid("#dfeaff");
    private static readonly Color GridColor = Hex("#ffc04a"), HomeColor = Hex("#4fd2ff"), ChargeColor = Hex("#2fe57a");
    private static readonly Pen Leader = MakeLeader();

    private double? _grid, _home, _out, _soc;
    private bool _stale = true, _fromGrid;
    private double _shownSoc, _shownGrid, _shownHome, _shownOut, _light, _dim;
    private double _gridPhase, _homePhase, _time;

    public EnergyScene()
    {
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        RenderOptions.SetBitmapScalingMode(Backdrop, BitmapScalingMode.HighQuality);
    }

    public void Show(EnergyStatus? energy, bool stale, bool fromGrid)
    {
        _fromGrid = fromGrid;
        (_grid, _home, _out, _soc, _stale) = (energy?.GridW, energy?.BackupW, energy?.BatteryOutW, energy?.Soc, stale);
        AutomationProperties.SetName(this, energy is null
            ? "Схема енергії: даних немає"
            : $"{GridCaption} {Display.Watts(Abs(_grid))}. {Display.Battery(_out)}. Резервний вихід {Display.Watts(_home)}.");
        Changed();
    }

    private string GridCaption => _grid switch { > Idle => "Мережа: віддача", < -Idle => "Мережа: споживання", _ => "Мережа" };
    private string BatteryCaption => _out switch { > Idle => "Батарея: розряд", < -Idle => "Батарея: заряджання", _ => _out is null ? "Батарея" : "Батарея: очікування" };

    protected override void Advance(double seconds)
    {
        _time += seconds;
        _shownSoc = Approach(_shownSoc, _soc ?? 0, seconds, 3);
        _shownGrid = Approach(_shownGrid, _grid ?? 0, seconds);
        _shownHome = Approach(_shownHome, _home ?? 0, seconds);
        _shownOut = Approach(_shownOut, _out ?? 0, seconds);
        _light = Approach(_light, !_stale && _home > Idle ? 1 : 0, seconds, 2);
        _dim = Approach(_dim, _stale ? 1 : 0, seconds, 3);
        _gridPhase = Wrap(_gridPhase - Math.Sign(_shownGrid) * seconds * Speed(_shownGrid));
        _homePhase = Wrap(_homePhase + seconds * Speed(_shownHome));
    }

    protected override void OnRender(DrawingContext dc) => DrawPicture(dc, DarkHouse);

    protected override void DrawBackdrop(DrawingContext dc) => DrawPicture(dc, LitHouse);

    private void DrawPicture(DrawingContext dc, ImageSource picture)
    {
        dc.PushClip(new RectangleGeometry(new Rect(RenderSize), 14, 14));
        dc.DrawImage(picture, Frame());
        // Keeps the labels readable against the sky.
        dc.DrawRectangle(new LinearGradientBrush(Color.FromArgb(150, 8, 14, 26), Color.FromArgb(0, 8, 14, 26), 90), null,
            new Rect(0, 0, ActualWidth, ActualHeight * 0.3));
        dc.Pop();
    }

    /// <summary>The picture covers the whole element. What does not fit is cut at the bottom or evenly at the sides.</summary>
    private Rect Frame()
    {
        var width = Math.Max(ActualWidth, ActualHeight * SceneAspect);
        var height = width / SceneAspect;
        return new((ActualWidth - width) / 2, (ActualHeight - height) * 0.6, width, height);
    }

    protected override void DrawMoving(DrawingContext dc)
    {
        Backdrop.Opacity = _light;
        var frame = Frame();
        Point At(Point p) => new(frame.X + p.X * frame.Width, frame.Y + p.Y * frame.Height);
        var unit = frame.Height / 360;
        dc.PushClip(new RectangleGeometry(new Rect(RenderSize), 14, 14));

        for (var i = 0; i < Stars.Length; i++)
        {
            dc.PushOpacity(0.4 + 0.35 * Math.Sin(_time * (0.6 + i % 5 * 0.2) + i));
            var size = (0.5 + i % 3 * 0.22) * unit;
            dc.DrawEllipse(Star, null, At(Stars[i]), size, size);
            dc.Pop();
        }

        dc.PushOpacity(1 - 0.55 * _dim);
        DrawLevel(dc, [.. BatteryWindow.Select(At)], unit);
        if (_fromGrid) DrawFlow(dc, [.. BypassRoute.Select(At)], GridColor, _shownHome, _homePhase, false, unit);
        else
        {
            DrawFlow(dc, [.. GridRoute.Select(At)], GridColor, _shownGrid, _gridPhase, _shownGrid > 0, unit);
            DrawFlow(dc, [.. HomeRoute.Select(At)], HomeColor, _shownHome, _homePhase, false, unit);
        }
        Label(dc, At(PylonTop), Display.Watts(_grid is null ? null : Math.Abs(_shownGrid)), GridCaption);
        Label(dc, At(BatteryTop), Display.Watts(_out is null ? null : Math.Abs(_shownOut)), BatteryCaption);
        Label(dc, At(HouseTop), Display.Watts(_home is null ? null : _shownHome), "Резервний вихід");
        dc.Pop();
        dc.Pop();
    }

    /// <summary>Glowing charge column on the front panel, drawn in the perspective of the picture.</summary>
    private void DrawLevel(DrawingContext dc, Point[] w, double unit)
    {
        // u: 0 left, 1 right; v: 0 bottom, 1 top.
        Point P(double u, double v)
        {
            var bottom = w[0] + (w[1] - w[0]) * u;
            var top = w[3] + (w[2] - w[3]) * u;
            return bottom + (top - bottom) * v;
        }
        Geometry Area(double from, Func<double, double> to)
        {
            var g = new StreamGeometry();
            using var c = g.Open();
            c.BeginFigure(P(0, from), true, true);
            for (var i = 0; i <= 12; i++) c.LineTo(P(i / 12d, to(i / 12d)), true, false);
            c.LineTo(P(1, from), true, false);
            return g;
        }

        var color = _shownSoc <= 15 ? Hex("#ff4d4e") : _shownSoc <= 35 ? Hex("#ffbe3b") : ChargeColor;
        var level = _shownSoc / 100;
        var moving = Math.Abs(_shownOut) > Idle && !_stale;
        double Wave(double u) => Math.Clamp(level + (moving ? 0.012 * Math.Sin(_time * 3 + u * 9) : 0), 0, 1);

        var middle = P(0.5, level / 2);
        var glow = 60 * unit;
        dc.DrawEllipse(new RadialGradientBrush(color with { A = (byte)(_stale ? 25 : 70) }, color with { A = 0 }), null, middle, glow * 0.8, glow);
        dc.DrawGeometry(Solid("#04080c"), new Pen(new SolidColorBrush(color) { Opacity = 0.35 }, 0.8 * unit), Area(0, _ => 1));
        var liquid = Area(0, Wave);
        dc.DrawGeometry(new LinearGradientBrush(color, Color.Multiply(color, 0.42f) with { A = 255 }, 90), null, liquid);

        if (moving && MotionAllowed)
        {
            // A band of light rises while charging and sinks while discharging.
            var share = _time * 0.45 % 1;
            var at = (_shownOut < 0 ? share : 1 - share) * level;
            dc.PushClip(liquid);
            var band = new LinearGradientBrush(Color.FromArgb(0, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90);
            band.GradientStops.Add(new(Color.FromArgb(130, 255, 255, 255), 0.5));
            dc.DrawRectangle(band, null, new Rect(P(0, at) - new Vector(4 * unit, 9 * unit), P(1, at) + new Vector(4 * unit, 9 * unit)));
            dc.Pop();
        }

        var text = Text(_soc is null ? "–" : Math.Round(_shownSoc).ToString(Display.Culture), 13 * unit, FontWeights.Bold, Ink);
        var center = P(0.5, 0.5);
        dc.DrawText(text, new(center.X - text.Width / 2, center.Y - text.Height / 2));

        if (_shownOut < -Idle && !_stale)
        {
            dc.PushOpacity(0.65 + 0.35 * Math.Sin(_time * 4));
            dc.PushTransform(new MatrixTransform(unit * 0.42, 0, 0, unit * 0.42, P(0.5, 0.82).X, P(0.5, 0.82).Y));
            dc.DrawGeometry(Ink, null, Bolt);
            dc.Pop();
            dc.Pop();
        }
    }

    private static readonly Geometry Bolt = Geometry.Parse("M 3,-18 L -9,3 L -1,3 L -4,18 L 9,-3 L 1,-3 Z");

    private void DrawFlow(DrawingContext dc, Point[] route, Color color, double watts, double phase, bool backwards, double unit)
    {
        if (Math.Abs(watts) <= Idle || _stale) return;
        var line = new StreamGeometry();
        using (var c = line.Open())
        {
            c.BeginFigure(route[0], false, false);
            c.PolyLineTo([.. route.Skip(1)], true, true);
        }
        foreach (var (width, opacity) in new[] { (13d, 0.07), (7d, 0.13), (2.2d, 0.6) })
            dc.DrawGeometry(null, new Pen(new SolidColorBrush(color) { Opacity = opacity }, width * unit) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, line);

        var length = 0d;
        for (var i = 1; i < route.Length; i++) length += (route[i] - route[i - 1]).Length;
        Point Along(double share)
        {
            var left = share * length;
            for (var i = 1; i < route.Length; i++)
            {
                var step = route[i] - route[i - 1];
                if (left <= step.Length || i == route.Length - 1) return route[i - 1] + step * (left / step.Length);
                left -= step.Length;
            }
            return route[^1];
        }
        var pulses = Math.Max(2, (int)Math.Round(length / (75 * unit)));
        const int tail = 14;
        for (var i = 0; i < pulses; i++)
        {
            var head = Wrap(phase + (double)i / pulses);
            for (var k = tail; k >= 0; k--)
            {
                var at = head - (backwards ? -1 : 1) * k * 2.4 * unit / length;
                if (at is < 0 or > 1) continue;
                var point = Along(at);
                var strength = 1 - (double)k / (tail + 1);
                if (k == 0)
                    // Flattened, because the light lies on the ground.
                    dc.DrawEllipse(new RadialGradientBrush(color with { A = 190 }, color with { A = 0 }), null, point, 17 * unit, 9 * unit);
                dc.DrawEllipse(new SolidColorBrush(color) { Opacity = strength * strength }, null, point, (0.8 + 2.2 * strength) * unit, (0.8 + 1.6 * strength) * unit);
            }
            dc.DrawEllipse(Brushes.White, null, Along(head), 2 * unit, 1.6 * unit);
        }
    }

    private void Label(DrawingContext dc, Point target, string value, string caption)
    {
        var number = Text(value, 22, FontWeights.SemiBold, Ink);
        var name = Text(caption, 12, FontWeights.Normal, Caption);
        var half = Math.Max(number.Width, name.Width) / 2 + 12;
        var x = Math.Clamp(target.X, half, Math.Max(half, ActualWidth - half));
        dc.DrawText(number, new(x - number.Width / 2, 12));
        dc.DrawText(name, new(x - name.Width / 2, 41));
        if (target.Y > 74) dc.DrawLine(Leader, new(target.X, 64), target);
    }

    private FormattedText Text(string s, double size, FontWeight weight, Brush brush) =>
        new(s, Display.Culture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, weight, FontStretches.Normal),
            size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);

    private static BitmapImage Picture(string name)
    {
        var picture = new BitmapImage(new Uri($"pack://application:,,,/Assets/{name}"));
        picture.Freeze();
        return picture;
    }

    private static double Speed(double watts) => Math.Abs(watts) <= Idle ? 0 : 0.10 + 0.3 * Math.Min(Math.Abs(watts) / 2500, 1);
    private static double Wrap(double v) => v - Math.Floor(v);
    private static double? Abs(double? v) => v is { } x ? Math.Abs(x) : null;
    private static Color Hex(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    private static Pen MakeLeader()
    {
        var pen = new Pen(Solid("#ffffff", 0.35), 1) { DashStyle = new DashStyle([3, 3], 0) };
        pen.Freeze();
        return pen;
    }
}
