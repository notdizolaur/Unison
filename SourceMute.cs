using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;

namespace Unison;

/// <summary>
/// Mutes the capture device while Unison runs, unless the user ticks it. Windows loopback
/// capture is taken before the device's mute, so the other outputs still get full audio.
/// The device's original mute state is always put back afterwards.
/// </summary>
sealed class SourceMute(AppSettings settings)
{
    MMDevice? _device;
    bool _originalMute;

    /// <summary>Sets whether <paramref name="device"/> is heard directly.</summary>
    public void Apply(MMDevice device, bool audible)
    {
        if (_device?.ID != device.ID)
        {
            Restore();
            _originalMute = device.AudioEndpointVolume.Mute;
            _device = device;
            settings.MutedDeviceId = device.ID;
            settings.MutedDeviceOriginalMute = _originalMute;
            settings.Save();
        }
        device.AudioEndpointVolume.Mute = !audible;
    }

    /// <summary>Puts the device's mute state back the way it was.</summary>
    public void Restore()
    {
        if (_device == null) return;
        try { _device.AudioEndpointVolume.Mute = _originalMute; }
        catch (COMException) { /* device was unplugged */ }
        _device = null;
        settings.MutedDeviceId = null;
        settings.Save();
    }

    /// <summary>Undoes a mute left behind if Unison closed without cleaning up.</summary>
    public static void RecoverFromLastRun(AppSettings settings)
    {
        if (settings.MutedDeviceId == null) return;
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            using var device = enumerator.GetDevice(settings.MutedDeviceId);
            device.AudioEndpointVolume.Mute = settings.MutedDeviceOriginalMute;
        }
        catch (COMException) { /* device no longer exists */ }
        settings.MutedDeviceId = null;
        settings.Save();
    }
}
