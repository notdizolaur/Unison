namespace Unison;

/// <summary>
/// The effects panel's settings, shared by every output. Each value is 0–1 except
/// <see cref="Master"/>, a plain volume factor. Written from the UI, read by playback threads.
/// </summary>
sealed class EffectSettings
{
    volatile float _reverb, _echo, _muffle, _bass, _master = 1f;

    public float Reverb { get => _reverb; set => _reverb = Math.Clamp(value, 0f, 1f); }
    public float Echo { get => _echo; set => _echo = Math.Clamp(value, 0f, 1f); }
    public float Muffle { get => _muffle; set => _muffle = Math.Clamp(value, 0f, 1f); }
    public float Bass { get => _bass; set => _bass = Math.Clamp(value, 0f, 1f); }
    /// <summary>Volume for every output, effects on or off (1 = unchanged).</summary>
    public float Master { get => _master; set => _master = Math.Clamp(value, 0f, 1f); }
}

/// <summary>
/// One output's effects: bass boost → muffle → echo → reverb, on the first two channels.
/// Each output owns one, because echoes and reverb tails depend on what that output played.
/// </summary>
sealed class EffectChain
{
    const double BassFrequency = 110;     // Hz, centre of the low shelf
    const double BassMaxDb = 12;
    const double BassHeadroomDb = 5;      // overall trim at full bass, so lows end up about +7 dB
    const double MuffleLowestHz = 280;    // cutoff with the slider at the top
    const double EchoLeftMs = 330, EchoRightMs = 370;

    readonly int _rate, _channels;
    readonly Biquad[] _bass, _lowA, _lowB;
    readonly EchoLine[] _echo;
    readonly Freeverb _reverb;
    float _lastBass = -1, _lastMuffle = -1;
    bool _bassOn, _muffleOn;
    float _bassTrim = 1; // turns everything down a little as bass goes up, to leave headroom

    // Smoothed mix levels, so moving a slider doesn't click.
    float _echoMix, _reverbMix;

    public EffectChain(int sampleRate, int channels)
    {
        _rate = sampleRate;
        _channels = Math.Min(channels, 2);
        _bass = [new(), new()];
        _lowA = [new(), new()];
        _lowB = [new(), new()];
        _echo = [new(sampleRate, EchoLeftMs), new(sampleRate, EchoRightMs)];
        _reverb = new Freeverb(sampleRate);
    }

    /// <summary>Forgets every tail (used when effects are switched back on).</summary>
    public void Reset()
    {
        foreach (var b in _bass) b.Reset();
        foreach (var b in _lowA) b.Reset();
        foreach (var b in _lowB) b.Reset();
        foreach (var e in _echo) e.Reset();
        _reverb.Reset();
        _echoMix = _reverbMix = 0;
    }

    /// <summary>Processes interleaved audio in place.</summary>
    public void Process(Span<float> audio, int channels, EffectSettings fx)
    {
        UpdateFilters(fx);
        float echoTarget = fx.Echo, reverbTarget = fx.Reverb;
        bool stereo = _channels == 2;
        int frames = audio.Length / channels;

        // Settings that depend on the slider positions
        float echoFeedback = 0.22f + 0.38f * echoTarget;
        _reverb.SetRoom(0.55f + 0.42f * reverbTarget);

        for (int i = 0; i < frames; i++)
        {
            int o = i * channels;
            float l = audio[o];
            float r = stereo ? audio[o + 1] : l;

            if (_bassOn)
            {
                l = _bassTrim * _bass[0].Run(l);
                if (stereo) r = _bassTrim * _bass[1].Run(r);
            }
            if (_muffleOn)
            {
                l = _lowB[0].Run(_lowA[0].Run(l));
                if (stereo) r = _lowB[1].Run(_lowA[1].Run(r));
            }

            _echoMix += (echoTarget - _echoMix) * 0.0015f;
            if (_echoMix > 0.0005f)
            {
                float wet = 0.55f * _echoMix;
                l += wet * _echo[0].Run(l, echoFeedback);
                if (stereo) r += wet * _echo[1].Run(r, echoFeedback);
            }
            else if (echoTarget == 0)
            {
                _echoMix = 0;
            }

            _reverbMix += (reverbTarget - _reverbMix) * 0.0015f;
            if (_reverbMix > 0.0005f)
            {
                var (wl, wr) = _reverb.Run(l, r);
                float wet = 0.9f * _reverbMix, dry = 1 - 0.35f * _reverbMix;
                l = dry * l + wet * wl;
                r = dry * r + wet * (stereo ? wr : wl);
            }
            else if (reverbTarget == 0)
            {
                _reverbMix = 0;
            }

            audio[o] = l;
            if (stereo) audio[o + 1] = r;
        }
    }

