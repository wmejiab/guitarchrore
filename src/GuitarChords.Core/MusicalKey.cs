namespace GuitarChords.Core;

public enum KeyMode { Major, Minor }

public readonly record struct MusicalKey(int Tonic, KeyMode Mode)
{
    // F, Bb, Eb, Ab, Db, Gb major and their relative minors are written with flats.
    private static readonly int[] FlatMajorTonics = [5, 10, 3, 8, 1, 6];
    private static readonly int[] FlatMinorTonics = [2, 7, 0, 5, 10, 3];

    public bool PrefersFlats =>
        (Mode == KeyMode.Major ? FlatMajorTonics : FlatMinorTonics).Contains(Chord.Mod12(Tonic));

    public override string ToString() =>
        $"{NoteNames.Name(Tonic, PrefersFlats)} {(Mode == KeyMode.Major ? "major" : "minor")}";

    /// <summary>Parses names such as "G major", "Bb minor", "F#m" or "Eb".</summary>
    public static bool TryParse(string? text, out MusicalKey key)
    {
        key = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var span = text.Trim().AsSpan();
        if (!NoteNames.TryParse(span, out int tonic, out int consumed)) return false;

        var rest = span[consumed..].Trim().ToString().ToLowerInvariant();
        KeyMode? mode = rest switch
        {
            "" or "major" or "maj" => KeyMode.Major,
            "m" or "minor" or "min" => KeyMode.Minor,
            _ => null,
        };
        if (mode is null) return false;

        key = new MusicalKey(tonic, mode.Value);
        return true;
    }
}
