namespace GuitarChords.Core;

/// <summary>The 25-state major/minor vocabulary: 12 major, 12 minor and "no chord".</summary>
public static class ChordVocabulary
{
    public const int Count = 25;
    public const int NoChordIndex = 24;

    public static IReadOnlyList<Chord> MajMin { get; } =
        [.. Enumerable.Range(0, 12).Select(Chord.Major),
         .. Enumerable.Range(0, 12).Select(Chord.Minor),
         Chord.NoChord];

    public static int IndexOf(Chord chord) => chord switch
    {
        { IsNoChord: true } => NoChordIndex,
        { Quality: ChordQuality.Major } => chord.Root!.Value,
        _ => 12 + chord.Root!.Value,
    };
}
