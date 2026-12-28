using GuitarChords.Core;

namespace GuitarChords.Bench;

/// <summary>Classifies reference time (sampled every 10 ms) by the kind of mistake.</summary>
public static class ErrorBreakdown
{
    public static void Print(IEnumerable<(List<ReferenceSegment> Reference, IReadOnlyList<ChordSegment> Predicted)> songs)
    {
        var buckets = new Dictionary<string, double>();
        var confusions = new Dictionary<string, double>();
        double total = 0;

        foreach (var (reference, predicted) in songs)
        {
            foreach (var r in reference)
            {
                if (!ChordLabel.TryParseMajMin(r.Label, out var expected)) continue;
                for (double t = r.Start.TotalSeconds; t < r.End.TotalSeconds; t += 0.01)
                {
                    var p = predicted.FirstOrDefault(s => s.Start.TotalSeconds <= t && t < s.End.TotalSeconds)?.Chord
                            ?? Chord.NoChord;
                    string kind = Classify(expected, p);
                    buckets[kind] = buckets.GetValueOrDefault(kind) + 0.01;
                    if (kind != "correct")
                    {
                        string key = $"{Quality(expected)} → {Relation(expected, p)}";
                        confusions[key] = confusions.GetValueOrDefault(key) + 0.01;
                    }
                    total += 0.01;
                }
            }
        }

        foreach (var (kind, seconds) in buckets.OrderByDescending(b => b.Value))
            Console.WriteLine($"    {kind,-34} {100 * seconds / total,5:0.0}%");
        Console.WriteLine("    most common confusions:");
        foreach (var (key, seconds) in confusions.OrderByDescending(c => c.Value).Take(8))
            Console.WriteLine($"      {key,-32} {100 * seconds / total,5:0.0}%");
        Console.WriteLine();
    }

    private static string Classify(Chord expected, Chord predicted)
    {
        if (expected == predicted) return "correct";
        if (expected.IsNoChord) return "chord where reference has N";
        if (predicted.IsNoChord) return "N where reference has a chord";
        if (expected.Root == predicted.Root) return "right root, wrong major/minor";
        int shared = expected.PitchClasses().Intersect(predicted.PitchClasses()).Count();
        if (shared == 2) return "shares 2 notes (relative/3rd)";
        if (shared == 1) return "shares 1 note (often 5th)";
        return "unrelated";
    }

    private static string Quality(Chord c) => c.IsNoChord ? "N" : c.Quality == ChordQuality.Major ? "maj" : "min";

    private static string Relation(Chord expected, Chord predicted)
    {
        if (predicted.IsNoChord || expected.IsNoChord) return Quality(predicted);
        int interval = Chord.Mod12(predicted.Root!.Value - expected.Root!.Value);
        return $"{Quality(predicted)} +{interval}";
    }
}