    void UpdateFilters(EffectSettings fx)
    {
        float bass = fx.Bass, muffle = fx.Muffle;
        if (bass != _lastBass)
        {
            _lastBass = bass;
            _bassOn = bass > 0.001f;
            foreach (var b in _bass) b.LowShelf(_rate, BassFrequency, BassMaxDb * bass);
            _bassTrim = (float)Math.Pow(10, -BassHeadroomDb * bass / 20);
        }
        if (muffle != _lastMuffle)
        {
            _lastMuffle = muffle;
            _muffleOn = muffle > 0.001f;
            // Sweeps the cutoff from 20 kHz down to MuffleLowestHz on a musical (logarithmic) scale.
            double cutoff = 20000 * Math.Pow(MuffleLowestHz / 20000, muffle);
            cutoff = Math.Min(cutoff, _rate * 0.45);
            foreach (var b in _lowA) b.LowPass(_rate, cutoff, 0.54);
            foreach (var b in _lowB) b.LowPass(_rate, cutoff, 1.31); // two stages = 4th-order Butterworth
        }
    }

    /// <summary>Gentle limiter: untouched below 0.8, then rounds off smoothly towards 1.</summary>
    public static float SoftClip(float x)
    {
        float a = Math.Abs(x);
        if (a <= 0.8f) return x;
        float shaped = 0.8f + 0.2f * MathF.Tanh((a - 0.8f) / 0.2f);
        return x < 0 ? -shaped : shaped;
    }

    // ---------------- Building blocks ----------------

    /// <summary>A second-order filter (RBJ cookbook), transposed direct form II.</summary>
    sealed class Biquad
    {
        double _b0 = 1, _b1, _b2, _a1, _a2, _z1, _z2;

        public void Reset() => _z1 = _z2 = 0;

        public float Run(float x)
        {
            double y = _b0 * x + _z1 + 1e-25; // the tiny offset keeps decaying state out of slow denormal numbers
            _z1 = _b1 * x - _a1 * y + _z2;
            _z2 = _b2 * x - _a2 * y;
            return (float)y;
        }

        public void LowPass(double rate, double freq, double q)
        {
            double w = 2 * Math.PI * freq / rate, cos = Math.Cos(w), alpha = Math.Sin(w) / (2 * q);
            double a0 = 1 + alpha;
            Set((1 - cos) / 2 / a0, (1 - cos) / a0, (1 - cos) / 2 / a0, -2 * cos / a0, (1 - alpha) / a0);
        }

        public void LowShelf(double rate, double freq, double gainDb)
        {
            double a = Math.Pow(10, gainDb / 40), w = 2 * Math.PI * freq / rate;
            double cos = Math.Cos(w), alpha = Math.Sin(w) / 2 * Math.Sqrt(2); // shelf slope 1
            double sq = 2 * Math.Sqrt(a) * alpha;
            double a0 = (a + 1) + (a - 1) * cos + sq;
            Set(a * ((a + 1) - (a - 1) * cos + sq) / a0,
                2 * a * ((a - 1) - (a + 1) * cos) / a0,
                a * ((a + 1) - (a - 1) * cos - sq) / a0,
                -2 * ((a - 1) + (a + 1) * cos) / a0,
                ((a + 1) + (a - 1) * cos - sq) / a0);
        }

