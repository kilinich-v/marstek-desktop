using System.Windows;
using System.Windows.Media;

namespace Marstek.Desktop;

/// <summary>Charge bar with a colour scale; a light runs along it while energy moves.</summary>
public sealed class SocBar : Animated
{
    private static readonly Brush Track = Solid("#26313d");
    private static readonly Brush Scale = Gradient();
    private double _target, _shown, _sweep;
    private int _direction;

    public void Show(double soc, double batteryOutW)
    {
        _target = Math.Clamp(soc, 0, 100);
        _direction = batteryOutW > 5 ? -1 : batteryOutW < -5 ? 1 : 0;
        Changed();
    }

    protected override void Advance(double seconds)
    {
        _shown = Approach(_shown, _target, seconds, 3);
        _sweep = (_sweep + seconds / 2.2) % 1;
    }

    protected override void DrawMoving(DrawingContext dc)
    {
        var r = ActualHeight / 2;
        dc.DrawRoundedRectangle(Track, null, new Rect(0, 0, ActualWidth, ActualHeight), r, r);
        var width = ActualWidth * _shown / 100;
        if (width < ActualHeight) return;
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, width, ActualHeight), r, r));
        dc.DrawRectangle(Scale, null, new Rect(0, 0, ActualWidth, ActualHeight));
        if (_direction != 0 && MotionAllowed)
        {
            const double light = 70;
            var at = (_direction > 0 ? _sweep : 1 - _sweep) * (width + light) - light;
            var brush = new LinearGradientBrush(Color.FromArgb(0, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 0);
            brush.GradientStops.Add(new(Color.FromArgb(150, 255, 255, 255), 0.5));
            dc.DrawRectangle(brush, null, new Rect(at, 0, light, ActualHeight));
        }
        dc.Pop();
    }

    private static LinearGradientBrush Gradient()
    {
        var brush = new LinearGradientBrush(
        [
            new((Color)ColorConverter.ConvertFromString("#dc3c3d"), 0),
            new((Color)ColorConverter.ConvertFromString("#fbb315"), 0.3),
            new((Color)ColorConverter.ConvertFromString("#0aac23"), 0.65),
            new((Color)ColorConverter.ConvertFromString("#19c7b1"), 1),
        ], 0);
        brush.Freeze();
        return brush;
    }
}
