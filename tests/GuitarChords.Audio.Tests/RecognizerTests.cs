using GuitarChords.Core;

namespace GuitarChords.Audio.Tests;

public class RecognizerTests(ITestOutputHelper output)
{
    private static readonly Chord G = Chord.Major(7), D = Chord.Major(2), Em = Chord.Minor(4), C = Chord.Major(0);

    public static TheoryData<int> AllChords => new(Enumerable.Range(0, 24));

    public static TheoryData<int, double> AllChordsDetuned
    {
        get
        {
            var data = new TheoryData<int, double>();
            foreach (double cents in new[] { 30.0, -30.0 })
                for (int i = 0; i < 24; i++) data.Add(i, cents);
            return data;
        }
    }

    private static Task<SongAnalysis> Analyze(AudioBuffer audio, TemplateRecognizerOptions? options = null) =>
        new TemplateChordRecognizer(options).AnalyzeAsync(audio, null, TestContext.Current.CancellationToken);

    private static List<ReferenceSegment> ReferenceOf(IEnumerable<(Chord Chord, double Seconds)> parts)
    {
        var reference = new List<ReferenceSegment>();
        double t = 0;
        foreach (var (chord, seconds) in parts)
        {
            reference.Add(new ReferenceSegment(TimeSpan.FromSeconds(t), TimeSpan.FromSeconds(t + seconds), chord.ToName()));
            t += seconds;
        }
        return reference;
    }

    private string Describe(SongAnalysis a) =>
        string.Join(" | ", a.Segments.Select(s => $"{s.Start.TotalSeconds:0.00}-{s.End.TotalSeconds:0.00} {s.Chord}"));

    [Theory]
    [MemberData(nameof(AllChords))]
    public async Task Recognizes_each_of_the_24_chords(int index)
    {
        var chord = ChordVocabulary.MajMin[index];
        (Chord, double)[] parts = [(chord, 3.0)];

        var analysis = await Analyze(SyntheticAudio.Render(parts));
        var result = ChordEvaluator.Evaluate(analysis.Segments, ReferenceOf(parts));
        output.WriteLine($"{chord}: {result.Accuracy:P1}  {Describe(analysis)}");

        Assert.True(result.Accuracy >= 0.95, $"{chord}: accuracy {result.Accuracy:P1}. {Describe(analysis)}");
    }

