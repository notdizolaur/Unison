using System.Buffers.Binary;
using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Unison;

/// <summary>
/// Captures whatever one playback device is playing (WASAPI loopback) and feeds it to
/// any number of other playback devices, each through its own <see cref="OutputStream"/>.
/// </summary>
sealed class AudioEngine : IDisposable
{
    const int CaptureBufferMs = 20;
    const int OutputLatencyMs = 50;

    static readonly Guid FloatSubtype = new("00000003-0000-0010-8000-00aa00389b71");
    static readonly Guid PcmSubtype = new("00000001-0000-0010-8000-00aa00389b71");

    sealed record Output(WasapiPlayer Player, OutputStream Stream);

    readonly Dictionary<string, Output> _outputs = new();
    volatile OutputStream[] _streams = [];
    WasapiRecorder? _capture;
    float[] _samples = [];
    readonly object _peakLock = new();
    float _sourcePeak;

    /// <summary>Raised on a background thread when an output device fails (e.g. unplugged).</summary>
    public event Action<string, Exception>? OutputFailed;
    /// <summary>Raised on a background thread when capture fails.</summary>
    public event Action<Exception>? CaptureFailed;

    public WaveFormat? SourceFormat { get; private set; }
    public bool Running => _capture != null;

    public void Start(MMDevice source)
    {
        Stop();

        var capture = new WasapiRecorderBuilder()
            .WithDevice(source)
            .WithLoopbackCapture()
            .WithBufferLength(CaptureBufferMs)
            .WithMmcssThreadPriority("Audio")
            .Build();

        if (!IsSupported(capture.WaveFormat))
        {
            capture.Dispose();
            throw new NotSupportedException($"Unsupported capture format: {capture.WaveFormat}");
        }

        SourceFormat = capture.WaveFormat;
        capture.DataAvailable += (buffer, flags, _, _) =>
            OnDataAvailable(buffer, flags.HasFlag(AudioClientBufferFlags.Silent));
        capture.RecordingStopped += (_, e) =>
        {
            if (e.Exception != null && _capture == capture) CaptureFailed?.Invoke(e.Exception);
        };

        _capture = capture;
        try
        {
            capture.StartRecording();
        }
        catch
        {
            _capture = null;
            capture.Dispose();
            throw;
        }
    }

    public void Stop()
    {
        foreach (var id in _outputs.Keys.ToList()) RemoveOutput(id);

        var capture = _capture;
        _capture = null;
        if (capture != null)
        {
            try { capture.StopRecording(); } catch { /* device may already be gone */ }
            capture.Dispose();
        }
        SourceFormat = null;
    }

    /// <summary>The effects panel's settings, shared by every output.</summary>
    public EffectSettings Effects { get; } = new();

    public void AddOutput(MMDevice device, float volume, int delayMs, bool fxEnabled)
    {
        var source = SourceFormat ?? throw new InvalidOperationException("Capture is not running.");
        string id = device.ID;
        RemoveOutput(id);

        WaveFormat mix;
        using (var client = device.CreateAudioClient()) mix = client.MixFormat;
        // Play in the device's own mix format when it is 32-bit float (almost always),
        // so Windows doesn't have to convert anything.
        var format = IsFloat32(mix) ? mix : WaveFormat.CreateIeeeFloatWaveFormat(mix.SampleRate, mix.Channels);

        var stream = new OutputStream(source.SampleRate, source.Channels, format, Effects)
        {
            Volume = volume,
            DelayMs = delayMs,
            FxEnabled = fxEnabled,
        };

        var player = new WasapiPlayerBuilder()
            .WithDevice(device)
            .WithSharedMode()
            .WithEventSync()
            .WithLatency(OutputLatencyMs)
            .WithMmcssThreadPriority("Audio")
            .Build();
        try
        {
            player.Init(stream);
        }
        catch
        {
            player.Dispose();
            throw;
        }

        player.PlaybackStopped += (_, e) =>
        {
            if (e.Exception == null) return;
            lock (_outputs)
            {
                if (!_outputs.TryGetValue(id, out var o) || o.Player != player) return;
            }
            OutputFailed?.Invoke(id, e.Exception);
        };

        lock (_outputs)
        {
            _outputs[id] = new Output(player, stream);
            _streams = _outputs.Values.Select(o => o.Stream).ToArray();
        }
        player.Play();
    }

    public void RemoveOutput(string id)
    {
        Output? output;
        lock (_outputs)
        {
            if (!_outputs.Remove(id, out output)) return;
            _streams = _outputs.Values.Select(o => o.Stream).ToArray();
        }
        try { output.Player.Stop(); } catch { /* device may already be gone */ }
        output.Player.Dispose();
    }

    public OutputStream? GetStream(string id)
    {
        lock (_outputs) return _outputs.TryGetValue(id, out var o) ? o.Stream : null;
    }

    public int OutputCount
    {
        get { lock (_outputs) return _outputs.Count; }
    }

    void OnDataAvailable(ReadOnlySpan<byte> buffer, bool silent)
    {
        var format = SourceFormat;
        if (format == null || buffer.IsEmpty) return;

        int sampleCount = buffer.Length / (format.BitsPerSample / 8);
        if (_samples.Length < sampleCount) _samples = new float[sampleCount];
        var samples = _samples.AsSpan(0, sampleCount);

        if (silent) samples.Clear();
        else ToFloat(format, buffer, samples);

        float peak = 0;
        foreach (float v in samples) peak = Math.Max(peak, Math.Abs(v));
        lock (_peakLock) _sourcePeak = Math.Max(_sourcePeak, peak);

        foreach (var stream in _streams) stream.Write(samples);
    }

    /// <summary>The loudest captured sample since the last call (0–1), for the level meter.</summary>
    public float TakeSourcePeak()
    {
        lock (_peakLock)
        {
            float peak = _sourcePeak;
            _sourcePeak = 0;
            return peak;
        }
    }

    internal static void ToFloat(WaveFormat format, ReadOnlySpan<byte> src, Span<float> dst)
    {
        if (IsFloat32(format))
        {
            MemoryMarshal.Cast<byte, float>(src)[..dst.Length].CopyTo(dst);
            return;
        }

        switch (format.BitsPerSample)
        {
            case 16:
                for (int i = 0; i < dst.Length; i++)
                    dst[i] = BinaryPrimitives.ReadInt16LittleEndian(src[(i * 2)..]) / 32768f;
                break;
            case 24:
                for (int i = 0; i < dst.Length; i++)
                {
                    int j = i * 3;
                    int v = (src[j] << 8 | src[j + 1] << 16 | src[j + 2] << 24) >> 8;
                    dst[i] = v / 8388608f;
                }
                break;
            case 32:
                for (int i = 0; i < dst.Length; i++)
                    dst[i] = BinaryPrimitives.ReadInt32LittleEndian(src[(i * 4)..]) / 2147483648f;
                break;
        }
    }

    static bool IsFloat32(WaveFormat f) =>
        f.BitsPerSample == 32 &&
        (f.Encoding == WaveFormatEncoding.IeeeFloat ||
         f is WaveFormatExtensible { SubFormat: var sub } && sub == FloatSubtype);

    static bool IsPcm(WaveFormat f) =>
        f.Encoding == WaveFormatEncoding.Pcm ||
        f is WaveFormatExtensible { SubFormat: var sub } && sub == PcmSubtype;

    internal static bool IsSupported(WaveFormat f) =>
        IsFloat32(f) || IsPcm(f) && f.BitsPerSample is 16 or 24 or 32;

    public void Dispose() => Stop();
}
