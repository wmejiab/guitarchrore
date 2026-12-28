namespace GuitarChords.Core;

/// <summary>
/// How a song is played with a capo on <see cref="Fret"/>: each chord that sounds (<see cref="ChordPair.Sounding"/>)
/// is played with the shape of the chord <see cref="Fret"/> semitones lower (<see cref="ChordPair.Shape"/>).
/// </summary>
public sealed record CapoOption(int Fret, double Difficulty, int BarreChords, IReadOnlyList<ChordPair> Chords)
{
    /// <summary>"G Am C" (the shapes) and "Ab Bbm Db" (what they sound as), in order of first appearance.</summary>
    public string ShapeNames(bool useFlats) => string.Join(" ", Chords.Select(c => c.Shape.ToName(useFlats)));

    public string SoundingNames(bool useFlats) => string.Join(" ", Chords.Select(c => c.Sounding.ToName(useFlats)));
}

public sealed record ChordPair(Chord Sounding, Chord Shape);

/// <summary>
/// Suggests a capo fret that lets the song be played with easier shapes (open chords instead of barre
/// chords), and transposes an analysis to the shapes played with a capo.
/// </summary>
public static class CapoAdvisor
{
    /// <summary>Highest capo fret considered; higher up the frets get too narrow for beginners.</summary>
    public const int MaxFret = 7;

    /// <summary>A capo is suggested only when the song gets at least this much easier (difficulty points).</summary>
    public const double MinImprovement = 0.5;

    /// <summary>
    /// How hard a chord shape is for a learner: 1 for an open chord, 2.5 when only the four-string
    /// version avoids a barre, 4 for a barre chord.
    /// </summary>
    public static double Difficulty(Chord shape)
    {
        if (shape.IsNoChord || ChordShapes.For(shape) is not { } standard) return 0;
        if (!standard.IsHard && standard.Barre is null) return 1;
        return ChordShapes.EasyFor(shape) is not null ? 2.5 : 4;
    }

    /// <summary>Every capo fret from 0 (no capo) to <see cref="MaxFret"/>, with its difficulty.</summary>
    public static IReadOnlyList<CapoOption> Options(SongAnalysis analysis)
    {
        // Chords weighted by how long they sound; unreliable segments do not count.
        var weights = new Dictionary<Chord, double>();
        var order = new List<Chord>();
        foreach (var s in analysis.Segments.OrderBy(s => s.Start))
        {
            if (s.Chord.IsNoChord || s.Confidence < 0.3 || s.End <= s.Start) continue;
            if (!weights.ContainsKey(s.Chord)) order.Add(s.Chord);
            weights[s.Chord] = weights.GetValueOrDefault(s.Chord) + (s.End - s.Start).TotalSeconds;
        }
        double total = weights.Values.Sum();

        var options = new List<CapoOption>();
        for (int fret = 0; fret <= MaxFret; fret++)
        {
            var pairs = order.Select(c => new ChordPair(c, Transpose(c, -fret))).ToList();
            double difficulty = total <= 0 ? 0 : pairs.Sum(p => weights[p.Sounding] * Difficulty(p.Shape)) / total;
            int barres = pairs.Count(p => Difficulty(p.Shape) > 1);
            options.Add(new CapoOption(fret, difficulty, barres, pairs));
        }
        return options;
    }

    /// <summary>
    /// The easiest capo fret, when it makes the song clearly easier than playing without a capo;
    /// otherwise null. Lower frets win ties.
    /// </summary>
    public static CapoOption? Suggest(SongAnalysis analysis)
    {
        var options = Options(analysis);
        var none = options[0];
        // A small cost per fret, so that a lower capo wins when two are about as easy.
        var best = options.Skip(1).MinBy(o => o.Difficulty + 0.05 * o.Fret);
        if (best is null || none.Chords.Count == 0) return null;
        return best.Difficulty <= none.Difficulty - MinImprovement && best.BarreChords < none.BarreChords ? best : null;
    }

    /// <summary>The analysis as played with a capo on <paramref name="fret"/>: chords and key transposed down.</summary>
    public static SongAnalysis WithCapo(SongAnalysis analysis, int fret)
    {
        if (fret == 0) return analysis;
        if (fret < 0 || fret > 12) throw new ArgumentOutOfRangeException(nameof(fret), "The capo fret must be between 0 and 12.");
        string? key = MusicalKey.TryParse(analysis.Key, out var k)
            ? new MusicalKey(Chord.Mod12(k.Tonic - fret), k.Mode).ToString()
            : analysis.Key;
        var segments = analysis.Segments.Select(s => s with { Chord = Transpose(s.Chord, -fret) }).ToList();
        return analysis with { Segments = segments, Key = key };
    }

    /// <summary>
    /// For the sheet builders: the analysis as played (transposed when <paramref name="capo"/> &gt; 0) and,
    /// without a capo, a tip suggesting one when it makes the song clearly easier.
    /// </summary>
    public static (SongAnalysis Played, string? Tip) Prepare(SongAnalysis analysis, int capo, bool suggest)
    {
        if (capo > 0) return (WithCapo(analysis, capo), null);
        if (!suggest || Suggest(analysis) is not { } option) return (analysis, null);
        bool soundingFlats = PrefersFlats(analysis.Key);
        bool shapeFlats = PrefersFlats(WithCapo(analysis, option.Fret).Key);
        return (analysis, TipText(option, soundingFlats, shapeFlats));
    }

    public static bool PrefersFlats(string? key) => MusicalKey.TryParse(key, out var k) && k.PrefersFlats;

    public static Chord Transpose(Chord chord, int semitones) =>
        chord.IsNoChord ? chord : chord with { Root = Chord.Mod12(chord.Root!.Value + semitones) };

    /// <summary>One line for a sheet header recommending the capo, e.g. "Tip: with a capo on fret 1 …".</summary>
    public static string TipText(CapoOption option, bool soundingFlats, bool shapeFlats) =>
        $"Tip: with a capo on fret {option.Fret} you can play {option.ShapeNames(shapeFlats)} " +
        $"instead of {option.SoundingNames(soundingFlats)} (fewer barre chords).";

    /// <summary>One line for the header of a sheet written for a capo.</summary>
    public static string CapoText(int fret, string? soundingKey) =>
        $"Capo on fret {fret}: the chords are the shapes you play; the song sounds " +
        (soundingKey is null ? $"{fret} semitone{(fret == 1 ? "" : "s")} higher." : $"in {soundingKey}.");
}
