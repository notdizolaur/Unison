using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Unison.Controls;

/// <summary>Shared drawing for the machined-metal look and for letter-spaced text.</summary>
static class Metal
{
    public static readonly FontFamily UiFamily = new("Segoe UI Variable Display, Segoe UI");

    public static Typeface Typeface(FontWeight weight) =>
        new(UiFamily, FontStyles.Normal, weight, FontStretches.Normal);

    static readonly Dictionary<int, Drawing> FaceCache = new();

    /// <summary>
    /// A machined knob face centred on (0,0): conical "spun metal" brushing that catches the
    /// light in two opposite wedges, fine turning rings and a bevelled edge.
    /// </summary>
    public static Drawing BrushedFace(double radius)
    {
        int key = (int)Math.Round(radius * 4);
        lock (FaceCache)
        {
            if (FaceCache.TryGetValue(key, out var cached)) return cached;

            var group = new DrawingGroup();
            using (var dc = group.Open())
            {
                const int slices = 120;
                for (int i = 0; i < slices; i++)
                {
                    double a0 = 360.0 * i / slices, a1 = 360.0 * (i + 1) / slices;
                    double mid = (a0 + a1) / 2 * Math.PI / 180;
                    double t = Math.Pow(0.5 + 0.5 * Math.Cos(2 * (mid - 0.7)), 5);
                    double u = Math.Pow(0.5 + 0.5 * Math.Cos(2 * (mid + 0.9)), 9) * 0.35;
                    byte g = (byte)(0x17 + (0x4E - 0x17) * Math.Min(1, t + u));
                    var brush = new SolidColorBrush(Color.FromRgb(g, g, (byte)Math.Min(255, g + 2)));
                    brush.Freeze();
                    dc.DrawGeometry(brush, null, Wedge(radius + 0.5, a0, a1 + 0.6));
                }

                // Turning rings
                for (double k = 0.18; k < 0.97; k += 0.07)
                {
                    var pen = new Pen(new SolidColorBrush(Color.FromArgb(0x10, 0, 0, 0)), 0.8);
                    pen.Freeze();
                    dc.DrawEllipse(null, pen, new Point(), radius * k, radius * k);
                }

                // Bevelled edge: light from above
                var edge = new Pen(new LinearGradientBrush(Color.FromArgb(0x90, 0xFF, 0xFF, 0xFF), Color.FromArgb(0xA0, 0, 0, 0), 90), Math.Max(1, radius * 0.045));
                edge.Freeze();
                dc.DrawEllipse(null, edge, new Point(), radius - edge.Thickness / 2, radius - edge.Thickness / 2);

                var centre = new SolidColorBrush(Color.FromArgb(0x30, 0, 0, 0));
                centre.Freeze();
                dc.DrawEllipse(centre, null, new Point(), radius * 0.07, radius * 0.07);
            }
            group.Freeze();
            FaceCache[key] = group;
            return group;
        }
    }

