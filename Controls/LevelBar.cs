using System.Windows;
using System.Windows.Media;

namespace Unison.Controls;

/// <summary>A simple horizontal level bar in one colour, from -48 dB to 0 dB.</summary>
public sealed class LevelBar : FrameworkElement
{
    const double FloorDb = -48;

    public static readonly DependencyProperty LevelProperty = DependencyProperty.Register(
        nameof(Level), typeof(double), typeof(LevelBar), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(
        nameof(Fill), typeof(Brush), typeof(LevelBar), new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Linear amplitude, 0–1.</summary>
    public double Level { get => (double)GetValue(LevelProperty); set => SetValue(LevelProperty, value); }
    public Brush Fill { get => (Brush)GetValue(FillProperty); set => SetValue(FillProperty, value); }

    static readonly Brush TrackBrush = Frozen(new LinearGradientBrush(Color.FromRgb(0x05, 0x05, 0x06), Color.FromRgb(0x12, 0x13, 0x15), 90));
    static readonly Pen TrackEdge = Frozen(new Pen(new LinearGradientBrush(Color.FromRgb(0x00, 0x00, 0x00), Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF), 90), 1));

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        double r = h / 2;
        dc.DrawRoundedRectangle(TrackBrush, TrackEdge, new Rect(0.5, 0.5, w - 1, h - 1), r, r);

        double fraction = Level <= 0 ? 0 : Math.Clamp((20 * Math.Log10(Level) - FloorDb) / -FloorDb, 0, 1);
        double inset = 2.5;
        double fillWidth = (w - 2 * inset) * fraction;
        if (fillWidth < 1) return;
        double fr = (h - 2 * inset) / 2;
        dc.DrawRoundedRectangle(Fill, null, new Rect(inset, inset, Math.Max(fillWidth, 2 * fr), h - 2 * inset), fr, fr);
    }

    static T Frozen<T>(T f) where T : Freezable
    {
        f.Freeze();
        return f;
    }
}
