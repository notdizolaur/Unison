using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Unison.Views;

public partial class DeviceScreen : UserControl
{
    /// <summary>Shortest time the ring takes to fill, so a fast start still reads as an animation.</summary>
    const int MinimumLoadMs = 450;

    bool _starting;

    public DeviceScreen() => InitializeComponent();

    AppController Controller => (AppController)DataContext;

    void Previous_Click(object sender, RoutedEventArgs e) => Controller.CycleSource(-1);
    void Next_Click(object sender, RoutedEventArgs e) => Controller.CycleSource(+1);
    void Refresh_Click(object sender, RoutedEventArgs e) => Controller.LoadDevices();

    async void Start_Click(object sender, RoutedEventArgs e)
    {
        if (_starting) return;
        _starting = true;
        IsHitTestVisible = false; // no changes while the devices open
        StartButton.Tag = "Loading";
        StartRing.Begin();
        var clock = Stopwatch.StartNew();

        try
        {
            if (!await Controller.StartAsync())
                return;

            // The mixing screen sits invisibly behind this one: let it lay out and draw its
            // new columns before it's shown, so the switch itself is smooth.
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
            int left = MinimumLoadMs - (int)clock.ElapsedMilliseconds;
            if (left > 0) await Task.Delay(left);

            await StartRing.CompleteAsync();
            Controller.RevealMixer();
            await Task.Delay(350); // let this screen fade out before clearing the ring
        }
        finally
        {
            StartRing.Reset();
            StartButton.Tag = null;
            IsHitTestVisible = true;
            _starting = false;
        }
    }
}
