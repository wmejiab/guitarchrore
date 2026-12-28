using GuitarChords.Core;

namespace GuitarChords.Audio;

public sealed record TemplateRecognizerOptions
{
    public int WindowSize { get; init; } = 8192;
    public int HopSize { get; init; } = 2048;
    public double MinFrequency { get; init; } = 60;
    public double MaxFrequency { get; init; } = 2000;
    public double PeakThresholdDb { get; init; } = -40;
    public double PeakAbsoluteFloor { get; init; } = 1e-5;

    /// <summary>Frames whose RMS is this far below the loudest frame are treated as silence.</summary>
    public double SilenceThresholdDb { get; init; } = -40;
    public double SilenceAbsoluteRms { get; init; } = 1e-4;

    /// <summary>
    /// Width (frames) of a median filter along time on each frequency bin, which keeps sustained
    /// (harmonic) energy and removes percussive transients. 0 or 1 disables it.
    /// </summary>
    public int HarmonicMedianFrames { get; init; } = 0;

    /// <summary>Each peak adds magnitude^exponent to the chroma (1 = linear, 0.5 = compressed).</summary>
    public double PeakMagnitudeExponent { get; init; } = 0.5;

    /// <summary>Mean filter along time on the chroma, in frames on each side (0 disables it).</summary>
    public int ChromaSmoothingFrames { get; init; } = 4;

    /// <summary>Peaks below this frequency form a bass chroma that rewards chords whose root is in the bass.</summary>
    public double BassMaxFrequency { get; init; } = 250;

    /// <summary>Weight of the bass chroma at the chord root added to the template score (0 disables it).</summary>
    public double BassWeight { get; init; } = 0;

    public int TemplateHarmonics { get; init; } = 4;
    public double TemplateHarmonicDecay { get; init; } = 0.6;

    /// <summary>Scale applied to the similarity with the flat template to get the "no chord" score.</summary>
    public double NoChordWeight { get; init; } = 0.75;

    /// <summary>Emission log-likelihood = sharpness × cosine similarity.</summary>
    public double EmissionSharpness { get; init; } = 10;

    /// <summary>Probability of keeping the same chord from one frame to the next.</summary>
    public double StayProbability { get; init; } = 0.95;

    /// <summary>Score bonus for the chords that belong to the key estimated from the chroma (0 disables it).</summary>
    public double KeyPriorWeight { get; init; } = 0.1;

    public bool AlignToBeats { get; init; } = true;
    public double MinBeatConfidence { get; init; } = 0.15;

    /// <summary>A chord change moves to the nearest beat when it is within this fraction of a beat.</summary>
    public double BeatSnapFraction { get; init; } = 0.35;
    public double MaxBeatSnapSeconds { get; init; } = 0.25;
}

/// <summary>
/// Phase 1 engine: tuning-corrected chromagram, 25 harmonic templates, Viterbi smoothing,
/// beat alignment and key-aware naming. Pure C#; FFT from NWaves.
/// </summary>
public sealed class TemplateChordRecognizer(TemplateRecognizerOptions? options = null) : IChordRecognizer
{
    private readonly TemplateRecognizerOptions _o = options ?? new TemplateRecognizerOptions();

    /// <summary>
    /// Fixed scale for the reported confidence, independent of <see cref="TemplateRecognizerOptions.EmissionSharpness"/>,
    /// so tuning the decoder does not shift thresholds that use the confidence (such as the chord sheet's).
    /// </summary>
    private const double ConfidenceSharpness = 20;

    /// <summary>Beat tracking details of the last analysis (for diagnostics).</summary>
    public BeatTrackingResult? LastBeats { get; private set; }

    public Task<SongAnalysis> AnalyzeAsync(AudioBuffer audio, IProgress<double>? progress, CancellationToken ct) =>
        Task.Run(() => Analyze(audio, progress, ct), ct);

