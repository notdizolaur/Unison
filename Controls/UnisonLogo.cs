using System.Windows;
using System.Windows.Media;

namespace Unison.Controls;

/// <summary>
/// The Unison logo: a large and a small vinyl disc standing side by side on the same
/// baseline. As the app icon it sits on a dark machined tile; in the title bar it is the
/// two discs alone.
/// </summary>
public sealed class UnisonLogo : FrameworkElement
{
    public static readonly DependencyProperty ShowTileProperty = DependencyProperty.Register(
        nameof(ShowTile), typeof(bool), typeof(UnisonLogo), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Draw the dark tile behind the discs, as in the app icon.</summary>
    public bool ShowTile { get => (bool)GetValue(ShowTileProperty); set => SetValue(ShowTileProperty, value); }

    public static DiscPresets.Preset BigDisc { get; set; } = DiscPresets.All[0];   // Ember
    public static DiscPresets.Preset SmallDisc { get; set; } = DiscPresets.Graphite;

    public UnisonLogo() => IsHitTestVisible = false;

    protected override void OnRender(DrawingContext dc) =>
        Draw(dc, new Rect(0, 0, ActualWidth, ActualHeight), ShowTile);

    // Disc layout in a unit square: both discs rest on the same baseline.
    const double Baseline = 0.79;
    const double BigR = 0.31, BigX = 0.39;
    const double SmallR = 0.195, SmallX = 0.725;
    // The discs' own bounds, for drawing them without the tile.
    const double DiscsLeft = BigX - BigR, DiscsRight = SmallX + SmallR, DiscsTop = Baseline - 2 * BigR;

    /// <summary>Draws the logo into <paramref name="bounds"/>, keeping its proportions.</summary>
    public static void Draw(DrawingContext dc, Rect bounds, bool tile)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0) return;

        double scale;
        Point origin;
        if (tile)
        {
            scale = Math.Min(bounds.Width, bounds.Height);
            origin = new Point(bounds.Left + (bounds.Width - scale) / 2, bounds.Top + (bounds.Height - scale) / 2);
            DrawTile(dc, new Rect(origin, new Size(scale, scale)));
        }
        else
        {
            double w = DiscsRight - DiscsLeft, h = Baseline - DiscsTop;
            scale = Math.Min(bounds.Width / w, bounds.Height / h);
            origin = new Point(bounds.Left + (bounds.Width - w * scale) / 2 - DiscsLeft * scale,
                               bounds.Top + (bounds.Height - h * scale) / 2 - DiscsTop * scale);
        }

        Point At(double x, double y) => new(origin.X + x * scale, origin.Y + y * scale);

        var big = At(BigX, Baseline - BigR);
        var small = At(SmallX, Baseline - SmallR);
        double bigR = BigR * scale, smallR = SmallR * scale;

        // Contact shadow along the shared baseline
        if (tile)
        {
            var shadow = new RadialGradientBrush(Color.FromArgb(0x90, 0, 0, 0), Color.FromArgb(0, 0, 0, 0));
            shadow.Freeze();
            dc.DrawEllipse(shadow, null, At((DiscsLeft + DiscsRight) / 2, Baseline + 0.01), 0.42 * scale, 0.045 * scale);
        }

        DiscDeck.DrawVinyl(dc, small, smallR, SmallDisc);

        // A dark ring around the big disc separates it from the small one behind it.
        var gap = new SolidColorBrush(Color.FromRgb(0x0B, 0x0B, 0x0C));
        gap.Freeze();
        dc.DrawEllipse(gap, null, big, bigR + Math.Max(1, 0.022 * scale), bigR + Math.Max(1, 0.022 * scale));
        DiscDeck.DrawVinyl(dc, big, bigR, BigDisc);
    }

    static void DrawTile(DrawingContext dc, Rect r)
    {
        double s = r.Width, radius = s * 0.225;
        var fill = new LinearGradientBrush(Color.FromRgb(0x2A, 0x2B, 0x2F), Color.FromRgb(0x12, 0x13, 0x15), 90);
        fill.Freeze();
        var edge = new Pen(new LinearGradientBrush(
            [new GradientStop(Color.FromRgb(0x5A, 0x5C, 0x62), 0), new GradientStop(Color.FromRgb(0x26, 0x27, 0x2A), 0.15), new GradientStop(Color.FromRgb(0x07, 0x07, 0x08), 1)], 90),
            Math.Max(1, s * 0.012));
        edge.Freeze();
        double inset = edge.Thickness / 2;
        dc.DrawRoundedRectangle(fill, edge, new Rect(r.Left + inset, r.Top + inset, s - 2 * inset, s - 2 * inset), radius, radius);
    }
}
