using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using NAudio.CoreAudioApi;

namespace Unison;

/// <summary>
/// Everything the two screens show and do: the device list, the chosen capture device,
/// starting and stopping the engine, live mixing changes, metering and delay measurement.
/// </summary>
public sealed class AppController : INotifyPropertyChanged, IDisposable
{
    const double MeterIntervalMs = 33;

    readonly AudioEngine _engine = new();
    readonly AppSettings _settings = AppSettings.Load();
    readonly SourceMute _sourceMute;
    readonly DispatcherTimer _meterTimer = new() { Interval = TimeSpan.FromMilliseconds(MeterIntervalMs) };
    int _tick;
    DeviceModel? _source;
    bool _isRunning, _isMeasuring;

    public AppController()
    {
        SourceMute.RecoverFromLastRun(_settings);
        _sourceMute = new SourceMute(_settings);
        _meterTimer.Tick += (_, _) => OnMeterTick();
        ApplyEffects();

        var dispatcher = Dispatcher.CurrentDispatcher;
        _engine.OutputFailed += (id, ex) => dispatcher.BeginInvoke(() => OnOutputFailed(id, ex));
        _engine.CaptureFailed += ex => dispatcher.BeginInvoke(() =>
        {
            Stop();
            ShowMessage?.Invoke($"Capturing stopped: {ex.Message}");
        });
    }

    /// <summary>Asks the window to show a message to the user.</summary>
    public event Action<string>? ShowMessage;
    /// <summary>Raised when the engine starts or stops, so the window can switch screens.</summary>
    public event Action? RunningChanged;

    public ObservableCollection<DeviceModel> Devices { get; } = [];
    /// <summary>The panels on the mixing screen: the ticked outputs, plus the capture device if it's ticked.</summary>
    public ObservableCollection<DeviceModel> ActiveStrips { get; } = [];

    public DeviceModel? Source
    {
        get => _source;
        private set
        {
            if (_source == value) return;
            if (_source != null)
            {
                _source.IsSource = false;
                _source.IsOn = _settings.For(_source.Id).Enabled;
            }
            _source = value;
            if (_source != null)
            {
                _source.IsSource = true;
                _source.IsOn = false; // the capture device always starts muted
                _source.IsMuted = false;
                _settings.SourceId = _source.Id;
                _settings.Save();
            }
            OnPropertyChanged();
            OnPropertyChanged(nameof(CaptureLine));
        OnPropertyChanged(nameof(EffectsTargetText));
        }
    }

    /// <summary>How many outputs are switched on, as two digits for the display.</summary>
    public string SelectedOutputText => Devices.Count(d => d.IsOn && !d.IsSource).ToString("00");

    public bool IsRunning { get => _isRunning; private set => Set(ref _isRunning, value); }
    public bool IsMeasuring { get => _isMeasuring; private set => Set(ref _isMeasuring, value); }

    /// <summary>One line for the mixing screen: "Capturing · Headphone · Realtek Audio · 48 kHz · 2 ch".</summary>
    public string CaptureLine
    {
        get
        {
            if (Source == null) return "";
            var parts = new List<string> { "Capturing", Source.Title };
            if (!string.IsNullOrEmpty(Source.Subtitle)) parts.Add(Source.Subtitle);
            if (_engine.SourceFormat is { } f)
            {
                parts.Add($"{f.SampleRate / 1000.0:0.#} kHz");
                parts.Add($"{f.Channels} ch");
            }
            return string.Join("  ·  ", parts);
        }
    }

    // ---------------- Devices ----------------

    public void LoadDevices()
    {
        if (IsRunning) Stop();

        foreach (var d in Devices) d.PropertyChanged -= OnDevicePropertyChanged;
        foreach (var d in Devices) d.Device.Dispose();
        Devices.Clear();
        _source = null;

        using var enumerator = new MMDeviceEnumerator();
        string? defaultId = null;
        if (enumerator.TryGetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia, out var def))
        {
            defaultId = def.ID;
            def.Dispose();
        }

