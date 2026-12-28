namespace GuitarChords.Core;

public static class NoteNames
{
    private static readonly string[] Sharps = ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"];
    private static readonly string[] Flats = ["C", "Db", "D", "Eb", "E", "F", "Gb", "G", "Ab", "A", "Bb", "B"];

    public static string Name(int pitchClass, bool useFlats = false) =>
        (useFlats ? Flats : Sharps)[Chord.Mod12(pitchClass)];

    /// <summary>
    /// Parses a note name (letter plus any number of #, b, ♯, ♭) at the start of <paramref name="text"/>.
    /// </summary>
    public static bool TryParse(ReadOnlySpan<char> text, out int pitchClass, out int consumed)
    {
        pitchClass = 0;
        consumed = 0;
        if (text.IsEmpty) return false;

        int? natural = char.ToUpperInvariant(text[0]) switch
        {
            'C' => 0, 'D' => 2, 'E' => 4, 'F' => 5, 'G' => 7, 'A' => 9, 'B' => 11,
            _ => null,
        };
        if (natural is null) return false;

        int pc = natural.Value;
        int i = 1;
        while (i < text.Length)
        {
            if (text[i] is '#' or '♯') pc++;
            else if (text[i] is 'b' or '♭') pc--;
            else break;
            i++;
        }

        pitchClass = Chord.Mod12(pc);
        consumed = i;
        return true;
    }
}
