namespace GuitarChords.Core;

public sealed record ChordSegment(TimeSpan Start, TimeSpan End, Chord Chord, double Confidence)
{
    public TimeSpan Duration => End - Start;
}

public sealed record AudioBuffer(float[] Samples, int SampleRate)
{
    public TimeSpan Duration => TimeSpan.FromSeconds(SampleRate == 0 ? 0 : (double)Samples.Length / SampleRate);
}

public sealed record SongAnalysis(
    IReadOnlyList<ChordSegment> Segments, double? Bpm, string? Key, double TuningOffsetCents)
{
    /// <summary>Detected beat times; empty when no reliable beat was found.</summary>
    public IReadOnlyList<TimeSpan> Beats { get; init; } = [];
}

public interface IAudioSource
{
    Task<AudioBuffer> LoadAsync(CancellationToken ct);
}

public interface IChordRecognizer
{
    Task<SongAnalysis> AnalyzeAsync(AudioBuffer audio, IProgress<double>? progress, CancellationToken ct);
}