    private SongAnalysis Analyze(AudioBuffer audio, IProgress<double>? progress, CancellationToken ct)
    {
        var samples = audio.Samples;
        int sr = audio.SampleRate;
        var duration = audio.Duration;
        if (samples.Length == 0) return new SongAnalysis([], null, null, 0);

        // 1. Spectrum.
        var stft = new Stft(_o.WindowSize, _o.HopSize);
        var mags = stft.Magnitudes(samples, ct);
        var rms = stft.FrameRms(samples);
        int frames = mags.Length;
        if (_o.HarmonicMedianFrames > 1)
        {
            int maxBin = Math.Min(stft.BinCount - 1, (int)Math.Ceiling(_o.MaxFrequency * 1.1 * _o.WindowSize / sr) + 4);
            mags = Spectral.MedianAlongTime(mags, _o.HarmonicMedianFrames, maxBin);
        }
        progress?.Report(0.25);

        // 2. Silence and spectral peaks.
        double maxRms = rms.Max();
        double silenceRms = Math.Max(_o.SilenceAbsoluteRms, maxRms * Math.Pow(10, _o.SilenceThresholdDb / 20));
        var silent = new bool[frames];
        var peaks = new List<SpectralPeak>[frames];
        for (int f = 0; f < frames; f++)
        {
            silent[f] = rms[f] < silenceRms;
            peaks[f] = silent[f]
                ? []
                : SpectralPeaks.Find(mags[f], stft, sr, _o.MinFrequency, _o.MaxFrequency,
                    _o.PeakThresholdDb, _o.PeakAbsoluteFloor);
        }

        // 3. Tuning, then chroma corrected for it.
        double tuning = TuningEstimator.Estimate(peaks);
        var rawChroma = new double[frames][];
        var rawBass = new double[frames][];
        for (int f = 0; f < frames; f++)
        {
            rawChroma[f] = ChromaExtractor.Compute(peaks[f], tuning, _o.PeakMagnitudeExponent);
            rawBass[f] = _o.BassWeight > 0
                ? ChromaExtractor.Compute(peaks[f], tuning, _o.PeakMagnitudeExponent, _o.BassMaxFrequency)
                : new double[12];
            if (rawChroma[f].All(v => v == 0)) silent[f] = true;
        }
        var chroma = Spectral.SmoothAlongTime(rawChroma, _o.ChromaSmoothingFrames, silent)
            .Select(ChromaExtractor.NormalizeL2).ToArray();
        var bass = Spectral.SmoothAlongTime(rawBass, _o.ChromaSmoothingFrames, silent)
            .Select(ChromaExtractor.NormalizeL2).ToArray();
        progress?.Report(0.45);

        // 4. Template matching (optionally biased toward the chords of the estimated key).
        var templates = ChordTemplates.Build(_o.TemplateHarmonics, _o.TemplateHarmonicDecay);
        var diatonic = new bool[ChordVocabulary.Count];
        if (_o.KeyPriorWeight > 0)
        {
            var histogram = new double[12];
            for (int f = 0; f < frames; f++)
                if (!silent[f]) for (int i = 0; i < 12; i++) histogram[i] += chroma[f][i];
            if (KeyEstimator.Estimate(histogram) is { } chromaKey)
                foreach (var chord in DiatonicChords(chromaKey)) diatonic[ChordVocabulary.IndexOf(chord)] = true;
        }

        var logEmissions = new double[frames][];
        var posteriors = new double[frames][];
        for (int f = 0; f < frames; f++)
        {
            var scores = new double[ChordVocabulary.Count];
            if (silent[f])
            {
                scores[ChordVocabulary.NoChordIndex] = 1;
            }
            else
            {
                for (int s = 0; s < ChordVocabulary.Count; s++) scores[s] = Dot(chroma[f], templates[s]);
                scores[ChordVocabulary.NoChordIndex] *= _o.NoChordWeight;
                if (_o.BassWeight > 0)
                    for (int s = 0; s < ChordVocabulary.NoChordIndex; s++)
                        scores[s] += _o.BassWeight * bass[f][ChordVocabulary.MajMin[s].Root!.Value];
                for (int s = 0; s < ChordVocabulary.NoChordIndex; s++)
                    if (diatonic[s]) scores[s] += _o.KeyPriorWeight;
            }
            logEmissions[f] = scores.Select(v => _o.EmissionSharpness * v).ToArray();
            posteriors[f] = Softmax(scores.Select(v => ConfidenceSharpness * v).ToArray());
        }

        // 5. Tempo and beats.
        var beats = BeatTracker.Track(samples, sr, ct);
        LastBeats = beats;
        bool beatsUsable = beats.Beats.Count >= 4 && beats.Confidence >= _o.MinBeatConfidence;
        progress?.Report(0.6);

        // 6. Viterbi smoothing, then chord changes snap to nearby beats.
        double stay = Math.Log(_o.StayProbability);
        double change = Math.Log((1 - _o.StayProbability) / (ChordVocabulary.Count - 1));
        var path = Viterbi.Decode(logEmissions, stay, change);
        var segments = ToSegments(path, posteriors, stft, sr, duration);
        if (_o.AlignToBeats && beatsUsable)
            segments = AlignToBeats(segments, beats, duration);
        progress?.Report(0.9);

        // 7. Merge equal neighbors, key.
        segments = SegmentMerger.Merge(segments);
        var key = KeyEstimator.Estimate(segments);
        progress?.Report(1.0);

        return new SongAnalysis(segments, beatsUsable ? Math.Round(beats.Bpm, 1) : null, key?.ToString(), tuning)
        {
            Beats = beatsUsable ? beats.Beats.Select(TimeSpan.FromSeconds).ToList() : [],
        };
    }

