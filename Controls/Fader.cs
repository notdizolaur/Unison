using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Unison.Controls;

/// <summary>
/// A vertical fader: a recessed slot that glows from the bottom up to the value, with a scale
/// alongside and a machined metal cap. Drag up/down or scroll (Shift for fine steps); click the
/// slot to jump there; double-click to return to the default.
/// </summary>
public sealed class Fader : FrameworkElement
{
    const double CapWidth = 46, CapHeight = 26;
    const double SlotWidth = 8;

    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(Fader),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault | FrameworkPropertyMetadataOptions.AffectsRender,
            null, (d, v) => Math.Round(Math.Clamp((double)v, 0, 100))));

    public static readonly DependencyProperty DefaultValueProperty = DependencyProperty.Register(
        nameof(DefaultValue), typeof(double), typeof(Fader), new PropertyMetadata(0.0));

    public static readonly DependencyProperty AccentProperty = DependencyProperty.Register(
        nameof(Accent), typeof(Color), typeof(Fader),
        new FrameworkPropertyMetadata(Color.FromRgb(0xFF, 0x7A, 0x2E), FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>0–100.</summary>
    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public double DefaultValue { get => (double)GetValue(DefaultValueProperty); set => SetValue(DefaultValueProperty, value); }
    public Color Accent { get => (Color)GetValue(AccentProperty); set => SetValue(AccentProperty, value); }

    static readonly Brush SlotFill = Frozen(new SolidColorBrush(Color.FromRgb(0x03, 0x03, 0x04)));
    static readonly Pen SlotLip = Frozen(new Pen(new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)), 1));
    static readonly Pen TickPen = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(0x4A, 0x4D, 0x53)), 1));
    static readonly Pen MajorTickPen = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(0x72, 0x75, 0x7B)), 1.2));
    static readonly Brush CapShadow = Frozen(new SolidColorBrush(Color.FromArgb(0x90, 0, 0, 0)));
    static readonly Brush CapFill = Frozen(new LinearGradientBrush(
        [new GradientStop(Color.FromRgb(0x4A, 0x4C, 0x51), 0), new GradientStop(Color.FromRgb(0x2A, 0x2B, 0x2F), 0.45),
         new GradientStop(Color.FromRgb(0x1C, 0x1D, 0x20), 0.55), new GradientStop(Color.FromRgb(0x2C, 0x2D, 0x31), 1)], 90));
    static readonly Pen CapEdge = Frozen(new Pen(new LinearGradientBrush(Color.FromRgb(0x6A, 0x6C, 0x72), Color.FromRgb(0x08, 0x08, 0x09), 90), 1));
    static readonly Pen CapGroove = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(0x0C, 0x0C, 0x0D)), 1));
    static readonly Pen CapGrooveLight = Frozen(new Pen(new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)), 1));

    double _lastY, _dragValue;
    bool _dragging;

    public Fader()
    {
        Cursor = Cursors.Hand;
        Focusable = false;
    }

    // Travel of the cap's centre line.
    double Top => CapHeight / 2 + 2;
    double Bottom => ActualHeight - CapHeight / 2 - 2;
    double YFor(double v) => Bottom - (Bottom - Top) * v / 100;
    double ValueAt(double y) => (Bottom - y) / Math.Max(1, Bottom - Top) * 100;

    protected override void OnRender(DrawingContext dc)
    {
        if (ActualHeight < CapHeight * 2) return;
        // Transparent background so the whole column is grabbable.
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));

        double cx = ActualWidth / 2;
        double y = YFor(Value);

        // Scale on both sides: ten steps, longer marks at 0, 50 and 100.
        for (int i = 0; i <= 10; i++)
        {
            double ty = YFor(i * 10);
            bool major = i % 5 == 0;
            double len = major ? 9 : 5;
            var pen = major ? MajorTickPen : TickPen;
            double gap = CapWidth / 2 + 5;
            dc.DrawLine(pen, new Point(cx - gap - len, ty), new Point(cx - gap, ty));
            dc.DrawLine(pen, new Point(cx + gap, ty), new Point(cx + gap + len, ty));
        }

        // Slot
        var slot = new Rect(cx - SlotWidth / 2, Top - 6, SlotWidth, Bottom - Top + 12);
        dc.DrawRoundedRectangle(null, SlotLip, new Rect(slot.X, slot.Y + 1.2, slot.Width, slot.Height), SlotWidth / 2, SlotWidth / 2);
        dc.DrawRoundedRectangle(SlotFill, null, slot, SlotWidth / 2, SlotWidth / 2);

        // Glow from the bottom up to the cap
        if (Value > 0)
        {
            var from = new Point(cx, Bottom + 2);
            var to = new Point(cx, y);
            foreach (var (alpha, width) in new[] { (0x14, 16.0), (0x2C, 9.0), (0x80, 4.5), (0xFF, 2.2) })
            {
                var pen = new Pen(new SolidColorBrush(Color.FromArgb((byte)alpha, Accent.R, Accent.G, Accent.B)), width)
                { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                dc.DrawLine(pen, from, to);
            }
        }

        // Cap: shadow, metal body, a groove across the middle that lights up in the accent
        var cap = new Rect(cx - CapWidth / 2, y - CapHeight / 2, CapWidth, CapHeight);
        dc.DrawRoundedRectangle(CapShadow, null, new Rect(cap.X - 1, cap.Y + 4, cap.Width + 2, cap.Height + 2), 7, 7);
        dc.DrawRoundedRectangle(CapFill, CapEdge, cap, 6, 6);
        for (int i = -1; i <= 1; i += 2)
        {
            double gy = y + i * 6.5;
            dc.DrawLine(CapGroove, new Point(cap.Left + 8, gy), new Point(cap.Right - 8, gy));
            dc.DrawLine(CapGrooveLight, new Point(cap.Left + 8, gy + 1), new Point(cap.Right - 8, gy + 1));
        }
        var indicator = new Pen(new SolidColorBrush(Value > 0 ? Accent : Color.FromRgb(0xC8, 0xCA, 0xCE)), 2)
        { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        dc.DrawLine(indicator, new Point(cap.Left + 7, y), new Point(cap.Right - 7, y));
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (e.ClickCount == 2)
        {
            Value = DefaultValue;
            return;
        }
        double y = e.GetPosition(this).Y;
        // Clicking beside the cap jumps there; grabbing the cap keeps it where it is.
        if (Math.Abs(y - YFor(Value)) > CapHeight / 2) Value = ValueAt(y);
        _dragging = true;
        _lastY = y;
        _dragValue = Value;
        CaptureMouse();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (!_dragging) return;
        double y = e.GetPosition(this).Y;
        double perPixel = 100 / Math.Max(1, Bottom - Top) * (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 0.2 : 1);
        _dragValue = Math.Clamp(_dragValue + (_lastY - y) * perPixel, 0, 100);
        _lastY = y;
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

    static T Frozen<T>(T f) where T : Freezable
    {
        f.Freeze();
        return f;
    }
}
