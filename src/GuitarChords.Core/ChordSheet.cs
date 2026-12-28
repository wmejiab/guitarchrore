using System.Globalization;
using System.Text;

namespace GuitarChords.Core;

public sealed record ChordSheetOptions
{
    public int BeatsPerBar { get; init; } = 4;
    public int BarsPerLine { get; init; } = 4;

    /// <summary>Chords lasting fewer beats than this are absorbed by the previous chord.</summary>
    public int MinChordBeats { get; init; } = 2;

    /// <summary>Segments below this confidence do not vote; their beats keep the previous chord.</summary>
    public double MinConfidence { get; init; } = 0.3;

    /// <summary>Tempo used for the grid when the analysis has neither beats nor tempo.</summary>
    public double FallbackBpm { get; init; } = 120;

    /// <summary>Capo fret: chords are written as the shapes played with the capo (0 = no capo).</summary>
    public int Capo { get; init; }

    /// <summary>Without a capo, add a tip when a capo would make the song clearly easier.</summary>
    public bool SuggestCapo { get; init; } = true;
}

/// <summary>The chord that starts at <paramref name="Start"/> and lasts until the next change.</summary>
public sealed record ChordChange(TimeSpan Start, Chord Chord);

/// <summary>A bar: one chord per beat.</summary>
public sealed record SheetBar(TimeSpan Start, IReadOnlyList<Chord> Beats);

public sealed record SheetLine(TimeSpan Start, IReadOnlyList<SheetBar> Bars);

public sealed record ChordSheet(
    string? Key, double? Bpm, double TuningOffsetCents, bool UsesFlats, int BeatsPerBar,
    IReadOnlyList<SheetLine> Lines)
{
    /// <summary>Capo fret the chords are written for (0 = no capo); <see cref="Key"/> is then the shapes' key.</summary>
    public int Capo { get; init; }

    /// <summary>The key the song really sounds in (differs from <see cref="Key"/> with a capo).</summary>
    public string? SoundingKey { get; init; }

    /// <summary>A suggestion to use a capo, for the header (null when none helps).</summary>
    public string? CapoTip { get; init; }

    public string ToText(string? title = null, bool diagrams = true)
    {
        var sb = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(title)) sb.AppendLine(title).AppendLine();

        var header = new List<string> { $"Key: {Key ?? "unknown"}" };
        if (Bpm is { } bpm) header.Add(string.Create(CultureInfo.InvariantCulture, $"Tempo: {bpm:0} BPM"));
        if (Math.Abs(TuningOffsetCents) >= 5)
            header.Add(string.Create(CultureInfo.InvariantCulture, $"Tuning: {TuningOffsetCents:+0;-0} cents from A=440"));
        sb.AppendLine(string.Join("   ", header));
        if (Capo > 0) sb.AppendLine(CapoAdvisor.CapoText(Capo, SoundingKey));
        if (CapoTip is not null) sb.AppendLine(CapoTip);
        sb.AppendLine($"{BeatsPerBar} beats per bar; \".\" = previous chord continues; N.C. = no chord");
        sb.AppendLine();

        if (Lines.Count == 0)
        {
            sb.AppendLine("(no chords detected)");
            return sb.ToString();
        }

        sb.Append(BarsText());
        if (diagrams && ChordDiagrams.ToText(ChordDiagrams.UsedChords(this), UsesFlats) is { Length: > 0 } charts)
            sb.AppendLine().Append(charts);
        return sb.ToString();
    }

    /// <summary>Only the bar lines ("[0:12]  | G | D | Em | C |"), without header or diagrams.</summary>
    public string BarsText()
    {
        if (Lines.Count == 0) return "(no chords detected)" + Environment.NewLine;
        var sb = new StringBuilder();
        var texts = Lines.Select(l => l.Bars.Select(BarText).ToList()).ToList();
        int width = texts.SelectMany(t => t).Max(t => t.Length);
        for (int i = 0; i < Lines.Count; i++)
        {
            var start = Lines[i].Start;
            string stamp = $"[{(int)start.TotalMinutes}:{start.Seconds:00}]";
            sb.Append(stamp.PadRight(8)).Append("| ");
            sb.Append(string.Join(" | ", texts[i].Select(t => t.PadRight(width))));
            sb.AppendLine(" |");
        }
        return sb.ToString();
    }

    private string BarText(SheetBar bar)
    {
        if (bar.Beats.Distinct().Count() == 1) return Name(bar.Beats[0]);

        var tokens = new List<string>();
        for (int i = 0; i < bar.Beats.Count; i++)
            tokens.Add(i > 0 && bar.Beats[i] == bar.Beats[i - 1] ? "." : Name(bar.Beats[i]));
        return string.Join(" ", tokens);
    }

    private string Name(Chord chord) => chord.IsNoChord ? "N.C." : chord.ToName(UsesFlats);
}

