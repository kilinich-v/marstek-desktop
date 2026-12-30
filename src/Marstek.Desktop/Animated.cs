using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Media;

namespace Marstek.Desktop;

/// <summary>
/// A drawn element with a moving layer. Frames run only while the element is on screen,
/// and not at all when animations are turned off in Windows.
/// </summary>
public abstract class Animated : FrameworkElement
{
    private const double FrameSeconds = 1 / 30d;
    private readonly DrawingVisual _moving = new();

    /// <summary>Drawn once per size, under the moving layer. Only its opacity is animated.</summary>
    protected DrawingVisual Backdrop { get; } = new();

    private TimeSpan _last;
    private bool _running;

    protected Animated()
    {
        AddVisualChild(Backdrop);
        AddVisualChild(_moving);
        IsVisibleChanged += (_, _) => Toggle();
        Unloaded += (_, _) => Toggle();
        Loaded += (_, _) => Toggle();
        SizeChanged += (_, _) =>
        {
            using (var dc = Backdrop.RenderOpen()) DrawBackdrop(dc);
            Redraw();
        };
    }

    protected static bool MotionAllowed => SystemParameters.ClientAreaAnimation;

    protected override int VisualChildrenCount => 2;
    protected override Visual GetVisualChild(int index) => index == 0 ? Backdrop : _moving;
    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);

    /// <summary>Moves the state forward by <paramref name="seconds"/>.</summary>
    protected abstract void Advance(double seconds);

    protected virtual void DrawBackdrop(DrawingContext dc) { }

    protected abstract void DrawMoving(DrawingContext dc);

    /// <summary>Call after a change so that it also shows without animation.</summary>
    protected void Changed()
    {
        if (_running) return;
        Advance(60);
        Redraw();
    }

    protected static double Approach(double shown, double target, double seconds, double speed = 5) =>
        shown + (target - shown) * (1 - Math.Exp(-seconds * speed));

    protected static SolidColorBrush Solid(string hex, double opacity = 1)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)) { Opacity = opacity };
        brush.Freeze();
        return brush;
    }

    private void Toggle()
    {
        var run = IsVisible && IsLoaded && MotionAllowed;
        if (run == _running) return;
        _running = run;
        if (run) CompositionTarget.Rendering += OnFrame;
        else CompositionTarget.Rendering -= OnFrame;
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        var elapsed = (now - _last).TotalSeconds;
        if (elapsed < FrameSeconds) return;
        _last = now;
        Advance(Math.Min(elapsed, 0.1));
        Redraw();
    }

    private void Redraw()
    {
        using var dc = _moving.RenderOpen();
        if (ActualWidth > 0 && ActualHeight > 0) DrawMoving(dc);
    }
}
