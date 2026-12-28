using System.Globalization;
using System.Text;

namespace GuitarChords.Core;

public sealed record LyricsSheetOptions
{
    /// <summary>Chord clean-up shared with the chord sheet (short and low-confidence chords removed).</summary>
    public ChordSheetOptions Chords { get; init; } = new();

    /// <summary>A pause between lyric lines at least this long, with chords in it, gets its own row.</summary>
    public double InstrumentalGapSeconds { get; init; } = 4;

    /// <summary>Intro and outro rows are shown when they last at least this long.</summary>
    public double IntroOutroSeconds { get; init; } = 2;

    /// <summary>A pause at least this long between lines starts a new stanza (blank line).</summary>
    public double StanzaGapSeconds { get; init; } = 2.5;

    /// <summary>A chord change up to this long before a line or a word is placed on it.</summary>
    public double EarlyToleranceSeconds { get; init; } = 0.35;
}

/// <summary>A chord placed in a row: <see cref="Column"/> is the character of the text it falls on.</summary>
public sealed record PlacedChord(int Column, string Name, TimeSpan Time);

/// <summary>
/// A row of the sheet: a lyric line with chords above it, or (when <see cref="Label"/> is set) an
/// instrumental passage such as the intro, with its chords and no text.
/// </summary>
public sealed record LyricsSheetRow(TimeSpan Start, string Text, IReadOnlyList<PlacedChord> Chords)
{
    public string? Label { get; init; }
    public bool StartsStanza { get; init; }
}

