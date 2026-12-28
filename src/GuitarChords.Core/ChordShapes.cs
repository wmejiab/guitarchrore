namespace GuitarChords.Core;

/// <summary>
/// Where to put the fingers for a chord on a guitar in standard tuning (E A D G B E).
/// Arrays go from the low E string (index 0) to the high E string (index 5).
/// <see cref="Frets"/>: -1 = string not played, 0 = open string, n = fret n.
/// <see cref="Fingers"/>: 0 = no finger, 1 index, 2 middle, 3 ring, 4 little finger.
/// </summary>
public sealed record ChordShape(Chord Chord, int[] Frets, int[] Fingers, bool IsEasyVersion = false)
{
    public const int Strings = 6;

    /// <summary>Lowest fret drawn: 1 when the shape fits in the first four frets (the nut is drawn).</summary>
    public int BaseFret
    {
        get
        {
            var pressed = Frets.Where(f => f > 0).ToList();
            if (pressed.Count == 0 || pressed.Max() <= 4) return 1;
            return pressed.Min();
        }
    }

    /// <summary>Number of fret rows to draw (at least 4).</summary>
    public int FretRows => Math.Max(4, Frets.Where(f => f > 0).Select(f => f - BaseFret + 1).DefaultIfEmpty(0).Max());

    /// <summary>
    /// A barre: the index finger pressing several strings at the same fret, from string
    /// <see cref="Barre.From"/> to <see cref="Barre.To"/> (inclusive, 0 = low E). Null when there is none.
    /// </summary>
    public Barre? Barre
    {
        get
        {
            var withIndex = Enumerable.Range(0, Strings).Where(s => Fingers[s] == 1 && Frets[s] > 0).ToList();
            if (withIndex.Count < 2) return null;
            int fret = withIndex.Min(s => Frets[s]);
            var atFret = withIndex.Where(s => Frets[s] == fret).ToList();
            return atFret.Count < 2 ? null : new Barre(fret, atFret.Min(), atFret.Max());
        }
    }

    /// <summary>Hard for beginners: needs a barre, or starts high up the neck.</summary>
    public bool IsHard => Barre is { From: <= 1 } || BaseFret > 1;
}

public sealed record Barre(int Fret, int From, int To);

/// <summary>
/// One standard shape for every major and minor chord (the open position when it exists, else the usual
/// barre), plus a simpler four-string version for most barre chords, for people who are learning.
/// </summary>
public static class ChordShapes
{
    private static readonly Dictionary<Chord, ChordShape> Standard = new();
    private static readonly Dictionary<Chord, ChordShape> Easy = new();

    static ChordShapes()
    {
        // Major chords: root (0 = C), frets, fingers.
        Add(Chord.Major(0), "x32010", "032010");
        Add(Chord.Major(1), "x46664", "012341");
        Add(Chord.Major(2), "xx0232", "000132");
        Add(Chord.Major(3), "x68886", "012341");
        Add(Chord.Major(4), "022100", "023100");
        Add(Chord.Major(5), "133211", "134211");
        Add(Chord.Major(6), "244322", "134211");
        Add(Chord.Major(7), "320003", "210003");
        Add(Chord.Major(8), "466544", "134211");
        Add(Chord.Major(9), "x02220", "001230");
        Add(Chord.Major(10), "x13331", "012341");
        Add(Chord.Major(11), "x24442", "012341");

        // Minor chords.
        Add(Chord.Minor(0), "x35543", "013421");
        Add(Chord.Minor(1), "x46654", "013421");
        Add(Chord.Minor(2), "xx0231", "000231");
        Add(Chord.Minor(3), "x68876", "013421");
        Add(Chord.Minor(4), "022000", "023000");
        Add(Chord.Minor(5), "133111", "134111");
        Add(Chord.Minor(6), "244222", "134111");
        Add(Chord.Minor(7), "355333", "134111");
        Add(Chord.Minor(8), "466444", "134111");
        Add(Chord.Minor(9), "x02210", "002310");
        Add(Chord.Minor(10), "x13321", "013421");
        Add(Chord.Minor(11), "x24432", "013421");

        // Simpler versions on the four thin strings (no full barre), for chords that otherwise need one.
        AddEasy(Chord.Major(1), "xx3121", "003121");
        AddEasy(Chord.Major(3), "xx1343", "001243");
        AddEasy(Chord.Major(5), "xx3211", "003211");
        AddEasy(Chord.Major(6), "xx4322", "003211");
        AddEasy(Chord.Major(8), "xx1114", "001114");
        AddEasy(Chord.Major(10), "xx3331", "002341");
        AddEasy(Chord.Major(11), "xx4442", "002341");
        AddEasy(Chord.Minor(0), "xx1013", "001024");
        AddEasy(Chord.Minor(1), "xx2120", "002130");
        AddEasy(Chord.Minor(3), "xx1342", "001342");
        AddEasy(Chord.Minor(5), "xx3111", "003111");
        AddEasy(Chord.Minor(6), "xx4222", "003111");
        AddEasy(Chord.Minor(7), "xx0333", "000111");
        AddEasy(Chord.Minor(8), "xx1104", "001204");
        AddEasy(Chord.Minor(10), "xx3321", "003421");
        AddEasy(Chord.Minor(11), "xx4432", "003421");
    }

    /// <summary>The standard shape, or null for "no chord".</summary>
    public static ChordShape? For(Chord chord) => Standard.GetValueOrDefault(chord);

    /// <summary>A simpler shape without a full barre, when the standard one needs a barre.</summary>
    public static ChordShape? EasyFor(Chord chord) => Easy.GetValueOrDefault(chord);

    private static void Add(Chord chord, string frets, string fingers) => Standard[chord] = Parse(chord, frets, fingers, false);

    private static void AddEasy(Chord chord, string frets, string fingers) => Easy[chord] = Parse(chord, frets, fingers, true);

    private static ChordShape Parse(Chord chord, string frets, string fingers, bool easy) =>
        new(chord,
            frets.Select(c => c == 'x' ? -1 : c - '0').ToArray(),
            fingers.Select(c => c - '0').ToArray(),
            easy);
}
