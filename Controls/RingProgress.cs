using System.Diagnostics;
using System.Windows;
using System.Windows.Media;

namespace Unison.Controls;

/// <summary>
/// A glowing arc that fills clockwise around the Start button's light ring while the mixer
/// loads. It eases (lerps) toward most of the way round while waiting, then sweeps to a full
/// circle when <see cref="CompleteAsync"/> is called.
/// </summary>
public sealed class RingProgress : FrameworkElement
{
    const double WaitingTarget = 0.86;
    const double WaitingRate = 3.2;   // per second; higher is snappier
    const double FinishRate = 11;

    /// <summary>Radius of the arc, matching the Start button's ring.</summary>
    public double Radius { get; set; } = 79;

    public Color Accent { get; set; } = Color.FromRgb(0xFF, 0x7A, 0x2E);

    double _progress, _target, _rate, _flash;
    bool _active;
    TaskCompletionSource? _finished;
    readonly Stopwatch _clock = new();
    TimeSpan _last;

    public RingProgress() => IsHitTestVisible = false;

    /// <summary>Starts filling from empty.</summary>
    public void Begin()
    {
        _progress = 0;
        _flash = 0;
        _target = WaitingTarget;
        _rate = WaitingRate;
        Attach();
    }

    /// <summary>Sweeps to a full circle and completes once it gets there.</summary>
    public Task CompleteAsync()
    {
        _target = 1;
        _rate = FinishRate;
        _finished = new TaskCompletionSource();
        Attach();
        return _finished.Task;
    }

    /// <summary>Clears the arc.</summary>
    public void Reset()
    {
        Detach();
        _progress = _target = _flash = 0;
        _finished?.TrySetResult();
        _finished = null;
        InvalidateVisual();
    }

    void Attach()
    {
        if (_active) return;
        _active = true;
        _clock.Restart();
        _last = TimeSpan.Zero;
        CompositionTarget.Rendering += OnFrame;
    }

    void Detach()
    {
        if (!_active) return;
        _active = false;
        CompositionTarget.Rendering -= OnFrame;
    }

    void OnFrame(object? sender, EventArgs e)
    {
        var now = _clock.Elapsed;
        double dt = Math.Min((now - _last).TotalSeconds, 0.05);
        _last = now;

        // Frame-rate independent lerp toward the target.
        _progress += (_target - _progress) * (1 - Math.Exp(-_rate * dt));

        if (_target >= 1 && _progress > 0.996)
        {
            _progress = 1;
            _flash = Math.Min(1, _flash + dt / 0.12); // brief brighten once the circle closes
            if (_flash >= 1)
            {
                Detach();
                _finished?.TrySetResult();
                _finished = null;
            }
        }
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (_progress <= 0.002) return;
        var c = new Point(ActualWidth / 2, ActualHeight / 2);
        double sweep = 360 * _progress;
        Geometry arc = sweep >= 359.5
            ? new EllipseGeometry(c, Radius, Radius)
            : Metal.Arc(c, Radius, 0, sweep);

        double boost = 1 + 0.6 * _flash;
        foreach (var (alpha, width) in new[] { (0x16, 18.0), (0x2C, 10.0), (0x70, 5.0), (0xFF, 2.4) })
        {
            var pen = new Pen(new SolidColorBrush(Color.FromArgb((byte)Math.Min(255, alpha * boost), Accent.R, Accent.G, Accent.B)), width)
            { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            dc.DrawGeometry(null, pen, arc);
        }

        // A white-hot core along the lit part, and a bright head while it's still moving.
        var core = new Pen(new SolidColorBrush(Color.FromArgb((byte)(0x90 * Math.Min(1, boost)), 0xFF, 0xE6, 0xC8)), 1) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        dc.DrawGeometry(null, core, arc);
        if (sweep < 359.5)
        {
            var head = Metal.Polar(c, Radius, sweep);
            dc.DrawEllipse(new RadialGradientBrush(Color.FromArgb(0xFF, 0xFF, 0xF0, 0xE0), Color.FromArgb(0, Accent.R, Accent.G, Accent.B)), null, head, 7, 7);
        }
    }
}