    private static List<ChordSegment> ToSegments(
        int[] path, double[][] posteriors, Stft stft, int sampleRate, TimeSpan duration)
    {
        var segments = new List<ChordSegment>();
        int start = 0;
        for (int f = 1; f <= path.Length; f++)
        {
            if (f < path.Length && path[f] == path[start]) continue;

            // Frames are centered on f * hop; a change sits halfway between two frame centers.
            var startTime = start == 0 ? TimeSpan.Zero : HalfwayBefore(start, stft, sampleRate);
            var endTime = f == path.Length ? duration : HalfwayBefore(f, stft, sampleRate);
            double confidence = 0;
            for (int i = start; i < f; i++) confidence += posteriors[i][path[start]];
            confidence /= f - start;

            if (endTime > startTime)
                segments.Add(new ChordSegment(startTime, endTime, ChordVocabulary.MajMin[path[start]], confidence));
            start = f;
        }
        return segments;
    }

    private static IEnumerable<Chord> DiatonicChords(MusicalKey key)
    {
        int k = key.Tonic;
        if (key.Mode == KeyMode.Major)
            return [Chord.Major(k), Chord.Minor(k + 2), Chord.Minor(k + 4), Chord.Major(k + 5), Chord.Major(k + 7), Chord.Minor(k + 9)];
        return [Chord.Minor(k), Chord.Major(k + 3), Chord.Minor(k + 5), Chord.Minor(k + 7), Chord.Major(k + 7),
                Chord.Major(k + 8), Chord.Major(k + 10)];
    }

    private static TimeSpan HalfwayBefore(int frame, Stft stft, int sampleRate) =>
        TimeSpan.FromSeconds(stft.FrameTimeSeconds(frame, sampleRate) - 0.5 * stft.HopSize / sampleRate);

    private List<ChordSegment> AlignToBeats(List<ChordSegment> segments, BeatTrackingResult beats, TimeSpan duration)
    {
        if (segments.Count < 2) return segments;
        double beatPeriod = 60.0 / beats.Bpm;
        double tolerance = Math.Min(_o.MaxBeatSnapSeconds, _o.BeatSnapFraction * beatPeriod);

        var boundaries = new double[segments.Count + 1];
        boundaries[0] = 0;
        boundaries[^1] = duration.TotalSeconds;
        for (int i = 1; i < segments.Count; i++)
        {
            double b = segments[i].Start.TotalSeconds;
            double nearest = Nearest(beats.Beats, b);
            boundaries[i] = Math.Abs(nearest - b) <= tolerance ? nearest : b;
        }

        var result = new List<ChordSegment>();
        for (int i = 0; i < segments.Count; i++)
        {
            double start = result.Count == 0 ? 0 : result[^1].End.TotalSeconds;
            double end = Math.Max(boundaries[i + 1], start);
            if (i == segments.Count - 1) end = duration.TotalSeconds;
            if (end - start <= 1e-6) continue;
            result.Add(segments[i] with { Start = TimeSpan.FromSeconds(start), End = TimeSpan.FromSeconds(end) });
        }
        return result;
    }

    private static double Nearest(IReadOnlyList<double> sorted, double value)
    {
        int lo = 0, hi = sorted.Count - 1;
        while (lo < hi)
        {
            int mid = (lo + hi) / 2;
            if (sorted[mid] < value) lo = mid + 1; else hi = mid;
        }
        double best = sorted[lo];
        if (lo > 0 && Math.Abs(sorted[lo - 1] - value) < Math.Abs(best - value)) best = sorted[lo - 1];
        return best;
    }

    private static double Dot(double[] a, double[] b)
    {
        double sum = 0;
        for (int i = 0; i < a.Length; i++) sum += a[i] * b[i];
        return sum;
    }

    private static double[] Softmax(double[] logits)
    {
        double max = logits.Max();
        var exp = logits.Select(v => Math.Exp(v - max)).ToArray();
        double sum = exp.Sum();
        return exp.Select(v => v / sum).ToArray();
    }
}
