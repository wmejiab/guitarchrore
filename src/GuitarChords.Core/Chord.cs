namespace GuitarChords.Core;

public enum ChordQuality { None, Major, Minor }

/// <summary>A chord. Root: 0 = C ... 11 = B; null when there is no chord.</summary>
public readonly record struct Chord(int? Root, ChordQuality Quality)
{
    public static Chord NoChord => new(null, ChordQuality.None);

    public static Chord Major(int root) => new(Mod12(root), ChordQuality.Major);

    public static Chord Minor(int root) => new(Mod12(root), ChordQuality.Minor);

    public bool IsNoChord => Root is null || Quality == ChordQuality.None;

    /// <summary>Pitch classes of the triad (root, third, fifth); empty for no chord.</summary>
    public int[] PitchClasses()
    {
        if (IsNoChord) return [];
        int r = Root!.Value;
        int third = Quality == ChordQuality.Minor ? 3 : 4;
        return [r, Mod12(r + third), Mod12(r + 7)];
    }

    public Chord Transpose(int semitones) =>
        IsNoChord ? NoChord : new Chord(Mod12(Root!.Value + semitones), Quality);

    public string ToName(bool useFlats = false)
    {
        if (IsNoChord) return "N";
        return NoteNames.Name(Root!.Value, useFlats) + (Quality == ChordQuality.Minor ? "m" : "");
    }

    public override string ToString() => ToName();

    public static int Mod12(int value) => ((value % 12) + 12) % 12;
}