/// <summary>
/// Turns an analysis into a readable chord sheet: one chord per beat (by duration vote), short and
/// low-confidence chords removed, beats grouped into bars aligned so that most chord changes fall
/// on the first beat of a bar.
/// </summary>
public static class ChordSheetBuilder
{
    public static ChordSheet Build(SongAnalysis analysis, ChordSheetOptions? options = null)
    {
        var o = options ?? new ChordSheetOptions();
        string? soundingKey = analysis.Key;
        (analysis, string? tip) = CapoAdvisor.Prepare(analysis, o.Capo, o.SuggestCapo);
        bool flats = MusicalKey.TryParse(analysis.Key, out var key) && key.PrefersFlats;
        ChordSheet Sheet(IReadOnlyList<SheetLine> lines) =>
            new(analysis.Key, analysis.Bpm, analysis.TuningOffsetCents, flats, o.BeatsPerBar, lines)
            {
                Capo = o.Capo, SoundingKey = soundingKey, CapoTip = tip,
            };

        var segments = analysis.Segments.Where(s => s.End > s.Start).OrderBy(s => s.Start).ToList();
        if (segments.Count == 0) return Sheet([]);

        double end = segments[^1].End.TotalSeconds;
        var grid = BeatGrid(analysis, end, o);
        var chords = ChordPerBeat(segments, grid, end, o.MinConfidence);
        if (chords is null) return Sheet([]);

        RemoveShortChords(chords, o.MinChordBeats);

        int phase = DownbeatPhase(chords, o.BeatsPerBar);
        var bars = new List<SheetBar>();
        if (phase > 0) bars.Add(new SheetBar(TimeSpan.FromSeconds(grid[0]), chords[..phase]));
        for (int i = phase; i < chords.Length; i += o.BeatsPerBar)
        {
            int count = Math.Min(o.BeatsPerBar, chords.Length - i);
            bars.Add(new SheetBar(TimeSpan.FromSeconds(grid[i]), chords[i..(i + count)]));
        }

        bool pickup = phase > 0;
        while (bars.Count > 0 && bars[0].Beats.All(c => c.IsNoChord)) { bars.RemoveAt(0); pickup = false; }
        while (bars.Count > 0 && bars[^1].Beats.All(c => c.IsNoChord)) bars.RemoveAt(bars.Count - 1);
        if (bars.Count == 0) return Sheet([]);

        var lines = new List<SheetLine>();
        int next = 0;
        if (pickup)
        {
            lines.Add(new SheetLine(bars[0].Start, [bars[0]]));
            next = 1;
        }
        for (; next < bars.Count; next += o.BarsPerLine)
        {
            var lineBars = bars.Skip(next).Take(o.BarsPerLine).ToList();
            lines.Add(new SheetLine(lineBars[0].Start, lineBars));
        }
        return Sheet(lines);
    }

    /// <summary>
    /// The same cleaned chord sequence the sheet uses (one chord per beat, short and low-confidence chords
    /// removed), as the list of times where the chord changes. The first entry is the opening chord.
    /// </summary>
    public static IReadOnlyList<ChordChange> Changes(SongAnalysis analysis, ChordSheetOptions? options = null)
    {
        var o = options ?? new ChordSheetOptions();
        analysis = CapoAdvisor.WithCapo(analysis, o.Capo);
        var segments = analysis.Segments.Where(s => s.End > s.Start).OrderBy(s => s.Start).ToList();
        if (segments.Count == 0) return [];

        double end = segments[^1].End.TotalSeconds;
        var grid = BeatGrid(analysis, end, o);
        var chords = ChordPerBeat(segments, grid, end, o.MinConfidence);
        if (chords is null) return [];
        RemoveShortChords(chords, o.MinChordBeats);

        var changes = new List<ChordChange>();
        for (int i = 0; i < chords.Length; i++)
            if (i == 0 || chords[i] != chords[i - 1])
                changes.Add(new ChordChange(TimeSpan.FromSeconds(grid[i]), chords[i]));
        return changes;
    }