    static Geometry Wedge(double radius, double fromDeg, double toDeg)
    {
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(new Point(), true, true);
            ctx.LineTo(Polar(new Point(), radius, fromDeg), false, false);
            ctx.ArcTo(Polar(new Point(), radius, toDeg), new Size(radius, radius), 0, toDeg - fromDeg > 180, SweepDirection.Clockwise, false, false);
        }
        g.Freeze();
        return g;
    }

    /// <summary>A point at <paramref name="degrees"/> clockwise from straight up.</summary>
    public static Point Polar(Point c, double radius, double degrees)
    {
        double r = degrees * Math.PI / 180;
        return new Point(c.X + radius * Math.Sin(r), c.Y - radius * Math.Cos(r));
    }

    /// <summary>An open arc from <paramref name="fromDeg"/> to <paramref name="toDeg"/> (clockwise from up).</summary>
    public static Geometry Arc(Point c, double radius, double fromDeg, double toDeg)
    {
        if (toDeg < fromDeg) (fromDeg, toDeg) = (toDeg, fromDeg);
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(Polar(c, radius, fromDeg), false, false);
            ctx.ArcTo(Polar(c, radius, toDeg), new Size(radius, radius), 0, toDeg - fromDeg > 180, SweepDirection.Clockwise, true, false);
        }
        g.Freeze();
        return g;
    }

    // ---------------- Letter-spaced text ----------------

    /// <summary>Lays out <paramref name="text"/> with extra space between letters (tracking, in ems).</summary>
    public static TrackedLayout Layout(string text, Typeface typeface, double size, double tracking, double pixelsPerDip)
    {
        var glyphs = new List<FormattedText>(text.Length);
        double width = 0, height = 0, gap = tracking * size;
        foreach (char ch in text)
        {
            var ft = new FormattedText(ch.ToString(), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                typeface, size, Brushes.White, pixelsPerDip);
            glyphs.Add(ft);
            width += ft.WidthIncludingTrailingWhitespace + gap;
            height = Math.Max(height, ft.Height);
        }
        if (glyphs.Count > 0) width -= gap;
        return new TrackedLayout(glyphs, gap, width, height);
    }

    public sealed record TrackedLayout(List<FormattedText> Glyphs, double Gap, double Width, double Height)
    {
        public void Draw(DrawingContext dc, Point topLeft, Brush brush)
        {
            double x = topLeft.X;
            foreach (var g in Glyphs)
            {
                g.SetForegroundBrush(brush);
                dc.DrawText(g, new Point(x, topLeft.Y));
                x += g.WidthIncludingTrailingWhitespace + Gap;
            }
        }
    }
}

/// <summary>A machined metal disc filling its bounds (used for buttons and switch thumbs).</summary>
public sealed class MachinedFace : FrameworkElement
{
    public MachinedFace() => IsHitTestVisible = false;

    protected override void OnRender(DrawingContext dc)
    {
        double r = Math.Min(ActualWidth, ActualHeight) / 2;
        if (r <= 0) return;
        dc.PushTransform(new TranslateTransform(ActualWidth / 2, ActualHeight / 2));
        dc.DrawDrawing(Metal.BrushedFace(r));
        dc.Pop();
    }
}

/// <summary>Text with adjustable letter spacing, for the small spaced-out captions.</summary>
public sealed class TrackedText : FrameworkElement
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text), typeof(string), typeof(TrackedText),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FontSizeProperty = DependencyProperty.Register(
        nameof(FontSize), typeof(double), typeof(TrackedText),
        new FrameworkPropertyMetadata(10.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TrackingProperty = DependencyProperty.Register(
        nameof(Tracking), typeof(double), typeof(TrackedText),
        new FrameworkPropertyMetadata(0.2, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FontWeightProperty = DependencyProperty.Register(
        nameof(FontWeight), typeof(FontWeight), typeof(TrackedText),
        new FrameworkPropertyMetadata(FontWeights.SemiBold, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ForegroundProperty = DependencyProperty.Register(
        nameof(Foreground), typeof(Brush), typeof(TrackedText),
        new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));

    public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public double FontSize { get => (double)GetValue(FontSizeProperty); set => SetValue(FontSizeProperty, value); }
    public double Tracking { get => (double)GetValue(TrackingProperty); set => SetValue(TrackingProperty, value); }
    public FontWeight FontWeight { get => (FontWeight)GetValue(FontWeightProperty); set => SetValue(FontWeightProperty, value); }
    public Brush Foreground { get => (Brush)GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }

    Metal.TrackedLayout? _layout;

    protected override Size MeasureOverride(Size availableSize)
    {
        _layout = Metal.Layout((Text ?? "").ToUpperInvariant(), Metal.Typeface(FontWeight), FontSize, Tracking,
            VisualTreeHelper.GetDpi(this).PixelsPerDip);
        return new Size(_layout.Width, _layout.Height);
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (_layout == null) return;
        double x = HorizontalAlignment switch
        {
            HorizontalAlignment.Center or HorizontalAlignment.Stretch => (ActualWidth - _layout.Width) / 2,
            HorizontalAlignment.Right => ActualWidth - _layout.Width,
            _ => 0,
        };
        _layout.Draw(dc, new Point(x, 0), Foreground);
    }
}