public sealed record LyricsSheet(
    string? Key, double? Bpm, double TuningOffsetCents, string? LyricsOrigin, IReadOnlyList<LyricsSheetRow> Rows)
{
    private const int StampWidth = 8;

    /// <summary>
    /// False when the lyrics had no times: the rows carry no chords and the song's chords are in
    /// <see cref="Chords"/>, listed after the lyrics.
    /// </summary>
    public bool IsTimed { get; init; } = true;

    /// <summary>Something the reader should know (e.g. why the chords are not over the words).</summary>
    public string? Note { get; init; }

    /// <summary>The chord sheet shown after the lyrics when they have no times.</summary>
    public ChordSheet? Chords { get; init; }

    /// <summary>Capo fret the chords are written for (0 = no capo); <see cref="Key"/> is then the shapes' key.</summary>
    public int Capo { get; init; }

    /// <summary>The key the song really sounds in (differs from <see cref="Key"/> with a capo).</summary>
    public string? SoundingKey { get; init; }

    /// <summary>A suggestion to use a capo, for the header (null when none helps).</summary>
    public string? CapoTip { get; init; }

    /// <summary>Plain text: each chord written above the character where it starts.</summary>
    public string ToText(string? title = null, bool diagrams = true)
    {
        var sb = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(title)) sb.AppendLine(title).AppendLine();
        sb.AppendLine(string.Join("   ", HeaderParts()));
        if (Capo > 0) sb.AppendLine(CapoAdvisor.CapoText(Capo, SoundingKey));
        if (CapoTip is not null) sb.AppendLine(CapoTip);
        sb.AppendLine(IsTimed
            ? $"Lyrics: {LyricsOrigin ?? "unknown"}. Chord positions are approximate; check them by ear."
            : $"Lyrics: {LyricsOrigin ?? "unknown"}.");
        if (Note is not null) sb.AppendLine($"Note: {Note}");
        sb.AppendLine();

        if (Rows.Count == 0)
        {
            sb.AppendLine("(no lyrics)");
            return sb.ToString();
        }

        bool first = true;
        foreach (var row in Rows)
        {
            if (row.StartsStanza && !first) sb.AppendLine();
            first = false;
            if (!IsTimed)
            {
                sb.AppendLine(row.Text);
                continue;
            }
            string stamp = $"[{(int)row.Start.TotalMinutes}:{row.Start.Seconds:00}]".PadRight(StampWidth);

            if (row.Label is not null)
            {
                string chords = row.Chords.Count == 0 ? "" : "  " + string.Join("   ", row.Chords.Select(c => c.Name));
                sb.Append(stamp).Append(row.Label).Append(':').AppendLine(chords);
                continue;
            }

            if (row.Chords.Count > 0) sb.Append(stamp).AppendLine(ChordLine(row.Chords).TrimEnd());
            sb.Append(row.Chords.Count > 0 ? new string(' ', StampWidth) : stamp).AppendLine(row.Text);
        }
        if (!IsTimed && Chords is not null)
        {
            sb.AppendLine().AppendLine($"Chords of the song, in time order ({Chords.BeatsPerBar} beats per bar; \".\" = previous chord continues):");
            sb.Append(Chords.BarsText());
        }
        if (diagrams && ChordDiagrams.ToText(ChordDiagrams.UsedChords(this), UsesFlats) is { Length: > 0 } charts)
            sb.AppendLine().Append(charts);
        return sb.ToString();
    }

    /// <summary>ChordPro: chords in brackets inside the lyrics, e.g. "[G]Walking down the [D]road".</summary>
    public string ToChordPro(string? title = null)
    {
        var sb = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(title)) sb.AppendLine($"{{title: {title}}}");
        if (MusicalKey.TryParse(Key, out var key))
            sb.AppendLine($"{{key: {NoteNames.Name(key.Tonic, key.PrefersFlats)}{(key.Mode == KeyMode.Minor ? "m" : "")}}}");
        if (Bpm is { } bpm) sb.AppendLine(string.Create(CultureInfo.InvariantCulture, $"{{tempo: {bpm:0}}}"));
        if (Capo > 0) sb.AppendLine($"{{capo: {Capo}}}").AppendLine($"{{comment: {CapoAdvisor.CapoText(Capo, SoundingKey)}}}");
        if (CapoTip is not null) sb.AppendLine($"{{comment: {CapoTip}}}");
        sb.AppendLine(IsTimed
            ? $"{{comment: Lyrics: {LyricsOrigin ?? "unknown"}. Chord positions are approximate.}}"
            : $"{{comment: Lyrics: {LyricsOrigin ?? "unknown"}.}}");
        if (Note is not null) sb.AppendLine($"{{comment: {Note}}}");
        foreach (var chord in ChordDiagrams.UsedChords(this))
            if (ChordShapes.For(chord) is { } shape) sb.AppendLine(ChordDiagrams.ChordProDefine(chord.ToName(UsesFlats), shape));

        bool first = true;
        foreach (var row in Rows)
        {
            if (row.StartsStanza || first) sb.AppendLine();
            first = false;
            if (row.Label is not null)
            {
                sb.AppendLine($"{{comment: {row.Label}}}");
                if (row.Chords.Count > 0) sb.AppendLine(string.Join(" ", row.Chords.Select(c => $"[{c.Name}]")));
                continue;
            }

            var line = new StringBuilder();
            int textPos = 0;
            foreach (var chord in row.Chords.OrderBy(c => c.Column))
            {
                int col = Math.Max(chord.Column, textPos);
                if (col > row.Text.Length)
                {
                    line.Append(row.Text[textPos..]);
                    line.Append(' ', col - Math.Max(row.Text.Length, textPos) );
                    textPos = row.Text.Length;
                }
                else
                {
                    line.Append(row.Text[textPos..col]);
                    textPos = col;
                }
                line.Append('[').Append(chord.Name).Append(']');
            }
            if (textPos < row.Text.Length) line.Append(row.Text[textPos..]);
            sb.AppendLine(line.ToString());
        }
        if (!IsTimed && Chords is not null)
        {
            // The progression after the lyrics, one bar line per row, so the chords are still at hand.
            sb.AppendLine().AppendLine("{comment: Chords of the song, in time order}");
            foreach (var sheetLine in Chords.Lines)
                sb.AppendLine(string.Join(" ", sheetLine.Bars.Select(bar =>
                    string.Join(" ", bar.Beats.Where((c, i) => i == 0 || c != bar.Beats[i - 1])
                        .Select(c => c.IsNoChord ? "[N.C.]" : $"[{c.ToName(Chords.UsesFlats)}]")) + " |")));
        }
        return sb.ToString();
    }

    /// <summary>Whether chord names are spelled with flats (from the key), as in the rows.</summary>
    public bool UsesFlats => MusicalKey.TryParse(Key, out var key) && key.PrefersFlats;

    private IEnumerable<string> HeaderParts()
    {
        yield return $"Key: {Key ?? "unknown"}";
        if (Bpm is { } bpm) yield return string.Create(CultureInfo.InvariantCulture, $"Tempo: {bpm:0} BPM");
        if (Math.Abs(TuningOffsetCents) >= 5)
            yield return string.Create(CultureInfo.InvariantCulture, $"Tuning: {TuningOffsetCents:+0;-0} cents from A=440");
    }

    /// <summary>Chord names at their columns; a chord that would touch the previous one moves right.</summary>
    public static string ChordLine(IReadOnlyList<PlacedChord> chords)
    {
        var sb = new StringBuilder();
        foreach (var chord in chords.OrderBy(c => c.Column))
        {
            int col = sb.Length == 0 ? chord.Column : Math.Max(chord.Column, sb.Length + 1);
            sb.Append(' ', col - sb.Length).Append(chord.Name);
        }
        return sb.ToString();
    }
}

