using System.IO;
using System.Text.Json;

namespace Unison;

/// <summary>Remembers the chosen capture device and each output's settings between runs.</summary>
sealed class AppSettings
{
    static readonly string AppData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    static readonly string FilePath = Path.Combine(AppData, "Unison", "settings.json");
    /// <summary>Where settings lived while the app was called MultiPut.</summary>
    static readonly string OldFolder = Path.Combine(AppData, "MultiPut");

    public string? SourceId { get; set; }
    public Dictionary<string, DeviceSettings> Devices { get; set; } = new();
    public EffectsSettings Effects { get; set; } = new();

    /// <summary>
    /// Set while Unison has changed a device's mute state, so the original state can be
    /// restored on the next start if the app was closed without cleaning up.
    /// </summary>
    public string? MutedDeviceId { get; set; }
    public bool MutedDeviceOriginalMute { get; set; }

    public DeviceSettings For(string deviceId)
    {
        if (!Devices.TryGetValue(deviceId, out var settings))
            Devices[deviceId] = settings = new DeviceSettings();
        return settings;
    }

    /// <summary>Format version, used to upgrade settings saved by older versions.</summary>
    public int Version { get; set; }
    const int CurrentVersion = 2;

    readonly object _saveLock = new();

    public static AppSettings Load()
    {
        AppSettings settings = new();
        try
        {
            string folder = Path.GetDirectoryName(FilePath)!;
            if (!Directory.Exists(folder) && Directory.Exists(OldFolder))
                Directory.Move(OldFolder, folder);
            if (File.Exists(FilePath))
                settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // Unreadable settings: start fresh.
        }

        if (settings.Version < 2)
        {
            // Effects became on-by-default in version 2.
            foreach (var device in settings.Devices.Values) device.FxEnabled = true;
        }
        settings.Version = CurrentVersion;
        return settings;
    }

    /// <summary>Writes the settings to disk. Safe to call from any thread.</summary>
    public void Save()
    {
        lock (_saveLock)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                // Not worth interrupting the user over (InvalidOperationException: changed mid-save; the next save catches up).
            }
        }
    }
}

sealed class DeviceSettings
{
    public bool Enabled { get; set; }
    /// <summary>Loudness in percent of the original: 100 = unchanged, 50 = half, 250 = 2.5×.</summary>
    public int Volume { get; set; } = 100;
    public int DelayMs { get; set; }
    public bool Muted { get; set; }
    /// <summary>Which of the disc colourways this device uses; -1 until one is picked at random.</summary>
    public int Disc { get; set; } = -1;
    /// <summary>Whether this output's effects are switched on.</summary>
    public bool FxEnabled { get; set; } = true;
}

/// <summary>The effects panel's sliders, in percent.</summary>
sealed class EffectsSettings
{
    public int Reverb { get; set; }
    public int Echo { get; set; }
    public int Muffle { get; set; }
    public int Bass { get; set; }
    public int Master { get; set; } = 100;
}
