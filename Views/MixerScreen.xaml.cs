using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.ComponentModel;

namespace Unison.Views;

public partial class MixerScreen : UserControl
{
    const int DelayStep = 5;

    public MixerScreen()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is AppController old) old.PropertyChanged -= OnControllerChanged;
            if (e.NewValue is AppController now) now.PropertyChanged += OnControllerChanged;
        };
    }

    AppController Controller => (AppController)DataContext;

    // ---- Switching between the device columns and the effects panel ----

    void OpenEffects_Click(object sender, RoutedEventArgs e) => Controller.EffectsOpen = true;
    void CloseEffects_Click(object sender, RoutedEventArgs e) => Controller.EffectsOpen = false;

    void OnControllerChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(AppController.EffectsOpen)) return;
        bool open = Controller.EffectsOpen;
        // Not on screen (e.g. reset by Stop): just snap into place.
        Slide(open ? EffectsPanel : ColumnsPanel, open ? ColumnsPanel : EffectsPanel, forward: open, animate: IsVisible && Opacity > 0);
    }

    /// <summary>Slides <paramref name="hide"/> out and <paramref name="show"/> in, sideways.</summary>
    static void Slide(FrameworkElement show, FrameworkElement hide, bool forward, bool animate)
    {
        var duration = TimeSpan.FromMilliseconds(animate ? 300 : 0);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        double distance = 70;

        hide.IsHitTestVisible = false;
        var fadeOut = new DoubleAnimation(0, TimeSpan.FromMilliseconds(animate ? 200 : 0)) { EasingFunction = ease };
        fadeOut.Completed += (_, _) =>
        {
            if (!show.IsHitTestVisible) return; // switched back in the meantime
            hide.Visibility = Visibility.Hidden;
        };
        hide.BeginAnimation(OpacityProperty, fadeOut);
        ((TranslateTransform)hide.RenderTransform).BeginAnimation(TranslateTransform.XProperty,
            new DoubleAnimation(forward ? -distance : distance, duration) { EasingFunction = ease });

        show.Visibility = Visibility.Visible;
        show.IsHitTestVisible = true;
        Panel.SetZIndex(show, 1);
        Panel.SetZIndex(hide, 0);
        show.BeginAnimation(OpacityProperty, new DoubleAnimation(1, duration) { EasingFunction = ease });
        ((TranslateTransform)show.RenderTransform).BeginAnimation(TranslateTransform.XProperty,
            new DoubleAnimation(forward ? distance : -distance, 0, duration) { EasingFunction = ease });
    }

    static DeviceModel? ModelOf(object sender) => (sender as FrameworkElement)?.DataContext as DeviceModel;

    void Stop_Click(object sender, RoutedEventArgs e) => Controller.Stop();
    async void Measure_Click(object sender, RoutedEventArgs e) => await Controller.MeasureDelaysAsync();

    // ---- Delay pill: scroll or drag left/right; double-click resets to 0 ----

    double _lastX, _dragDelay;
    bool _dragging;

    void Delay_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (ModelOf(sender) is not { } d) return;
        int step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 1 : DelayStep;
        d.DelayMs += Math.Sign(e.Delta) * step;
        e.Handled = true;
    }

    void Delay_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (ModelOf(sender) is not { } d || sender is not IInputElement element) return;
        if (e.ClickCount == 2)
        {
            d.DelayMs = 0;
            return;
        }
        _dragging = true;
        _lastX = e.GetPosition(element).X;
        _dragDelay = d.DelayMs;
        element.CaptureMouse();
        e.Handled = true;
    }

    void Delay_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_dragging || ModelOf(sender) is not { } d || sender is not IInputElement element) return;
        double x = e.GetPosition(element).X;
        double perPixel = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 0.25 : 2;
        _dragDelay = Math.Clamp(_dragDelay + (x - _lastX) * perPixel, 0, 1000);
        _lastX = x;
        d.DelayMs = (int)Math.Round(_dragDelay);
    }

    void Delay_MouseUp(object sender, MouseButtonEventArgs e) => (sender as IInputElement)?.ReleaseMouseCapture();

    void Delay_LostMouseCapture(object sender, MouseEventArgs e)
    {
        _dragging = false;
    }
}