/// <summary>Places the detected chords over timed lyrics.</summary>
public static class LyricsSheetBuilder
{
    public static LyricsSheet Build(SongAnalysis analysis, Lyrics lyrics, LyricsSheetOptions? options = null)
    {
        var o = options ?? new LyricsSheetOptions();
        int capo = o.Chords.Capo;
        var (played, tip) = CapoAdvisor.Prepare(analysis, capo, o.Chords.SuggestCapo);
        var sheet = BuildPlayed(played, lyrics, o with { Chords = o.Chords with { Capo = 0, SuggestCapo = false } });
        return sheet with { Capo = capo, SoundingKey = analysis.Key, CapoTip = tip };
    }

    /// <summary>Builds the sheet from the chords as played (already transposed for a capo).</summary>
    private static LyricsSheet BuildPlayed(SongAnalysis analysis, Lyrics lyrics, LyricsSheetOptions o)
    {
        bool flats = MusicalKey.TryParse(analysis.Key, out var key) && key.PrefersFlats;
        var changes = ChordSheetBuilder.Changes(analysis, o.Chords);
        var lines = lyrics.Lines.Where(l => l.Text.Length > 0).OrderBy(l => l.Start).ToList();
        var tol = TimeSpan.FromSeconds(o.EarlyToleranceSeconds);
        var songEnd = analysis.Segments.Count > 0 ? analysis.Segments.Max(s => s.End) : TimeSpan.Zero;
        if (lines.Count > 0 && lines[^1].End > songEnd) songEnd = lines[^1].End;

        string Name(Chord c) => c.IsNoChord ? "N.C." : c.ToName(flats);
        var rows = new List<LyricsSheetRow>();
        if (!lyrics.IsTimed)
        {
            rows.AddRange(lyrics.Lines.Where(l => l.Text.Length > 0)
                .Select(l => new LyricsSheetRow(TimeSpan.Zero, l.Text, []) { StartsStanza = l.StartsStanza }));
            return new LyricsSheet(analysis.Key, analysis.Bpm, analysis.TuningOffsetCents, lyrics.Origin, rows)
            {
                IsTimed = false,
                Note = lyrics.Note ?? "The lyrics have no times, so the chords could not be placed over the words.",
                Chords = ChordSheetBuilder.Build(analysis, o.Chords),
            };
        }
        if (changes.Count == 0 || lines.Count == 0)
        {
            rows.AddRange(lines.Select(l => new LyricsSheetRow(l.Start, l.Text, [])));
            return new LyricsSheet(analysis.Key, analysis.Bpm, analysis.TuningOffsetCents, lyrics.Origin, rows) { Note = lyrics.Note };
        }

        AddPassage("Intro", TimeSpan.Zero, lines[0].Start - tol, o.IntroOutroSeconds);
        var previousEnd = TimeSpan.Zero;
        for (int i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            bool last = i + 1 == lines.Count;
            bool gapAfter = !last && (lines[i + 1].Start - line.End).TotalSeconds >= o.InstrumentalGapSeconds;
            var windowEnd = last || gapAfter ? line.End : lines[i + 1].Start - tol;
            if (windowEnd < line.Start) windowEnd = line.Start;

            var placed = new List<PlacedChord>();
            var opening = ChordAt(line.Start);
            var inside = changes.Where(c => c.Start >= line.Start - tol && c.Start < windowEnd).ToList();
            if (inside.Count == 0 || Column(line, inside[0].Start) > 0)
                placed.Add(new PlacedChord(0, Name(opening.Chord), line.Start));
            foreach (var change in inside)
                placed.Add(new PlacedChord(Column(line, change.Start), Name(change.Chord), change.Start));

            bool stanza = rows.Count == 0 || rows[^1].Label is not null || line.StartsStanza ||
                          (line.Start - previousEnd).TotalSeconds >= o.StanzaGapSeconds;
            rows.Add(new LyricsSheetRow(line.Start, line.Text, placed) { StartsStanza = stanza });
            previousEnd = line.End;

            if (gapAfter) AddPassage("Instrumental", line.End, lines[i + 1].Start - tol, o.InstrumentalGapSeconds);
        }
        AddPassage("Outro", lines[^1].End, songEnd, o.IntroOutroSeconds);

        return new LyricsSheet(analysis.Key, analysis.Bpm, analysis.TuningOffsetCents, lyrics.Origin, rows) { Note = lyrics.Note };

        ChordChange ChordAt(TimeSpan t)
        {
            var current = changes[0];
            foreach (var c in changes)
            {
                if (c.Start > t) break;
                current = c;
            }
            return current;
        }

        void AddPassage(string label, TimeSpan from, TimeSpan to, double minSeconds)
        {
            if ((to - from).TotalSeconds < minSeconds) return;
            var seq = new List<ChordChange> { ChordAt(from) };
            seq.AddRange(changes.Where(c => c.Start > from && c.Start < to));

            var names = new List<PlacedChord>();
            foreach (var c in seq)
            {
                string name = Name(c.Chord);
                if (names.Count == 0 || names[^1].Name != name) names.Add(new PlacedChord(0, name, c.Start));
            }
            while (names.Count > 0 && names[0].Name == "N.C.") names.RemoveAt(0);
            while (names.Count > 0 && names[^1].Name == "N.C.") names.RemoveAt(names.Count - 1);
            if (names.Count == 0) return;

            var start = names[0].Time > from ? names[0].Time : from;
            rows.Add(new LyricsSheetRow(start, "", names) { Label = label, StartsStanza = true });
        }
    }

    /// <summary>The character of the line that is being sung at <paramref name="time"/> (start of a word).</summary>
    internal static int Column(LyricLine line, TimeSpan time)
    {
        if (time <= line.Start) return 0;
        var early = TimeSpan.FromSeconds(0.15);

        if (line.Words.Count > 0)
        {
            int column = 0;
            foreach (var w in line.Words)
            {
                if (w.Start > time + early) break;
                column = w.Column;
            }
            return column;
        }

        var span = line.End - line.Start;
        if (span <= TimeSpan.Zero) return 0;
        double fraction = Math.Clamp((time - line.Start) / span, 0, 1);
        int target = (int)Math.Round(fraction * line.Text.Length);

        // Snap to the nearest word start.
        int best = 0;
        for (int i = 0; i < line.Text.Length; i++)
        {
            bool wordStart = !char.IsWhiteSpace(line.Text[i]) && (i == 0 || char.IsWhiteSpace(line.Text[i - 1]));
            if (wordStart && Math.Abs(i - target) <= Math.Abs(best - target)) best = i;
            if (i > target && wordStart) break;
        }
        return best;
    }
}
