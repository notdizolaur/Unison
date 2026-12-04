using System.Runtime.InteropServices;
using NAudio.Wave;

namespace Unison;

/// <summary>
/// Holds captured audio for one output device and plays it back at that device's
/// sample rate and channel count.
///
/// Every sound card runs on its own clock, so the capture device and the output device
/// never tick at exactly the same speed. Left alone, the buffer would slowly fill up or
/// run dry. To prevent that, playback speed is nudged by a few hundred parts per million
/// (inaudible) to hold the buffer at its target level. The target is a small safety margin
/// plus the user's delay setting, which is how per-device delay works.
/// </summary>
sealed class OutputStream : IWaveProvider
{
    /// <summary>Audio kept buffered before the user's delay is added, in seconds.</summary>
    const double SafetyMarginSeconds = 0.06;
    /// <summary>Largest speed correction, ±0.5 %.</summary>
    const double MaxSpeedAdjust = 0.005;
    /// <summary>Speed correction per second of buffer error.</summary>
    const double CorrectionGain = 0.1;
    /// <summary>When the buffer is this far off target (e.g. the delay slider moved), jump instead of drifting back.</summary>
    const double JumpThresholdSeconds = 0.08;
    /// <summary>How long the buffer level is averaged over before correcting.</summary>
    const double FillAveragingSeconds = 0.5;
    const double BufferCapacitySeconds = 4;

    const int Silence = -1;
    const int MixToMono = -2;

    readonly object _lock = new();
    readonly int _inRate, _inChannels, _outRate, _outChannels;
    readonly int[] _channelMap;
    readonly float[] _ring;
    readonly int _capacity;   // in frames
    readonly double _baseStep; // input frames per output frame

    int _readFrame;           // oldest buffered frame
    int _count;               // buffered frames
    double _frac;             // position between _readFrame and the next frame
    bool _playing;
    double _avgFill;
    double _speedAdjust;

    volatile float _volume = 1f;
    int _delayMs;
    float _peak;              // loudest output sample since the meter last asked

    readonly EffectSettings _fx;
    readonly EffectChain _chain;
    volatile bool _fxEnabled;
    bool _fxWasEnabled;

    public OutputStream(int inputRate, int inputChannels, WaveFormat outputFormat, EffectSettings fx)
    {
        _fx = fx;
        _chain = new EffectChain(outputFormat.SampleRate, outputFormat.Channels);
        _inRate = inputRate;
        _inChannels = inputChannels;
        _outRate = outputFormat.SampleRate;
        _outChannels = outputFormat.Channels;
        WaveFormat = outputFormat;
        _capacity = (int)(inputRate * BufferCapacitySeconds);
        _ring = new float[_capacity * inputChannels];
        _baseStep = (double)inputRate / _outRate;
        _channelMap = BuildChannelMap(inputChannels, _outChannels);
    }

    public WaveFormat WaveFormat { get; }

    public float Volume { get => _volume; set => _volume = Math.Max(0f, value); }

    /// <summary>Whether this output runs through the shared effects (the FX switch).</summary>
    public bool FxEnabled { get => _fxEnabled; set => _fxEnabled = value; }

    public int DelayMs
    {
        get => Volatile.Read(ref _delayMs);
        set => Volatile.Write(ref _delayMs, Math.Clamp(value, 0, 2000));
    }

    // Read from the UI thread for display only.
    public bool IsPlaying => _playing;
    public double BufferedMs { get; private set; }
    public double SpeedAdjustPpm => _speedAdjust * 1e6;

    /// <summary>The loudest sample played since the last call (0–1), for the level meter.</summary>
    public float TakePeak()
    {
        lock (_lock)
        {
            float peak = _peak;
            _peak = 0;
            return peak;
        }
    }

    /// <summary>Adds captured audio (interleaved floats in the capture format).</summary>
    public void Write(ReadOnlySpan<float> samples)
    {
        int frames = samples.Length / _inChannels;
        if (frames > _capacity)
        {
            samples = samples[((frames - _capacity) * _inChannels)..];
            frames = _capacity;
        }

        lock (_lock)
        {
            int overflow = _count + frames - _capacity;
            if (overflow > 0) Consume(overflow); // drop the oldest audio

            int writeFrame = (_readFrame + _count) % _capacity;
            int firstPart = Math.Min(frames, _capacity - writeFrame);
            samples[..(firstPart * _inChannels)].CopyTo(_ring.AsSpan(writeFrame * _inChannels));
            samples[(firstPart * _inChannels)..(frames * _inChannels)].CopyTo(_ring);
            _count += frames;
        }
    }