    [Theory]
    [MemberData(nameof(AllChordsDetuned))]
    public async Task Recognizes_chords_detuned_by_30_cents(int index, double cents)
    {
        var chord = ChordVocabulary.MajMin[index];
        (Chord, double)[] parts = [(chord, 3.0)];

        var analysis = await Analyze(SyntheticAudio.Render(parts, centsOffset: cents));
        var result = ChordEvaluator.Evaluate(analysis.Segments, ReferenceOf(parts));
        output.WriteLine($"{chord} {cents:+0;-0}c: tuning {analysis.TuningOffsetCents:0.0}, {result.Accuracy:P1}");

        Assert.InRange(analysis.TuningOffsetCents, cents - 5, cents + 5);
        Assert.True(result.Accuracy >= 0.95, $"{chord}: accuracy {result.Accuracy:P1}. {Describe(analysis)}");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Progression_G_D_Em_C_changes_within_250_ms(bool strummedOnBeats)
    {
        (Chord, double)[] parts = [(G, 2), (D, 2), (Em, 2), (C, 2), (G, 2), (D, 2), (Em, 2), (C, 2)];

        var audio = SyntheticAudio.Render(parts, bpm: strummedOnBeats ? 120 : null);
        var analysis = await Analyze(audio);
        output.WriteLine($"BPM {analysis.Bpm}, key {analysis.Key}: {Describe(analysis)}");

        Assert.Equal(["G", "D", "Em", "C", "G", "D", "Em", "C"], analysis.Segments.Select(s => s.Chord.ToName()));
        for (int i = 1; i < analysis.Segments.Count; i++)
        {
            double error = Math.Abs(analysis.Segments[i].Start.TotalSeconds - 2.0 * i);
            output.WriteLine($"Change {i}: error {error * 1000:0} ms");
            Assert.True(error < 0.25, $"Change {i} is {error * 1000:0} ms away from {2 * i} s.");
        }
        Assert.Equal("G major", analysis.Key);
    }

    [Fact]
    public async Task Detects_tempo_and_beats()
    {
        (Chord, double)[] parts = [(G, 6), (C, 6)];
        var recognizer = new TemplateChordRecognizer();

        var analysis = await recognizer.AnalyzeAsync(
            SyntheticAudio.Render(parts, bpm: 100), null, TestContext.Current.CancellationToken);
        output.WriteLine($"BPM {analysis.Bpm}, confidence {recognizer.LastBeats?.Confidence:0.00}");

        Assert.NotNull(analysis.Bpm);
        Assert.InRange(analysis.Bpm!.Value, 97, 103);
        var beats = recognizer.LastBeats!.Beats;
        double maxError = beats.Max(b => Math.Abs(b - Math.Round(b / 0.6) * 0.6));
        output.WriteLine($"Beats {beats.Count}, max distance to the true grid {maxError * 1000:0} ms");
        Assert.True(maxError < 0.05);
    }

    [Fact]
    public async Task Silence_is_no_chord()
    {
        var analysis = await Analyze(SyntheticAudio.Render([(Chord.NoChord, 5.0)]));

        var segment = Assert.Single(analysis.Segments);
        Assert.True(segment.Chord.IsNoChord);
        Assert.Equal(TimeSpan.FromSeconds(5), segment.End);
        Assert.Null(analysis.Key);
    }

    [Fact]
    public async Task Silence_around_a_chord_is_no_chord()
    {
        (Chord, double)[] parts = [(Chord.NoChord, 2), (G, 3), (Chord.NoChord, 2)];

        var analysis = await Analyze(SyntheticAudio.Render(parts));
        var result = ChordEvaluator.Evaluate(analysis.Segments, ReferenceOf(parts));
        output.WriteLine($"{result.Accuracy:P1}  {Describe(analysis)}");

        Assert.Equal(["N", "G", "N"], analysis.Segments.Select(s => s.Chord.ToName()));
        Assert.True(result.Accuracy >= 0.95);
    }

    [Fact]
    public async Task Low_noise_does_not_break_recognition()
    {
        (Chord, double)[] parts = [(Em, 3), (C, 3), (G, 3), (D, 3)];

        var analysis = await Analyze(SyntheticAudio.Render(parts, bpm: 90, noiseLevel: 0.01));
        var result = ChordEvaluator.Evaluate(analysis.Segments, ReferenceOf(parts));
        output.WriteLine($"{result.Accuracy:P1}  {Describe(analysis)}");

        Assert.True(result.Accuracy >= 0.9, $"{result.Accuracy:P1}");
    }

    [Fact]
    public async Task Key_with_flats_is_spelled_with_flats()
    {
        Chord f = Chord.Major(5), bb = Chord.Major(10), c = Chord.Major(0);
        var analysis = await Analyze(SyntheticAudio.Render([(f, 2), (bb, 2), (c, 2), (f, 2)]));

        Assert.Equal("F major", analysis.Key);
        Assert.True(MusicalKey.TryParse(analysis.Key, out var key) && key.PrefersFlats);
        Assert.Contains("Bb", analysis.Segments.Select(s => s.Chord.ToName(key.PrefersFlats)));
    }

    [Fact]
    public async Task Reports_progress_and_honors_cancellation()
    {
        var audio = SyntheticAudio.Render([(G, 3)]);
        var reported = new List<double>();
        await new TemplateChordRecognizer().AnalyzeAsync(
            audio, new SyncProgress(reported.Add), TestContext.Current.CancellationToken);
        Assert.Equal(1.0, reported[^1]);

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => new TemplateChordRecognizer().AnalyzeAsync(audio, null, cts.Token));
    }

    private sealed class SyncProgress(Action<double> report) : IProgress<double>
    {
        public void Report(double value) => report(value);
    }
}

public class FFmpegAudioSourceTests
{
    [Fact]
    public async Task Decodes_a_wav_file_to_mono_22050_float()
    {
        Assert.SkipUnless(FFmpegAudioSource.IsAvailable(), "FFmpeg is not installed.");

        var original = SyntheticAudio.Render([(Chord.Major(7), 2.0)]);
        string path = Path.Combine(Path.GetTempPath(), $"gc-test-{Guid.NewGuid():N}.wav");
        try
        {
            SyntheticAudio.WriteWav(path, original);
            var decoded = await new FFmpegAudioSource(path).LoadAsync(TestContext.Current.CancellationToken);

            Assert.Equal(22050, decoded.SampleRate);
            Assert.InRange(decoded.Samples.Length, original.Samples.Length - 10, original.Samples.Length + 10);
            Assert.InRange(decoded.Samples[1000], original.Samples[1000] - 0.001f, original.Samples[1000] + 0.001f);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task Missing_file_throws() =>
        await Assert.ThrowsAsync<FileNotFoundException>(
            () => new FFmpegAudioSource("does-not-exist.mp3").LoadAsync(TestContext.Current.CancellationToken));
}
