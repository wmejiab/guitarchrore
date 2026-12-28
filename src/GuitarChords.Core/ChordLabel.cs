namespace GuitarChords.Core;

public static class ChordLabel
{
    /// <summary>
    /// Parses a chord label and reduces it to the major/minor vocabulary.
    /// Accepts plain names ("G", "F#m", "Bb7", "Am7/G") and MIREX labels ("G:maj", "A:min7", "N").
    /// Returns false for labels with no major/minor triad (dim, aug, sus, power chords, "X")
    /// or that cannot be parsed: those spans are excluded from scoring.
    /// </summary>
    public static bool TryParseMajMin(string? label, out Chord chord)
    {
        chord = Chord.NoChord;
        if (string.IsNullOrWhiteSpace(label)) return false;

        var text = label.Trim();
        if (text is "N" or "NC" or "N.C." or "N.C") return true;

        if (!NoteNames.TryParse(text, out int root, out int consumed)) return false;

        var suffix = text[consumed..];
        int slash = suffix.IndexOf('/');
        if (slash >= 0) suffix = suffix[..slash];
        suffix = suffix.TrimStart(':');

        var quality = ReduceQuality(suffix);
        if (quality is null) return false;

        chord = new Chord(root, quality.Value);
        return true;
    }

    private static ChordQuality? ReduceQuality(string s)
    {
        if (s.Contains("dim", StringComparison.OrdinalIgnoreCase) ||
            s.Contains("aug", StringComparison.OrdinalIgnoreCase) ||
            s.Contains("sus", StringComparison.OrdinalIgnoreCase) ||
            s.Contains("b5") || s.Contains("hdim") ||
            s.StartsWith('+') || s.StartsWith('°') || s.StartsWith('ø'))
        {
            return null;
        }

        if (s.Length == 0) return ChordQuality.Major;
        if (s.StartsWith("maj", StringComparison.OrdinalIgnoreCase) || s.StartsWith('M')) return ChordQuality.Major;
        if (s.StartsWith("min", StringComparison.Ordinal) || s.StartsWith('m') || s.StartsWith('-')) return ChordQuality.Minor;
        if (s == "5" || s == "1") return null; // power chord / single note: no third
        if (char.IsDigit(s[0]) || s.StartsWith("add", StringComparison.Ordinal)) return ChordQuality.Major;
        return null;
    }
}
