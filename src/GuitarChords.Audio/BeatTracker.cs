namespace GuitarChords.Audio;

/// <param name="Bpm">Estimated tempo.</param>
/// <param name="Beats">Beat times in seconds.</param>
/// <param name="Confidence">Normalized autocorrelation at the chosen period (0..1).</param>
public sealed record BeatTrackingResult(double Bpm, IReadOnlyList<double> Beats, double Confidence)
{
    public static BeatTrackingResult Empty { get; } = new(0, [], 0);
}

/// <summary>
/// Tempo by autocorrelation of a spectral-flux onset envelope (with a log-Gaussian prior around
/// 120 BPM), beats by dynamic programming (Ellis, 2007).
/// </summary>
public static class BeatTracker
{
    private const int WindowSize = 1024;
    private const int HopSize = 256;
    private const double MinBpm = 40, MaxBpm = 240, PriorBpm = 120, PriorOctaves = 1.0;
    private const double Tightness = 100;

    public static BeatTrackingResult Track(float[] samples, int sampleRate, CancellationToken ct = default)
    {
        var envelope = OnsetEnvelope(samples, sampleRate, ct);
        double fps = (double)sampleRate / HopSize;
        if (envelope.Length < 4 * fps) return BeatTrackingResult.Empty;

        var (period, confidence) = EstimatePeriod(envelope, fps);
        if (period <= 0) return BeatTrackingResult.Empty;

        var beatFrames = TrackBeats(envelope, period);
        var beats = beatFrames.Select(f => f / fps).ToList();
        return new BeatTrackingResult(60 * fps / period, beats, confidence);
    }

    public static double[] OnsetEnvelope(float[] samples, int sampleRate, CancellationToken ct = default)
    {
        var stft = new Stft(WindowSize, HopSize);
        var mags = stft.Magnitudes(samples, ct);
        int frames = mags.Length;
        var flux = new double[frames];
        if (frames < 2) return flux;

        int maxBin = Math.Min(stft.BinCount, (int)(8000.0 * WindowSize / sampleRate));
        var previous = new double[maxBin];
        for (int k = 0; k < maxBin; k++) previous[k] = Math.Log(1 + 1000 * mags[0][k]);

        for (int t = 1; t < frames; t++)
        {
            double sum = 0;
            for (int k = 0; k < maxBin; k++)
            {
                double current = Math.Log(1 + 1000 * mags[t][k]);
                double diff = current - previous[k];
                if (diff > 0) sum += diff;
                previous[k] = current;
            }
            flux[t] = sum;
        }

        // Remove the slowly varying part, keep positive deviations, normalize.
        int half = (int)(0.25 * sampleRate / HopSize);
        var prefix = new double[frames + 1];
        for (int t = 0; t < frames; t++) prefix[t + 1] = prefix[t] + flux[t];
        var env = new double[frames];
        for (int t = 0; t < frames; t++)
        {
            int a = Math.Max(0, t - half), b = Math.Min(frames, t + half + 1);
            double mean = (prefix[b] - prefix[a]) / (b - a);
            env[t] = Math.Max(0, flux[t] - mean);
        }

        double std = Math.Sqrt(env.Select(v => v * v).Average());
        if (std > 0) for (int t = 0; t < frames; t++) env[t] /= std;
        return env;
    }

    private static (double Period, double Confidence) EstimatePeriod(double[] env, double fps)
    {
        int minLag = (int)Math.Floor(60 * fps / MaxBpm);
        int maxLag = (int)Math.Ceiling(60 * fps / MinBpm);
        maxLag = Math.Min(maxLag, env.Length / 2);
        if (maxLag <= minLag + 2) return (0, 0);

        double ac0 = Autocorrelation(env, 0);
        if (ac0 <= 0) return (0, 0);

        var ac = new double[maxLag + 2];
        for (int lag = minLag - 1; lag <= maxLag + 1; lag++) ac[lag] = Autocorrelation(env, lag);

        double priorLag = 60 * fps / PriorBpm;
        int best = -1;
        double bestScore = double.NegativeInfinity;
        for (int lag = minLag; lag <= maxLag; lag++)
        {
            bool localMax = ac[lag] >= ac[lag - 1] && ac[lag] >= ac[lag + 1];
            if (!localMax) continue;
            double octaves = Math.Log2(lag / priorLag) / PriorOctaves;
            double score = ac[lag] * Math.Exp(-0.5 * octaves * octaves);
            if (score > bestScore) { bestScore = score; best = lag; }
        }
        if (best < 0) return (0, 0);

        double a = ac[best - 1], b = ac[best], c = ac[best + 1];
        double denom = a - 2 * b + c;
        double offset = denom < 0 ? Math.Clamp(0.5 * (a - c) / denom, -0.5, 0.5) : 0;
        return (best + offset, Math.Clamp(b / ac0, 0, 1));
    }

    private static double Autocorrelation(double[] x, int lag)
    {
        double sum = 0;
        for (int t = 0; t + lag < x.Length; t++) sum += x[t] * x[t + lag];
        return sum / (x.Length - lag);
    }

    private static List<int> TrackBeats(double[] env, double period)
    {
        int n = env.Length;
        var score = new double[n];
        var back = new int[n];
        int minStep = (int)Math.Round(period / 2), maxStep = (int)Math.Round(2 * period);

        for (int t = 0; t < n; t++)
        {
            double best = double.NegativeInfinity;
            int from = -1;
            for (int tau = t - maxStep; tau <= t - minStep; tau++)
            {
                if (tau < 0) continue;
                double ratio = Math.Log((t - tau) / period);
                double candidate = score[tau] - Tightness * ratio * ratio;
                if (candidate > best) { best = candidate; from = tau; }
            }
            score[t] = env[t] + (from >= 0 ? Math.Max(0, best) : 0);
            back[t] = from >= 0 && best > 0 ? from : -1;
        }

        int start = Math.Max(0, n - (int)Math.Ceiling(period));
        int last = start;
        for (int t = start; t < n; t++) if (score[t] > score[last]) last = t;

        var beats = new List<int>();
        for (int t = last; t >= 0; t = back[t])
        {
            beats.Add(t);
            if (back[t] < 0) break;
        }
        beats.Reverse();
        return beats;
    }
}