    /// <summary>Called by the output device's playback thread.</summary>
    public int Read(Span<byte> buffer)
    {
        int frameBytes = 4 * _outChannels;
        int frames = buffer.Length / frameBytes;
        Span<float> output = MemoryMarshal.Cast<byte, float>(buffer[..(frames * frameBytes)]);
        int written = 0;

        lock (_lock)
        {
            double target = (SafetyMarginSeconds + DelayMs / 1000.0) * _inRate;

            if (!_playing && _count >= target)
            {
                _playing = true;
                _frac = 0;
                _avgFill = _count;
                _speedAdjust = 0;
            }

            if (_playing)
            {
                written = Render(output, frames);
                UpdateSpeed(frames, target);
            }

            BufferedMs = _count * 1000.0 / _inRate;
        }

        output[(written * _outChannels)..].Clear();
        Finish(output[..(frames * _outChannels)]);
        buffer[(frames * frameBytes)..].Clear();
        return buffer.Length; // always return a full buffer (padded with silence) so playback keeps running
    }

    int Render(Span<float> output, int frames)
    {
        double step = _baseStep * (1 + _speedAdjust);
        int inCh = _inChannels;

        for (int i = 0; i < frames; i++)
        {
            if (_count < 2)
            {
                _playing = false; // ran dry; wait until the buffer refills
                return i;
            }

            int a = _readFrame * inCh;
            int b = (_readFrame + 1 == _capacity ? 0 : _readFrame + 1) * inCh;
            float t = (float)_frac;
            int o = i * _outChannels;

            for (int c = 0; c < _outChannels; c++)
            {
                int src = _channelMap[c];
                float sample = src switch
                {
                    Silence => 0f,
                    MixToMono => 0.5f * (Lerp(_ring[a], _ring[b], t) + Lerp(_ring[a + 1], _ring[b + 1], t)),
                    _ => Lerp(_ring[a + src], _ring[b + src], t),
                };
                output[o + c] = sample;
            }

            _frac += step;
            int whole = (int)_frac;
            _frac -= whole;
            Consume(Math.Min(whole, _count));
        }
        return frames;
    }

    /// <summary>
    /// Effects, volume and limiting, done outside the lock. Runs on silence too, so echo and
    /// reverb tails ring out when the music stops.
    /// </summary>
    void Finish(Span<float> output)
    {
        bool fxOn = _fxEnabled;
        if (fxOn && !_fxWasEnabled) _chain.Reset(); // don't replay old tails when switched back on
        _fxWasEnabled = fxOn;
        if (fxOn) _chain.Process(output, _outChannels, _fx);

        float volume = _volume * _fx.Master;
        // With effects or a boost, round off peaks gently so they don't crackle; otherwise the
        // audio passes through untouched (just hard-limited, which plain audio never hits).
        bool soften = fxOn || volume > 1.001f;
        float peak = 0;
        for (int i = 0; i < output.Length; i++)
        {
            float sample = output[i] * volume;
            float value = Math.Clamp(soften ? EffectChain.SoftClip(sample) : sample, -1f, 1f);
            output[i] = value;
            peak = Math.Max(peak, Math.Abs(value));
        }
        lock (_lock) _peak = Math.Max(_peak, peak);
    }

    void UpdateSpeed(int framesPlayed, double target)
    {
        if (!_playing) return;

        double seconds = framesPlayed / (double)_outRate;
        _avgFill += (_count - _avgFill) * (1 - Math.Exp(-seconds / FillAveragingSeconds));
        double error = (_avgFill - target) / _inRate;

        if (error > JumpThresholdSeconds)
        {
            Consume((int)(_count - target)); // skip ahead
            _avgFill = _count;
            _speedAdjust = 0;
        }
        else if (error < -JumpThresholdSeconds)
        {
            _playing = false; // pause briefly to build up the extra delay
        }
        else
        {
            _speedAdjust = Math.Clamp(error * CorrectionGain, -MaxSpeedAdjust, MaxSpeedAdjust);
        }
    }

    void Consume(int frames)
    {
        if (frames <= 0) return;
        _readFrame = (_readFrame + frames) % _capacity;
        _count -= frames;
    }

    static float Lerp(float a, float b, float t) => a + (b - a) * t;

    /// <summary>For each output channel, which input channel feeds it.</summary>
    static int[] BuildChannelMap(int inChannels, int outChannels)
    {
        var map = new int[outChannels];
        for (int c = 0; c < outChannels; c++)
        {
            if (inChannels == 1) map[c] = 0;                              // mono → every speaker
            else if (outChannels == 1) map[c] = MixToMono;                // stereo → mono device
            else if (c < inChannels) map[c] = c;                          // matching channel
            else map[c] = Silence;                                        // extra surround channels
        }
        return map;
    }
}