        foreach (var device in enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
        {
            var s = _settings.For(device.ID);
            if (s.Disc < 0) s.Disc = PickDisc();
            var model = new DeviceModel(device, device.ID == defaultId)
            {
                IsOn = s.Enabled,
                Gain = Math.Clamp(s.Volume, 50, 250) - 100,
                DelayMs = s.DelayMs,
                IsMuted = s.Muted,
                Disc = s.Disc,
                FxEnabled = s.FxEnabled,
            };
            model.PropertyChanged += OnDevicePropertyChanged;
            Devices.Add(model);
        }

        Source = Devices.FirstOrDefault(d => d.Id == _settings.SourceId)
                 ?? Devices.FirstOrDefault(d => d.IsDefault)
                 ?? Devices.FirstOrDefault();
        OnPropertyChanged(nameof(Source));
        OnPropertyChanged(nameof(SelectedOutputText));
    }

    /// <summary>Picks a random disc colourway, preferring ones no other device uses yet.</summary>
    int PickDisc()
    {
        var used = _settings.Devices.Values.Select(d => d.Disc).Where(d => d >= 0).ToHashSet();
        var free = Enumerable.Range(0, Controls.DiscPresets.All.Length).Where(i => !used.Contains(i)).ToList();
        return free.Count > 0 ? free[Random.Shared.Next(free.Count)] : Random.Shared.Next(Controls.DiscPresets.All.Length);
    }

    /// <summary>Numbers the panels on the mixing screen: OUT 01, OUT 02… and SOURCE.</summary>
    void TagStrips()
    {
        int n = 0;
        foreach (var d in ActiveStrips) d.ChannelTag = d.IsSource ? "Source" : $"Out {++n:00}";
        OnPropertyChanged(nameof(EffectsTargetText));
    }

    /// <summary>Moves the capture selection to the next (+1) or previous (-1) device.</summary>
    public void CycleSource(int direction)
    {
        if (Devices.Count == 0) return;
        int i = Source == null ? 0 : Devices.IndexOf(Source);
        Source = Devices[(i + direction + Devices.Count) % Devices.Count];
    }

    // ---------------- Start / stop ----------------

    /// <summary>
    /// Opens the capture and output devices on a background thread (that's the slow part), then
    /// fills the mixing screen. The screen switch itself waits for <see cref="RevealMixer"/>, so
    /// the device screen can finish its start animation while the mixer builds.
    /// </summary>
    public async Task<bool> StartAsync()
    {
        if (IsRunning) return false;
        if (Source == null)
        {
            ShowMessage?.Invoke("No playback devices were found.");
            return false;
        }

        var source = Source;
        bool sourceAudible = source.IsOn && !source.IsMuted;
        var outputs = Devices.Where(d => d.IsOn && !d.IsSource)
                             .Select(d => (Model: d, Volume: EffectiveVolume(d), d.DelayMs, d.FxEnabled))
                             .ToList();
        var errors = new Dictionary<DeviceModel, string>();

        try
        {
            await Task.Run(() =>
            {
                _engine.Start(source.Device);
                foreach (var (model, volume, delay, fx) in outputs)
                {
                    try
                    {
                        _engine.AddOutput(model.Device, volume, delay, fx);
                    }
                    catch (Exception ex) when (ex is COMException or ArgumentException or InvalidOperationException or NotSupportedException)
                    {
                        errors[model] = ex.Message;
                    }
                }
                try
                {
                    _sourceMute.Apply(source.Device, sourceAudible); // muted while running unless switched on
                }
                catch (COMException ex)
                {
                    errors[source] = "couldn't mute: " + ex.Message;
                }
            });
        }
        catch (Exception ex) when (ex is COMException or NotSupportedException or InvalidOperationException)
        {
            _engine.Stop();
            ShowMessage?.Invoke($"Couldn't capture from {source.Title}:\n{ex.Message}");
            return false;
        }

        ActiveStrips.Clear();
        foreach (var d in Devices)
        {
            d.Error = errors.GetValueOrDefault(d);
            d.Measured = null;
            d.Level = d.Peak = 0;
            if (d.IsOn) ActiveStrips.Add(d);
        }
        TagStrips();

        IsRunning = true;
        OnPropertyChanged(nameof(CaptureLine));
        OnPropertyChanged(nameof(EffectsTargetText));
        UpdateStatuses();
        _meterTimer.Start();

        // The source's mute state may have changed while the devices were opening.
        if (source.IsOn && !source.IsMuted != sourceAudible) ApplySourceMute();
        return true;
    }

    /// <summary>Switches to the mixing screen after <see cref="StartAsync"/>.</summary>
    public void RevealMixer()
    {
        if (IsRunning) RunningChanged?.Invoke();
    }

