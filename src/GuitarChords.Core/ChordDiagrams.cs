using System.Text;

namespace GuitarChords.Core;

/// <summary>Chord diagrams as plain text and as ChordPro {define} lines.</summary>
public static class ChordDiagrams
{
    private const int BlockWidth = 16;
    private const int PerRow = 5;

    public const string Legend =
        "Fingers: 1 index, 2 middle, 3 ring, 4 little. x = do not play the string, o = open string,\n" +
        "1-1-1 = barre (index finger across those strings). Strings from low E (left) to high E (right).";

    /// <summary>Distinct chords of a chord sheet, in order of first appearance (no "N.C.").</summary>
    public static IReadOnlyList<Chord> UsedChords(ChordSheet sheet) =>
        sheet.Lines.SelectMany(l => l.Bars).SelectMany(b => b.Beats).Where(c => !c.IsNoChord).Distinct().ToList();

    /// <summary>Distinct chords of a lyrics sheet, in order of first appearance (no "N.C.").</summary>
    public static IReadOnlyList<Chord> UsedChords(LyricsSheet sheet) =>
        sheet.Chords is { } chordSheet ? UsedChords(chordSheet) :
        sheet.Rows.SelectMany(r => r.Chords)
            .Select(c => ChordLabel.TryParseMajMin(c.Name, out var chord) ? chord : Chord.NoChord)
            .Where(c => !c.IsNoChord).Distinct().ToList();

    /// <summary>
    /// The diagrams of <paramref name="chords"/> side by side, five per row, each standard shape followed
    /// by its easier version when it has one.
    /// </summary>
    public static string ToText(IEnumerable<Chord> chords, bool useFlats)
    {
        var shapes = new List<(string Title, ChordShape Shape)>();
        foreach (var chord in chords)
        {
            if (ChordShapes.For(chord) is not { } shape) continue;
            string name = chord.ToName(useFlats);
            shapes.Add((name, shape));
            if (ChordShapes.EasyFor(chord) is { } easy) shapes.Add(($"{name} (easy)", easy));
        }
        if (shapes.Count == 0) return "";

        var sb = new StringBuilder();
        sb.AppendLine("Chord diagrams");
        sb.AppendLine(Legend);
        for (int i = 0; i < shapes.Count; i += PerRow)
        {
            sb.AppendLine();
            var blocks = shapes.Skip(i).Take(PerRow).Select(s => Block(s.Title, s.Shape)).ToList();
            int height = blocks.Max(b => b.Count);
            for (int line = 0; line < height; line++)
            {
                var row = string.Concat(blocks.Select(b => (line < b.Count ? b[line] : "").PadRight(BlockWidth)));
                sb.AppendLine(row.TrimEnd());
            }
        }
        return sb.ToString();
    }

    /// <summary>
    /// One diagram as text lines. Example (G):
    /// <code>
    /// G
    ///     o o o
    /// ===========
    /// | | | | | |
    /// | 1 | | | |
    /// 2 | | | | 3
    /// | | | | | |
    /// </code>
    /// </summary>
    public static List<string> Block(string title, ChordShape shape)
    {
        var lines = new List<string> { title };
        var markers = new char[11];
        Array.Fill(markers, ' ');
        for (int s = 0; s < ChordShape.Strings; s++)
            markers[s * 2] = shape.Frets[s] switch { -1 => 'x', 0 => 'o', _ => ' ' };
        lines.Add(new string(markers).TrimEnd());

        int baseFret = shape.BaseFret;
        lines.Add(baseFret == 1 ? "===========" : "-----------");
        var barre = shape.Barre;
        for (int row = 0; row < shape.FretRows; row++)
        {
            int fret = baseFret + row;
            var chars = new char[11];
            Array.Fill(chars, ' ');
            for (int s = 0; s < ChordShape.Strings; s++)
            {
                chars[s * 2] = shape.Frets[s] == fret
                    ? (char)('0' + Math.Max(1, shape.Fingers[s]))
                    : '|';
                if (barre is not null && barre.Fret == fret && s >= barre.From && s < barre.To) chars[s * 2 + 1] = '-';
            }
            if (barre is not null && barre.Fret == fret)
                for (int s = barre.From; s <= barre.To; s++) chars[s * 2] = '1';
            string text = new(chars);
            if (row == 0 && baseFret > 1) text += $" {baseFret}fr";
            lines.Add(text.TrimEnd());
        }
        return lines;
    }

    /// <summary>
    /// ChordPro {define} line, so ChordPro apps draw the same diagram, e.g.
    /// "{define: C#m base-fret 4 frets x 1 3 3 2 1 fingers 0 1 3 4 2 1}".
    /// </summary>
    public static string ChordProDefine(string name, ChordShape shape)
    {
        int baseFret = shape.BaseFret;
        string frets = string.Join(" ", shape.Frets.Select(f => f switch
        {
            -1 => "x",
            0 => "0",
            _ => (f - baseFret + 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
        }));
        string fingers = string.Join(" ", shape.Fingers);
        return $"{{define: {name} base-fret {baseFret} frets {frets} fingers {fingers}}}";
    }
}