        void Set(double b0, double b1, double b2, double a1, double a2) =>
            (_b0, _b1, _b2, _a1, _a2) = (b0, b1, b2, a1, a2);
    }

    /// <summary>A feedback delay whose repeats get slightly darker each time, like tape.</summary>
    sealed class EchoLine
    {
        readonly float[] _line;
        int _pos;
        float _tone;

        public EchoLine(int rate, double ms) => _line = new float[Math.Max(1, (int)(rate * ms / 1000))];

        public void Reset()
        {
            Array.Clear(_line);
            _tone = 0;
        }

        public float Run(float input, float feedback)
        {
            float delayed = _line[_pos];
            _tone += (delayed - _tone) * 0.45f; // one-pole low-pass on the repeats
            _line[_pos] = input + _tone * feedback + 1e-18f;
            if (++_pos == _line.Length) _pos = 0;
            return _tone;
        }
    }

    /// <summary>
    /// The classic Freeverb room: eight damped comb filters into four all-pass filters per
    /// channel, with the right channel's delays slightly longer for width.
    /// </summary>
    sealed class Freeverb
    {
        static readonly int[] CombTuning = [1116, 1188, 1277, 1356, 1422, 1491, 1557, 1617];
        static readonly int[] AllPassTuning = [556, 441, 341, 225];
        const int StereoSpread = 23;
        const float InputGain = 0.015f;
        const float Damping = 0.35f;

        readonly Comb[] _combL, _combR;
        readonly AllPass[] _allL, _allR;

        public Freeverb(int rate)
        {
            double scale = rate / 44100.0;
            int Len(int n) => Math.Max(1, (int)(n * scale));
            _combL = CombTuning.Select(n => new Comb(Len(n))).ToArray();
            _combR = CombTuning.Select(n => new Comb(Len(n + StereoSpread))).ToArray();
            _allL = AllPassTuning.Select(n => new AllPass(Len(n))).ToArray();
            _allR = AllPassTuning.Select(n => new AllPass(Len(n + StereoSpread))).ToArray();
        }

        public void SetRoom(float size)
        {
            foreach (var c in _combL) c.Feedback = size;
            foreach (var c in _combR) c.Feedback = size;
        }

        public void Reset()
        {
            foreach (var c in _combL) c.Reset();
            foreach (var c in _combR) c.Reset();
            foreach (var a in _allL) a.Reset();
            foreach (var a in _allR) a.Reset();
        }

        public (float L, float R) Run(float left, float right)
        {
            float input = (left + right) * InputGain + 1e-18f;
            float l = 0, r = 0;
            for (int i = 0; i < _combL.Length; i++)
            {
                l += _combL[i].Run(input);
                r += _combR[i].Run(input);
            }
            for (int i = 0; i < _allL.Length; i++)
            {
                l = _allL[i].Run(l);
                r = _allR[i].Run(r);
            }
            return (l, r);
        }

        sealed class Comb(int length)
        {
            readonly float[] _buf = new float[length];
            int _pos;
            float _store;
            public float Feedback = 0.8f;

            public void Reset() { Array.Clear(_buf); _store = 0; }

            public float Run(float input)
            {
                float output = _buf[_pos];
                _store = output * (1 - Damping) + _store * Damping;
                _buf[_pos] = input + _store * Feedback;
                if (++_pos == _buf.Length) _pos = 0;
                return output;
            }
        }

        sealed class AllPass(int length)
        {
            readonly float[] _buf = new float[length];
            int _pos;

            public void Reset() => Array.Clear(_buf);

            public float Run(float input)
            {
                float buffered = _buf[_pos];
                _buf[_pos] = input + buffered * 0.5f;
                if (++_pos == _buf.Length) _pos = 0;
                return buffered - input;
            }
        }
    }
}