    /// <summary>
    /// Shows the mixing screen with up to three devices and moving meters, without playing
    /// or muting anything. Used to look at the design (Unison.exe --preview).
    /// </summary>
    public void StartPreview()
    {
        _preview = true;
        ActiveStrips.Clear();
        foreach (var d in Devices.Where(d => !d.IsSource).Take(2)) ActiveStrips.Add(d);
        if (Source != null) ActiveStrips.Add(Source);
        foreach (var d in ActiveStrips) d.Status = d.IsSource ? "Direct" : "61 ms buffer · +12 ppm";
        if (ActiveStrips.FirstOrDefault() is { } first) first.Measured = "Measured 142 ms";
        TagStrips();
        IsRunning = true;
        _meterTimer.Start();
        RunningChanged?.Invoke();
    }

    bool _preview;

    public void Stop()
    {
        _preview = false;
        _meterTimer.Stop();
        _engine.Stop();
        _sourceMute.Restore();
        _settings.Save();
        ActiveStrips.Clear();
        IsRunning = false;
        EffectsOpen = false;
        RunningChanged?.Invoke();
    }

    // ---------------- Effects panel ----------------

    bool _effectsOpen;
    /// <summary>Whether the mixing screen shows the effects panel instead of the device columns.</summary>
    public bool EffectsOpen { get => _effectsOpen; set => Set(ref _effectsOpen, value); }

    // Slider positions in percent (0–100), saved between runs.
    public int Reverb { get => _settings.Effects.Reverb; set => SetEffect(value, v => _settings.Effects.Reverb = v); }
    public int Echo { get => _settings.Effects.Echo; set => SetEffect(value, v => _settings.Effects.Echo = v); }
    public int Muffle { get => _settings.Effects.Muffle; set => SetEffect(value, v => _settings.Effects.Muffle = v); }
    public int Bass { get => _settings.Effects.Bass; set => SetEffect(value, v => _settings.Effects.Bass = v); }
    public int Master { get => _settings.Effects.Master; set => SetEffect(value, v => _settings.Effects.Master = v); }

    /// <summary>Which outputs the effects apply to, for the panel: "Speaker · Headphone", or a hint.</summary>
    public string EffectsTargetText
    {
        get
        {
            var names = ActiveStrips.Where(d => !d.IsSource && d.FxEnabled).Select(d => d.Title).ToList();
            return names.Count == 0 ? "No outputs have FX switched on" : "On  ·  " + string.Join("  ·  ", names);
        }
    }

    void SetEffect(int value, Action<int> store, [CallerMemberName] string? name = null)
    {
        store(Math.Clamp(value, 0, 100));
        ApplyEffects();
        OnPropertyChanged(name);
    }

    void ApplyEffects()
    {
        var fx = _engine.Effects;
        var s = _settings.Effects;
        fx.Reverb = s.Reverb / 100f;
        fx.Echo = s.Echo / 100f;
        fx.Muffle = s.Muffle / 100f;
        fx.Bass = s.Bass / 100f;
        fx.Master = s.Master / 100f;
    }

    static float EffectiveVolume(DeviceModel d) => d.IsMuted ? 0f : (float)((100 + d.Gain) / 100);

    void ApplySourceMute()
    {
        if (Source == null) return;
        try
        {
            _sourceMute.Apply(Source.Device, audible: Source.IsOn && !Source.IsMuted);
            Source.Error = null;
        }
        catch (COMException ex)
        {
            Source.Error = "couldn't mute: " + ex.Message;
        }
    }

    void OnOutputFailed(string id, Exception ex)
    {
        _engine.RemoveOutput(id);
        var d = Devices.FirstOrDefault(m => m.Id == id);
        if (d != null) d.Error = ex.Message;
        UpdateStatuses();
    }

    // ---------------- Live changes ----------------

