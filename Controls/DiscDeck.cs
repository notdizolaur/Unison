using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Unison.Controls;

/// <summary>
/// The disc graphic for one device: a machined housing with a recessed cavity, a coloured
/// disc that spins while the device is playing, and a frosted front panel carrying the
/// device's name and type.
/// </summary>
public sealed class DiscDeck : Grid
{
    public static readonly DependencyProperty TitleProperty = Register<string>(nameof(Title), "");
    public static readonly DependencyProperty SubtitleProperty = Register<string>(nameof(Subtitle), "");
    public static readonly DependencyProperty LeftTagProperty = Register<string>(nameof(LeftTag), "");
    public static readonly DependencyProperty RightTagProperty = Register<string>(nameof(RightTag), "");
    public static readonly DependencyProperty PresetProperty = Register<int>(nameof(Preset), 0);
    public static readonly DependencyProperty IsSpinningProperty = DependencyProperty.Register(
        nameof(IsSpinning), typeof(bool), typeof(DiscDeck), new PropertyMetadata(false, (d, _) => ((DiscDeck)d).UpdateSpin()));

    public string Title { get => (string)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    public string Subtitle { get => (string)GetValue(SubtitleProperty); set => SetValue(SubtitleProperty, value); }
    public string LeftTag { get => (string)GetValue(LeftTagProperty); set => SetValue(LeftTagProperty, value); }
    public string RightTag { get => (string)GetValue(RightTagProperty); set => SetValue(RightTagProperty, value); }
    public int Preset { get => (int)GetValue(PresetProperty); set => SetValue(PresetProperty, value); }
    /// <summary>Spins the disc; when false the disc stops and dims.</summary>
    public bool IsSpinning { get => (bool)GetValue(IsSpinningProperty); set => SetValue(IsSpinningProperty, value); }

    static DependencyProperty Register<T>(string name, T fallback) =>
        DependencyProperty.Register(name, typeof(T), typeof(DiscDeck),
            new PropertyMetadata(fallback, (d, _) => ((DiscDeck)d).Redraw()));

    const double Pad = 12;

    readonly Layer _housing, _disc, _panel;
    readonly Grid _discHost = new();
    readonly RotateTransform _spin = new();

    public DiscDeck()
    {
        _housing = new Layer(DrawHousing);
        _disc = new Layer(DrawDisc) { RenderTransform = _spin };
        _panel = new Layer(DrawPanel);
        _discHost.Children.Add(_disc);
        Children.Add(_housing);
        Children.Add(_discHost);
        Children.Add(_panel);
        SizeChanged += (_, _) => Redraw();
        Effect = new System.Windows.Media.Effects.DropShadowEffect
        {
            BlurRadius = 26, ShadowDepth = 9, Direction = 270, Opacity = 0.8, Color = Colors.Black,
        };
    }

    Rect Cavity => new(Pad, Pad, Math.Max(0, ActualWidth - 2 * Pad), Math.Max(0, ActualHeight - 2 * Pad));
    double PanelTop => ActualHeight * 0.53;
    Point DiscCenter => new(ActualWidth / 2, PanelTop + 4);
    double DiscRadius => Math.Max(10, Math.Min(ActualWidth * 0.39, PanelTop + 4 - Pad - 14));

    void Redraw()
    {
        var cavity = Cavity;
        _discHost.Clip = new RectangleGeometry(cavity, 16, 16);
        _spin.CenterX = DiscCenter.X;
        _spin.CenterY = DiscCenter.Y;
        _disc.Opacity = IsSpinning ? 1 : 0.45;
        _housing.InvalidateVisual();
        _disc.InvalidateVisual();
        _panel.InvalidateVisual();
    }

    void UpdateSpin()
    {
        if (IsSpinning)
        {
            double from = _spin.Angle % 360;
            _spin.BeginAnimation(RotateTransform.AngleProperty,
                new DoubleAnimation(from, from + 360, TimeSpan.FromSeconds(7)) { RepeatBehavior = RepeatBehavior.Forever });
        }
        else
        {
            double angle = _spin.Angle;
            _spin.BeginAnimation(RotateTransform.AngleProperty, null);
            _spin.Angle = angle % 360;
        }
        _disc.BeginAnimation(OpacityProperty, new DoubleAnimation(IsSpinning ? 1 : 0.45, TimeSpan.FromMilliseconds(250)));
    }

    // ---------------- Housing ----------------

    static readonly Brush HousingFill = Frozen(new LinearGradientBrush(Color.FromRgb(0x2A, 0x2B, 0x2F), Color.FromRgb(0x15, 0x16, 0x18), 90));
    static readonly Pen HousingEdge = Frozen(new Pen(new LinearGradientBrush(
        [new GradientStop(Color.FromRgb(0x5A, 0x5C, 0x62), 0), new GradientStop(Color.FromRgb(0x26, 0x27, 0x2A), 0.12), new GradientStop(Color.FromRgb(0x07, 0x07, 0x08), 1)], 90), 1.3));
    static readonly Brush CavityFill = Frozen(new RadialGradientBrush(Color.FromRgb(0x10, 0x11, 0x13), Color.FromRgb(0x04, 0x04, 0x05))
    { Center = new Point(0.5, 0.45), GradientOrigin = new Point(0.5, 0.45), RadiusX = 0.7, RadiusY = 0.7 });
    static readonly Pen CavityEdge = Frozen(new Pen(new LinearGradientBrush(Color.FromRgb(0x00, 0x00, 0x00), Color.FromArgb(0x50, 0xFF, 0xFF, 0xFF), 90), 1.2));
    static readonly Brush ScrewBrush = Frozen(new LinearGradientBrush(Color.FromRgb(0x4A, 0x4C, 0x52), Color.FromRgb(0x12, 0x12, 0x14), 90));
    static readonly Brush SlotBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x05, 0x05, 0x06)));

    void DrawHousing(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        dc.DrawRoundedRectangle(HousingFill, HousingEdge, new Rect(0.5, 0.5, w - 1, h - 1), 24, 24);
        if (TryFindResource("Grain") is Brush grain)
            dc.DrawRoundedRectangle(grain, null, new Rect(0, 0, w, h), 24, 24);

        dc.DrawRoundedRectangle(CavityFill, CavityEdge, Cavity, 16, 16);

        // Small side slots and screws, like a piece of hardware
        foreach (double x in new[] { Pad + 7, w - Pad - 7 - 4 })
            dc.DrawRoundedRectangle(SlotBrush, null, new Rect(x, PanelTop * 0.45, 4, 18), 2, 2);
        foreach (double x in new[] { Pad + 16, w - Pad - 16 })
            dc.DrawEllipse(ScrewBrush, null, new Point(x, Pad + 14), 2.6, 2.6);
    }

    // ---------------- Disc ----------------

    static readonly Pen GroovePen = Frozen(new Pen(new SolidColorBrush(Color.FromArgb(0x16, 0, 0, 0)), 1));
    static readonly Pen RimPen = Frozen(new Pen(new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)), 1));
    static readonly Brush HubBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x07, 0x07, 0x08)));
    static readonly Pen HubRing = Frozen(new Pen(new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)), 1));
    static readonly Brush HoleBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x05, 0x05, 0x06)));

    void DrawDisc(DrawingContext dc)
    {
        if (ActualWidth <= 0) return;
        DrawVinyl(dc, DiscCenter, DiscRadius, DiscPresets.Get(Preset));
    }

    /// <summary>
    /// A vinyl disc in one of the colourways: gradient body, sheen, grooves and a black hub.
    /// Small discs (as in the app icon's smallest sizes) leave out the fine detail.
    /// </summary>
    public static void DrawVinyl(DrawingContext dc, Point c, double r, DiscPresets.Preset preset)
    {
        bool detailed = r >= 14;
        var body = new RadialGradientBrush
        {
            Center = new Point(0.5, 0.5),
            GradientOrigin = new Point(0.5, 0.5),
            GradientStops =
            [
                new GradientStop(Darken(preset.Inner, 0.55), 0.30),
                new GradientStop(preset.Inner, 0.45),
                new GradientStop(preset.Outer, 0.98),
                new GradientStop(Darken(preset.Outer, 0.85), 1.0),
            ],
        };
        dc.DrawEllipse(body, detailed ? RimPen : null, c, r, r);

        if (!detailed)
        {
            dc.DrawEllipse(HubBrush, null, c, r * 0.3, r * 0.3);
            return;
        }

        // A soft sheen across the disc; it turns with the disc so the spin is visible.
        var sheen = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 1),
            GradientStops =
            [
                new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.30),
                new GradientStop(Color.FromArgb(0x38, 255, 255, 255), 0.47),
                new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.62),
            ],
        };
        dc.DrawEllipse(sheen, null, c, r, r);

        for (double k = 0.52; k < 0.97; k += 0.06) dc.DrawEllipse(null, GroovePen, c, r * k, r * k);

        // Hub with spindle and three drive holes
        dc.DrawEllipse(HubBrush, HubRing, c, r * 0.3, r * 0.3);
        for (int i = 0; i < 3; i++) dc.DrawEllipse(HoleBrush, HubRing, Metal.Polar(c, r * 0.19, i * 120), r * 0.035, r * 0.035);
        dc.PushTransform(new TranslateTransform(c.X, c.Y));
        dc.DrawDrawing(Metal.BrushedFace(r * 0.11));
        dc.Pop();
    }

    // ---------------- Front panel ----------------

    static readonly Brush PanelFill = Frozen(new LinearGradientBrush(Color.FromArgb(0xEC, 0x2C, 0x2E, 0x32), Color.FromArgb(0xFA, 0x1B, 0x1C, 0x1F), 90));
    static readonly Pen PanelEdge = Frozen(new Pen(new SolidColorBrush(Color.FromArgb(0x90, 0, 0, 0)), 1));
    static readonly Pen PanelLip = Frozen(new Pen(new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)), 1));
    static readonly Brush TitleBrush = Frozen(new SolidColorBrush(Color.FromRgb(0xEE, 0xEF, 0xF1)));
    static readonly Brush TagBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x9A, 0x9D, 0xA4)));

    void DrawPanel(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        var panel = new Rect(Pad, PanelTop, w - 2 * Pad, h - Pad - PanelTop);
        dc.DrawRoundedRectangle(PanelFill, PanelEdge, panel, 14, 14);
        dc.DrawLine(PanelLip, new Point(panel.Left + 14, panel.Top + 1), new Point(panel.Right - 14, panel.Top + 1));

        double ppd = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var regular = Metal.Typeface(FontWeights.SemiBold);

        var left = Metal.Layout((LeftTag ?? "").ToUpperInvariant(), regular, 8.5, 0.2, ppd);
        left.Draw(dc, new Point(panel.Left + 16, panel.Top + 14), TagBrush);
        var right = Metal.Layout((RightTag ?? "").ToUpperInvariant(), regular, 8.5, 0.2, ppd);
        right.Draw(dc, new Point(panel.Right - 16 - right.Width, panel.Top + 14), TagBrush);

        // Title: shrink until it fits on the panel.
        double maxWidth = panel.Width - 28;
        string title = Title ?? "";
        double size = 24;
        Metal.TrackedLayout t;
        do
        {
            t = Metal.Layout(title, Metal.Typeface(FontWeights.SemiBold), size, 0.04, ppd);
            size -= 1;
        } while (t.Width > maxWidth && size > 11);
        t.Draw(dc, new Point(panel.Left + (panel.Width - t.Width) / 2, panel.Top + panel.Height * 0.47 - t.Height / 2), TitleBrush);

        string sub = (Subtitle ?? "").ToUpperInvariant();
        double tracking = 0.55;
        Metal.TrackedLayout s;
        do
        {
            s = Metal.Layout(sub, regular, 8.5, tracking, ppd);
            tracking -= 0.05;
        } while (s.Width > maxWidth && tracking > 0.05);
        s.Draw(dc, new Point(panel.Left + (panel.Width - s.Width) / 2, panel.Top + panel.Height * 0.70 - s.Height / 2), TagBrush);
    }

    // ---------------- Helpers ----------------

    static Color Darken(Color c, double f) => Color.FromRgb((byte)(c.R * f), (byte)(c.G * f), (byte)(c.B * f));

    static T Frozen<T>(T f) where T : Freezable
    {
        f.Freeze();
        return f;
    }

    /// <summary>A layer drawn by a callback.</summary>
    sealed class Layer(Action<DrawingContext> draw) : FrameworkElement
    {
        protected override void OnRender(DrawingContext dc) => draw(dc);
    }
}
