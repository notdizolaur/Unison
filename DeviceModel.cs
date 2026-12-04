using System.ComponentModel;
using System.Runtime.CompilerServices;
using NAudio.CoreAudioApi;

namespace Unison;

/// <summary>One playback device as shown on the device and mixing screens.</summary>
public sealed class DeviceModel : INotifyPropertyChanged
{
    bool _isSource, _isOn, _isMuted;
    double _gain, _level, _peak;
    int _delayMs;
    string _status = "";
    string? _measured;

    public DeviceModel(MMDevice device, bool isDefault)
    {
        Device = device;
        Id = device.ID;
        IsDefault = isDefault;
        (Title, Subtitle) = SplitName(device.FriendlyName);
    }

    public MMDevice Device { get; }
    public string Id { get; }
    public bool IsDefault { get; }
    /// <summary>The device's own name, e.g. "HEADPHONE".</summary>
    public string Title { get; }
    /// <summary>The hardware behind it, e.g. "REALTEK AUDIO".</summary>
    public string Subtitle { get; }

    public bool IsSource { get => _isSource; set => Set(ref _isSource, value); }

    /// <summary>For outputs: play on this device. For the capture source: hear it directly.</summary>
    public bool IsOn { get => _isOn; set => Set(ref _isOn, value); }

    /// <summary>Loudness change in percent: 0 = unchanged, -50 = half, +150 = 2.5×.</summary>
    public double Gain
    {
        get => _gain;
        set { if (Set(ref _gain, Math.Clamp(Math.Round(value), -50, 150))) OnPropertyChanged(nameof(GainText)); }
    }

    public string GainText => Gain switch { > 0 => $"+{Gain:0}", 0 => "0", _ => $"-{-Gain:0}" };

    public int DelayMs
    {
        get => _delayMs;
        set { if (Set(ref _delayMs, Math.Clamp(value, 0, 1000))) OnPropertyChanged(nameof(DelayText)); }
    }

    public string DelayText => DelayMs.ToString();

    public bool IsMuted
    {
        get => _isMuted;
        set { if (Set(ref _isMuted, value)) OnPropertyChanged(nameof(IsPlaying)); }
    }

    /// <summary>The opposite of <see cref="IsMuted"/>: the headphone button is pushed in while playing.</summary>
    public bool IsPlaying { get => !IsMuted; set => IsMuted = !value; }

    bool _fxEnabled;
    public bool FxEnabled { get => _fxEnabled; set => Set(ref _fxEnabled, value); }

    int _disc;
    /// <summary>Index into the disc colourways (see Controls.DiscPresets).</summary>
    public int Disc
    {
        get => _disc;
        set { if (Set(ref _disc, value)) OnPropertyChanged(nameof(LevelBrush)); }
    }

    /// <summary>The level bar takes the colour of the device's disc.</summary>
    public System.Windows.Media.Brush LevelBrush
    {
        get
        {
            var brush = new System.Windows.Media.SolidColorBrush(Controls.DiscPresets.Get(Disc).Bar);
            brush.Freeze();
            return brush;
        }
    }

    string _channelTag = "";
    /// <summary>"OUT 01", "OUT 02"… or "SOURCE", shown on the disc's front panel.</summary>
    public string ChannelTag { get => _channelTag; set => Set(ref _channelTag, value); }

    /// <summary>The device's type, shown on the right of the front panel.</summary>
    public string Kind => GuessKind(Title);

    static string GuessKind(string title)
    {
        string t = title.ToUpperInvariant();
        if (t.Contains("HEADPHONE") || t.Contains("HEADSET")) return "HEADPHONES";
        if (t.Contains("SPEAKER")) return "SPEAKERS";
        if (t.Contains("HDMI") || t.Contains("DISPLAY") || t.Contains("MONITOR")) return "DISPLAY";
        return "OUTPUT";
    }

    /// <summary>Current level (0–1) for the meter.</summary>
    public double Level { get => _level; set => Set(ref _level, value); }
    /// <summary>Recent peak (0–1) for the meter's peak-hold segment.</summary>
    public double Peak { get => _peak; set => Set(ref _peak, value); }
    public double PeakAge { get; set; }

    public string Status { get => _status; set => Set(ref _status, value); }
    public string? Measured { get => _measured; set => Set(ref _measured, value); }
    public string? Error { get; set; }

    /// <summary>"Headphone (Realtek(R) Audio)" → ("Headphone", "Realtek Audio").</summary>
    static (string, string) SplitName(string name)
    {
        name = name.Replace("(R)", "").Replace("®", "").Replace("(TM)", "").Replace("™", "");
        int open = name.IndexOf(" (", StringComparison.Ordinal);
        if (open < 0) return (name.Trim(), "");
        string title = name[..open].Trim();
        string sub = name[(open + 2)..].Trim();
        if (sub.EndsWith(')')) sub = sub[..^1];
        return (title, sub.Trim());
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(name);
        return true;
    }
}