    void OnDevicePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not DeviceModel d) return;
        var s = _settings.For(d.Id);
        if (e.PropertyName is nameof(DeviceModel.IsOn) or nameof(DeviceModel.IsSource))
            OnPropertyChanged(nameof(SelectedOutputText));

        switch (e.PropertyName)
        {
            case nameof(DeviceModel.IsOn) when !d.IsSource:
                s.Enabled = d.IsOn;
                _settings.Save();
                break;

            case nameof(DeviceModel.Gain):
                s.Volume = (int)(100 + d.Gain);
                if (_engine.GetStream(d.Id) is { } gainStream) gainStream.Volume = EffectiveVolume(d);
                break;

            case nameof(DeviceModel.IsMuted) when d.IsSource:
                if (IsRunning && !_preview) ApplySourceMute();
                break;

            case nameof(DeviceModel.IsMuted):
                s.Muted = d.IsMuted;
                if (_engine.GetStream(d.Id) is { } muteStream) muteStream.Volume = EffectiveVolume(d);
                break;

            case nameof(DeviceModel.FxEnabled):
                s.FxEnabled = d.FxEnabled;
                if (_engine.GetStream(d.Id) is { } fxStream) fxStream.FxEnabled = d.FxEnabled;
                OnPropertyChanged(nameof(EffectsTargetText));
                _settings.Save();
                break;

            case nameof(DeviceModel.DelayMs):
                s.DelayMs = d.DelayMs;
                d.Measured = null; // an old measurement no longer applies
                if (_engine.GetStream(d.Id) is { } delayStream) delayStream.DelayMs = d.DelayMs;
                break;
        }
    }

    // ---------------- Metering and status ----------------

    void OnMeterTick()
    {
        double fall = Math.Pow(0.5, MeterIntervalMs / 120); // level halves every 120 ms
        int index = 0;
        foreach (var d in ActiveStrips)
        {
            float peak = _preview
                ? (float)(0.35 + 0.3 * Math.Abs(Math.Sin(_tick * 0.13 + index++)) * Random.Shared.NextDouble())
                : d.IsSource ? _engine.TakeSourcePeak() : _engine.GetStream(d.Id)?.TakePeak() ?? 0;
            d.Level = Math.Max(peak, d.Level * fall);

            d.PeakAge += MeterIntervalMs;
            if (peak >= d.Peak) { d.Peak = peak; d.PeakAge = 0; }
            else if (d.PeakAge > 1200) d.Peak *= 0.9;
        }

        if (++_tick % 8 == 0 && !_preview) UpdateStatuses();
    }

    void UpdateStatuses()
    {
        foreach (var d in ActiveStrips)
        {
            if (d.Error != null) { d.Status = "Error: " + d.Error; continue; }
            if (d.IsSource) { d.Status = d.IsMuted ? "Muted" : "Playing directly"; continue; }

            var stream = _engine.GetStream(d.Id);
            if (stream == null) d.Status = "Off";
            else if (!stream.IsPlaying) d.Status = "Waiting for audio";
            else d.Status = $"{stream.BufferedMs:0} ms buffer · {stream.SpeedAdjustPpm:+0;-0;0} ppm";
        }
    }

    // ---------------- Delay measurement ----------------

    public async Task MeasureDelaysAsync()
    {
        if (Source == null || IsMeasuring) return;
        var targets = ActiveStrips.Where(d => !d.IsSource && _engine.GetStream(d.Id) != null).ToList();
        if (targets.Count == 0) return;

        IsMeasuring = true;
        foreach (var d in targets) d.Measured = "Measuring…";
        try
        {
            var results = await DelayMeter.MeasureAsync(Source.Device, targets.Select(d => d.Device).ToList());
            foreach (var d in targets)
            {
                d.Measured = results.TryGetValue(d.Id, out var r)
                    ? r.Problem != null ? "No match" : $"Measured {r.DelayMs:0} ms"
                    : null;
            }
            if (results.Values.Any(r => r.Problem != null))
                ShowMessage?.Invoke("Some outputs couldn't be measured: " +
                                    results.Values.First(r => r.Problem != null).Problem +
                                    ".\nMake sure audio is playing while measuring.");
        }
        catch (Exception ex) when (ex is COMException or NotSupportedException or InvalidOperationException)
        {
            foreach (var d in targets) d.Measured = null;
            ShowMessage?.Invoke($"Couldn't measure: {ex.Message}");
        }
        finally
        {
            IsMeasuring = false;
        }
    }

    // ---------------- Plumbing ----------------

    public void Dispose()
    {
        _meterTimer.Stop();
        _engine.Dispose();
        _sourceMute.Restore();
        _settings.Save();
        foreach (var d in Devices) d.Device.Dispose();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        OnPropertyChanged(name);
    }
}
