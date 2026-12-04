using System.Diagnostics;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Unison;

/// <summary>
/// Measures how far behind the capture device each output really is.
///
/// It records what Windows sends to the capture device and to each output (loopback, so
/// nothing is heard), turns each recording into a loudness curve in 1 ms steps placed on
/// the shared system clock, and finds the time shift where the curves line up best.
/// This measures at Windows' mixer: extra latency inside the hardware itself (such as a
/// Bluetooth link) happens after that point and isn't included.
/// </summary>
static class DelayMeter
{
    public const int DurationMs = 5000;
    const int MinLagMs = -200;
    const int MaxLagMs = 1500;
    const int MinOverlapMs = 2000;
    const double MinConfidence = 0.4;

    public sealed record Result(double? DelayMs, double Confidence, string? Problem);

    public static async Task<Dictionary<string, Result>> MeasureAsync(MMDevice source, IReadOnlyList<MMDevice> outputs)
    {
        long start = QpcNow();
        int bins = DurationMs + 1000;
        var results = new Dictionary<string, Result>();

        using var sourceRec = new EnvelopeRecorder(source, start, bins);
        var outputRecs = new List<(string Id, EnvelopeRecorder Rec)>();
        try
        {
            sourceRec.Start();
            foreach (var device in outputs)
            {
                try
                {
                    var rec = new EnvelopeRecorder(device, start, bins);
                    outputRecs.Add((device.ID, rec));
                    rec.Start();
                }
                catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or NotSupportedException)
                {
                    results[device.ID] = new Result(null, 0, ex.Message);
                }
            }

            await Task.Delay(DurationMs);
        }
        finally
        {
            sourceRec.Stop();
            foreach (var (_, rec) in outputRecs) rec.Stop();
        }

        var sourceEnv = sourceRec.Envelope();
        await Task.Run(() =>
        {
            foreach (var (id, rec) in outputRecs)
                if (!results.ContainsKey(id)) results[id] = Compare(sourceEnv, rec.Envelope());
        });

        foreach (var (_, rec) in outputRecs) rec.Dispose();
        return results;
    }

    static Result Compare(double[] src, double[] dst)
    {
        double loudness = src.Where(v => !double.IsNaN(v)).DefaultIfEmpty(0).Average();
        if (loudness < 1e-4) return new Result(null, 0, "no audio was playing on the capture device");

        int bestLag = 0;
        double best = double.NegativeInfinity;
        var scores = new double[MaxLagMs - MinLagMs + 1];
        for (int lag = MinLagMs; lag <= MaxLagMs; lag++)
        {
            double score = Correlate(src, dst, lag);
            scores[lag - MinLagMs] = score;
            if (score > best) { best = score; bestLag = lag; }
        }

        if (double.IsNaN(best) || best < MinConfidence)
            return new Result(null, Math.Max(0, best), "couldn't match the audio (is it reaching this device?)");

        // Refine to a fraction of a millisecond by fitting a parabola through the peak.
        double offset = 0;
        int i = bestLag - MinLagMs;
        if (i > 0 && i < scores.Length - 1)
        {
            double a = scores[i - 1], b = scores[i], c = scores[i + 1];
            double denominator = a - 2 * b + c;
            if (denominator < 0) offset = 0.5 * (a - c) / denominator;
        }
        return new Result(bestLag + offset, best, null);
    }

    /// <summary>Pearson correlation between src[k] and dst[k + lag] over the bins both recorded.</summary>
    static double Correlate(double[] src, double[] dst, int lag)
    {
        double sx = 0, sy = 0, sxx = 0, syy = 0, sxy = 0;
        int n = 0;
        for (int k = Math.Max(0, -lag); k < src.Length && k + lag < dst.Length; k++)
        {
            double x = src[k], y = dst[k + lag];
            if (double.IsNaN(x) || double.IsNaN(y)) continue;
            sx += x; sy += y; sxx += x * x; syy += y * y; sxy += x * y; n++;
        }
        if (n < MinOverlapMs) return double.NaN;
        double cov = sxy - sx * sy / n;
        double vx = sxx - sx * sx / n, vy = syy - sy * sy / n;
        return vx <= 0 || vy <= 0 ? double.NaN : cov / Math.Sqrt(vx * vy);
    }

    /// <summary>The system performance counter in 100 ns units, the clock WASAPI timestamps use.</summary>
    static long QpcNow() => (long)(Stopwatch.GetTimestamp() * (10_000_000.0 / Stopwatch.Frequency));

    /// <summary>Loopback-records one device into a loudness curve (average level per millisecond).</summary>
    sealed class EnvelopeRecorder : IDisposable
    {
        readonly WasapiRecorder _recorder;
        readonly WaveFormat _format;
        readonly long _start;
        readonly double[] _sum;
        readonly int[] _count;
        float[] _samples = [];

        public EnvelopeRecorder(MMDevice device, long start, int bins)
        {
            _recorder = new WasapiRecorderBuilder()
                .WithDevice(device)
                .WithLoopbackCapture()
                .WithBufferLength(20)
                .Build();
            _format = _recorder.WaveFormat;
            if (!AudioEngine.IsSupported(_format))
            {
                _recorder.Dispose();
                throw new NotSupportedException($"Unsupported format: {_format}");
            }
            _start = start;
            _sum = new double[bins];
            _count = new int[bins];
            _recorder.DataAvailable += (buffer, flags, _, qpc) =>
                OnData(buffer, flags.HasFlag(AudioClientBufferFlags.Silent), (long)qpc);
        }

        public void Start() => _recorder.StartRecording();

        public void Stop()
        {
            try { _recorder.StopRecording(); } catch (System.Runtime.InteropServices.COMException) { }
        }

        void OnData(ReadOnlySpan<byte> buffer, bool silent, long qpc)
        {
            int channels = _format.Channels;
            int sampleCount = buffer.Length / (_format.BitsPerSample / 8);
            if (_samples.Length < sampleCount) _samples = new float[sampleCount];
            var samples = _samples.AsSpan(0, sampleCount);
            if (silent) samples.Clear();
            else AudioEngine.ToFloat(_format, buffer, samples);

            double ticksPerFrame = 10_000_000.0 / _format.SampleRate;
            int frames = sampleCount / channels;
            for (int f = 0; f < frames; f++)
            {
                long bin = (qpc - _start + (long)(f * ticksPerFrame)) / 10_000;
                if (bin < 0 || bin >= _sum.Length) continue;
                double level = 0;
                for (int c = 0; c < channels; c++) level += Math.Abs(samples[f * channels + c]);
                _sum[bin] += level / channels;
                _count[bin]++;
            }
        }

        /// <summary>Average level per millisecond; NaN where nothing was recorded.</summary>
        public double[] Envelope()
        {
            var env = new double[_sum.Length];
            for (int i = 0; i < env.Length; i++) env[i] = _count[i] > 0 ? _sum[i] / _count[i] : double.NaN;
            return env;
        }

        public void Dispose() => _recorder.Dispose();
    }
}
