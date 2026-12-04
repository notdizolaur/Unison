using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Unison.Controls;

/// <summary>
/// A large machined knob with a glowing arc that runs from the centre value (straight up) to
/// the current value. Drag left/right or scroll to turn it (Shift for fine steps); double-click
/// to return to the default.
/// </summary>
public sealed class VolumeKnob : FrameworkElement
{
    const double Sweep = 135; // degrees each side of straight up

    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(VolumeKnob),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault | FrameworkPropertyMetadataOptions.AffectsRender,
            null, (d, v) => ((VolumeKnob)d).Clamp((double)v)));

    public static readonly DependencyProperty MinimumProperty = DependencyProperty.Register(
        nameof(Minimum), typeof(double), typeof(VolumeKnob), new FrameworkPropertyMetadata(-50.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(
        nameof(Maximum), typeof(double), typeof(VolumeKnob), new FrameworkPropertyMetadata(150.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty CenterProperty = DependencyProperty.Register(
        nameof(Center), typeof(double), typeof(VolumeKnob), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty DefaultValueProperty = DependencyProperty.Register(
        nameof(DefaultValue), typeof(double), typeof(VolumeKnob), new PropertyMetadata(0.0));

    public static readonly DependencyProperty AccentProperty = DependencyProperty.Register(
        nameof(Accent), typeof(Color), typeof(VolumeKnob), new FrameworkPropertyMetadata(Color.FromRgb(0xFF, 0x7A, 0x2E), FrameworkPropertyMetadataOptions.AffectsRender));

    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public double Minimum { get => (double)GetValue(MinimumProperty); set => SetValue(MinimumProperty, value); }
    public double Maximum { get => (double)GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }
    public double Center { get => (double)GetValue(CenterProperty); set => SetValue(CenterProperty, value); }
    public double DefaultValue { get => (double)GetValue(DefaultValueProperty); set => SetValue(DefaultValueProperty, value); }
    public Color Accent { get => (Color)GetValue(AccentProperty); set => SetValue(AccentProperty, value); }

    static readonly Pen TrackPen = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(0x04, 0x04, 0x05)), 5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
    static readonly Pen TrackLip = Frozen(new Pen(new SolidColorBrush(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF)), 1));
    static readonly Brush MarkBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x6A, 0x6D, 0x73)));
    static readonly Pen IndicatorPen = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(0xEC, 0xED, 0xEF)), 2.6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
    static readonly Brush ShadowBrush = Frozen(new RadialGradientBrush(
        [new GradientStop(Color.FromArgb(0xD0, 0, 0, 0), 0.6), new GradientStop(Color.FromArgb(0, 0, 0, 0), 1)]));
    static readonly Brush SkirtBrush = Frozen(new LinearGradientBrush(Color.FromRgb(0x2E, 0x2F, 0x33), Color.FromRgb(0x09, 0x09, 0x0A), 90));
    static readonly Pen SkirtEdge = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(0x05, 0x05, 0x06)), 1));

    double _lastX, _dragValue;
    bool _dragging;

    public VolumeKnob()
    {
        Cursor = Cursors.Hand;
        Focusable = false;
    }

    double Clamp(double v) => Math.Round(Math.Clamp(v, Minimum, Maximum));

    double AngleFor(double v) => v >= Center
        ? (Maximum == Center ? 0 : Sweep * (v - Center) / (Maximum - Center))
        : (Minimum == Center ? 0 : -Sweep * (Center - v) / (Center - Minimum));

    protected override void OnRender(DrawingContext dc)
    {
        double size = Math.Min(ActualWidth, ActualHeight);
        if (size <= 0) return;
        var c = new Point(ActualWidth / 2, ActualHeight / 2);
        double ringR = size / 2 - 9;
        double knobR = ringR - 13;
        double angle = AngleFor(Value);
        bool enabled = IsEnabled;

        // Groove the glow sits in
        var track = Metal.Arc(c, ringR, -Sweep, Sweep);
        dc.DrawGeometry(null, TrackPen, track);
        dc.DrawGeometry(null, TrackLip, Metal.Arc(new Point(c.X, c.Y + 1.5), ringR, -Sweep, Sweep));

        // Marks at minimum, centre and maximum
        foreach (double a in new[] { -Sweep, 0, Sweep })
            dc.DrawEllipse(MarkBrush, null, Metal.Polar(c, ringR + 7, a), 1.6, 1.6);

        // Glowing arc from the centre value to the current value
        if (enabled && Math.Abs(angle) > 0.5)
        {
            var lit = Metal.Arc(c, ringR, 0, angle);
            foreach (var (alpha, width) in new[] { (0x18, 14.0), (0x30, 8.0), (0x80, 4.5), (0xFF, 2.2) })
            {
                var pen = new Pen(new SolidColorBrush(Color.FromArgb((byte)alpha, Accent.R, Accent.G, Accent.B)), width)
                { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                dc.DrawGeometry(null, pen, lit);
            }
        }

        // Knob: soft shadow, dark skirt, then the machined face
        dc.DrawEllipse(ShadowBrush, null, new Point(c.X, c.Y + knobR * 0.14), knobR * 1.2, knobR * 1.2);
        dc.DrawEllipse(SkirtBrush, SkirtEdge, c, knobR, knobR);
        double face = knobR * 0.9;
        dc.PushTransform(new TranslateTransform(c.X, c.Y));
        dc.DrawDrawing(Metal.BrushedFace(face));
        dc.Pop();

        // Position mark on the face
        dc.PushOpacity(enabled ? 1 : 0.3);
        dc.DrawLine(IndicatorPen, Metal.Polar(c, face * 0.58, angle), Metal.Polar(c, face * 0.84, angle));
        dc.Pop();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            Value = DefaultValue;
        }
        else
        {
            _dragging = true;
            _lastX = e.GetPosition(this).X;
            _dragValue = Value;
            CaptureMouse();
        }
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (!_dragging) return;
        double x = e.GetPosition(this).X;
        // Left/right, measured from the last position so pressing Shift mid-drag doesn't jump.
        double perPixel = (Maximum - Minimum) / 320 * (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 0.2 : 1);
        _dragValue = Math.Clamp(_dragValue + (x - _lastX) * perPixel, Minimum, Maximum);
        _lastX = x;
        Value = _dragValue;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => ReleaseMouseCapture();

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        _dragging = false;
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        Value += Math.Sign(e.Delta) * (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 1 : 5);
        e.Handled = true;
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == IsEnabledProperty) InvalidateVisual();
    }

    static T Frozen<T>(T f) where T : Freezable
    {
        f.Freeze();
        return f;
    }
}