    /// <summary>Beat start times covering [0, end): detected beats extended to both ends, or a tempo grid.</summary>
    internal static double[] BeatGrid(SongAnalysis analysis, double end, ChordSheetOptions o)
    {
        var beats = analysis.Beats.Select(b => b.TotalSeconds).Where(b => b >= 0 && b < end).Order().ToList();
        if (beats.Count < 2)
        {
            double step = 60.0 / (analysis.Bpm is > 0 ? analysis.Bpm.Value : o.FallbackBpm);
            var uniform = new List<double>();
            for (double t = 0; t < end - 1e-6; t += step) uniform.Add(t);
            return [.. uniform];
        }

        var gaps = beats.Zip(beats.Skip(1), (a, b) => b - a).Order().ToList();
        double period = gaps[gaps.Count / 2];

        var grid = new List<double>(beats);
        while (grid[0] > 0.1 * period) grid.Insert(0, Math.Max(0, grid[0] - period));
        if (grid[0] > 0) grid[0] = 0;
        while (grid[^1] + period < end - 0.1 * period) grid.Add(grid[^1] + period);
        return [.. grid];
    }

    private static Chord[]? ChordPerBeat(List<ChordSegment> segments, double[] grid, double end, double minConfidence)
    {
        var result = new Chord?[grid.Length];
        int first = 0;
        for (int i = 0; i < grid.Length; i++)
        {
            double start = grid[i], stop = i + 1 < grid.Length ? grid[i + 1] : end;
            while (first < segments.Count && segments[first].End.TotalSeconds <= start) first++;

            var votes = new Dictionary<Chord, double>();
            for (int s = first; s < segments.Count && segments[s].Start.TotalSeconds < stop; s++)
            {
                var seg = segments[s];
                if (seg.Confidence < minConfidence) continue;
                double overlap = Math.Min(stop, seg.End.TotalSeconds) - Math.Max(start, seg.Start.TotalSeconds);
                if (overlap > 0) votes[seg.Chord] = votes.GetValueOrDefault(seg.Chord) + overlap;
            }
            if (votes.Count > 0) result[i] = votes.MaxBy(v => v.Value).Key;
        }

        int firstKnown = Array.FindIndex(result, c => c is not null);
        if (firstKnown < 0) return null;

        var chords = new Chord[grid.Length];
        Chord current = result[firstKnown]!.Value;
        for (int i = 0; i < chords.Length; i++)
        {
            if (result[i] is { } c) current = c;
            chords[i] = current;
        }
        return chords;
    }

    /// <summary>Replaces runs shorter than <paramref name="minBeats"/> by the previous chord (the next one at the start).</summary>
    internal static void RemoveShortChords(Chord[] chords, int minBeats)
    {
        if (minBeats <= 1) return;
        for (int pass = 0; pass < 10; pass++)
        {
            bool changed = false;
            int start = 0;
            while (start < chords.Length)
            {
                int stop = start;
                while (stop < chords.Length && chords[stop] == chords[start]) stop++;
                int length = stop - start;
                if (length < minBeats && length < chords.Length)
                {
                    Chord replacement = start > 0 ? chords[start - 1] : chords[stop];
                    for (int i = start; i < stop; i++) chords[i] = replacement;
                    changed = true;
                    while (stop < chords.Length && chords[stop] == replacement) stop++;
                }
                start = stop;
            }
            if (!changed) return;
        }
    }

    /// <summary>Offset (in beats) of the first downbeat that puts the most chord changes on beat 1.</summary>
    internal static int DownbeatPhase(Chord[] chords, int beatsPerBar)
    {
        var counts = new int[beatsPerBar];
        for (int i = 1; i < chords.Length; i++)
            if (chords[i] != chords[i - 1]) counts[i % beatsPerBar]++;

        int best = 0;
        for (int p = 1; p < beatsPerBar; p++) if (counts[p] > counts[best]) best = p;
        return best;
    }
}
