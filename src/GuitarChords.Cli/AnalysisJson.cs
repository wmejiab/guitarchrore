using System.Text.Json;
using GuitarChords.Core;

namespace GuitarChords.Cli;

public sealed record SegmentDto(double Start, double End, string Chord, double Confidence);

/// <param name="Beats">Beat times in seconds. Missing in files written before the chord sheet existed.</param>
public sealed record AnalysisDocument(
    string Engine, string? Source, double? Bpm, string? Key, double TuningOffsetCents,
    List<SegmentDto> Segments, List<double>? Beats = null);

public static class AnalysisJson
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public static AnalysisDocument ToDocument(SongAnalysis analysis, string engine, string? source = null)
    {
        bool flats = MusicalKey.TryParse(analysis.Key, out var key) && key.PrefersFlats;
        return new AnalysisDocument(
            engine, source, analysis.Bpm, analysis.Key, Math.Round(analysis.TuningOffsetCents, 1),
            analysis.Segments.Select(s => new SegmentDto(
                Math.Round(s.Start.TotalSeconds, 3), Math.Round(s.End.TotalSeconds, 3),
                s.Chord.ToName(flats), Math.Round(s.Confidence, 3))).ToList(),
            analysis.Beats.Select(b => Math.Round(b.TotalSeconds, 3)).ToList());
    }

    public static void Save(string path, AnalysisDocument document) =>
        File.WriteAllText(path, JsonSerializer.Serialize(document, Options));

    public static AnalysisDocument Load(string path) =>
        JsonSerializer.Deserialize<AnalysisDocument>(File.ReadAllText(path), Options)
        ?? throw new InvalidDataException($"'{path}' is not an analysis file.");

    public static List<ChordSegment> ToSegments(AnalysisDocument document) =>
        document.Segments.Select(s =>
        {
            if (!ChordLabel.TryParseMajMin(s.Chord, out var chord))
                throw new InvalidDataException($"Unknown chord '{s.Chord}' in analysis file.");
            return new ChordSegment(TimeSpan.FromSeconds(s.Start), TimeSpan.FromSeconds(s.End), chord, s.Confidence);
        }).ToList();

    public static SongAnalysis ToAnalysis(AnalysisDocument document) =>
        new(ToSegments(document), document.Bpm, document.Key, document.TuningOffsetCents)
        {
            Beats = (document.Beats ?? []).Select(TimeSpan.FromSeconds).ToList(),
        };
}
