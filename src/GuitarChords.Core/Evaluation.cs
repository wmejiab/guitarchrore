using System.Globalization;

namespace GuitarChords.Core;

public sealed record ReferenceSegment(TimeSpan Start, TimeSpan End, string Label);

public sealed record EvaluationResult(
    double Accuracy, TimeSpan ScoredDuration, TimeSpan CorrectDuration, TimeSpan ExcludedDuration);

public static class ReferenceFile
{
    /// <summary>Parses "start end chord" lines (seconds). Blank lines and lines starting with '#' are ignored.</summary>
    public static List<ReferenceSegment> Parse(string text)
    {
        var result = new List<ReferenceSegment>();
        var lines = text.Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            var line = lines[i].Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;

            var parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 3 ||
                !double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double start) ||
                !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double end) ||
                end < start)
            {
                throw new FormatException($"Line {i + 1}: expected 'start end chord', got '{line}'.");
            }

            result.Add(new ReferenceSegment(TimeSpan.FromSeconds(start), TimeSpan.FromSeconds(end), parts[2]));
        }
        return result;
    }

    public static List<ReferenceSegment> Load(string path) => Parse(File.ReadAllText(path));
}

public static class ChordEvaluator
{
    /// <summary>
    /// Fraction of the reference time where the predicted chord equals the reference chord reduced
    /// to major/minor. Reference spans that cannot be reduced (dim, sus, ...) are excluded.
    /// Time not covered by any prediction counts as "no chord".
    /// </summary>
    public static EvaluationResult Evaluate(
        IReadOnlyList<ChordSegment> predicted, IReadOnlyList<ReferenceSegment> reference)
    {
        double scored = 0, correct = 0, excluded = 0;
        foreach (var refSeg in reference)
        {
            double length = (refSeg.End - refSeg.Start).TotalSeconds;
            if (length <= 0) continue;

            if (!ChordLabel.TryParseMajMin(refSeg.Label, out var expected))
            {
                excluded += length;
                continue;
            }

            scored += length;
            double covered = 0;
            foreach (var p in predicted)
            {
                double overlap = Overlap(refSeg.Start, refSeg.End, p.Start, p.End);
                if (overlap <= 0) continue;
                covered += overlap;
                if (SameChord(p.Chord, expected)) correct += overlap;
            }

            if (expected.IsNoChord) correct += Math.Max(0, length - covered);
        }

        return new EvaluationResult(
            scored > 0 ? correct / scored : 0,
            TimeSpan.FromSeconds(scored), TimeSpan.FromSeconds(correct), TimeSpan.FromSeconds(excluded));
    }

    private static bool SameChord(Chord a, Chord b) =>
        a.IsNoChord ? b.IsNoChord : !b.IsNoChord && a.Root == b.Root && a.Quality == b.Quality;

    private static double Overlap(TimeSpan s1, TimeSpan e1, TimeSpan s2, TimeSpan e2)
    {
        var start = s1 > s2 ? s1 : s2;
        var end = e1 < e2 ? e1 : e2;
        return Math.Max(0, (end - start).TotalSeconds);
    }
}
