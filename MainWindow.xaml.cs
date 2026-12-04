using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Unison.Views;

namespace Unison;

public partial class MainWindow : Window
{
    readonly AppController _controller = new();
    readonly DeviceScreen _deviceScreen;
    readonly MixerScreen _mixerScreen;
    FrameworkElement? _current;
    bool _minimizedByUs, _minimizing;

    public MainWindow()
    {
        InitializeComponent();
        _deviceScreen = new DeviceScreen { DataContext = _controller };
        _mixerScreen = new MixerScreen { DataContext = _controller };

        // Both screens stay in the window. The hidden one is fully transparent and ignores the
        // mouse, which lets the mixing screen build its columns before it's revealed.
        foreach (var screen in new FrameworkElement[] { _mixerScreen, _deviceScreen })
        {
            screen.Opacity = 0;
            screen.IsHitTestVisible = false;
            screen.RenderTransform = new TranslateTransform();
            Screens.Children.Add(screen);
        }

        _controller.ShowMessage += message =>
            MessageBox.Show(this, message, "Unison", MessageBoxButton.OK, MessageBoxImage.Information);
        _controller.RunningChanged += () => ShowScreen(_controller.IsRunning ? _mixerScreen : _deviceScreen, forward: _controller.IsRunning);

        Loaded += (_, _) =>
        {
            _controller.LoadDevices();
            ShowScreen(_deviceScreen, forward: true);
            var args = Environment.GetCommandLineArgs();
            if (args.Contains("--preview")) _controller.StartPreview();
            if (args.Contains("--effects")) { _controller.StartPreview(); _controller.EffectsOpen = true; }
        };
        Closing += (_, _) => _controller.Dispose();
        StateChanged += OnStateChanged;
    }

    /// <summary>Swaps the visible screen with a short fade and slide.</summary>
    void ShowScreen(FrameworkElement screen, bool forward)
    {
        if (_current == screen) return;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var duration = TimeSpan.FromMilliseconds(260);

        if (_current is { } old)
        {
            old.IsHitTestVisible = false;
            Panel.SetZIndex(old, 0);
            old.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
            ((TranslateTransform)old.RenderTransform).BeginAnimation(TranslateTransform.XProperty,
                new DoubleAnimation(forward ? -40 : 40, duration) { EasingFunction = ease });
        }

        _current = screen;
        screen.IsHitTestVisible = true;
        Panel.SetZIndex(screen, 1);
        screen.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, duration) { EasingFunction = ease });
        ((TranslateTransform)screen.RenderTransform).BeginAnimation(TranslateTransform.XProperty,
            new DoubleAnimation(forward ? 40 : -40, 0, duration) { EasingFunction = ease });
    }

    void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    // ---- Minimize: shrink and drop toward the taskbar, then minimize; grow back on restore ----

    // The window is transparent, so animating it live means redrawing every shadow, blur and
    // meter each frame. Instead the window is photographed once and only that picture moves.

    void Minimize_Click(object sender, RoutedEventArgs e)
    {
        if (_minimizing) return;
        _minimizing = true;

        var dpi = VisualTreeHelper.GetDpi(this);
        var picture = new RenderTargetBitmap(
            (int)Math.Ceiling(Frame.ActualWidth * dpi.DpiScaleX), (int)Math.Ceiling(Frame.ActualHeight * dpi.DpiScaleY),
            dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        picture.Render(Frame);
        picture.Freeze();
        Snapshot.Source = picture;
        Snapshot.Visibility = Visibility.Visible;
        Root.Visibility = Visibility.Hidden;

        var duration = TimeSpan.FromMilliseconds(200);
        var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
        AnimateSnapshot(scale: 0.8, shift: 160, opacity: 0, duration, ease, () =>
        {
            _minimizing = false;
            _minimizedByUs = true;
            WindowState = WindowState.Minimized;
        });
    }

    void OnStateChanged(object? sender, EventArgs e)
    {
        if (WindowState == WindowState.Minimized || !_minimizedByUs) return;
        _minimizedByUs = false;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        AnimateSnapshot(scale: 1, shift: 0, opacity: 1, TimeSpan.FromMilliseconds(240), ease, () =>
        {
            Root.Visibility = Visibility.Visible;
            Snapshot.Visibility = Visibility.Collapsed;
            Snapshot.Source = null;
        });
    }

    void AnimateSnapshot(double scale, double shift, double opacity, TimeSpan duration, IEasingFunction ease, Action done)
    {
        var fade = new DoubleAnimation(opacity, duration) { EasingFunction = ease };
        fade.Completed += (_, _) => done();
        SnapScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(scale, duration) { EasingFunction = ease });
        SnapScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(scale, duration) { EasingFunction = ease });
        SnapShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(shift, duration) { EasingFunction = ease });
        Snapshot.BeginAnimation(OpacityProperty, fade);
    }

    void Close_Click(object sender, RoutedEventArgs e) => Close();
}
