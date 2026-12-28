using GuitarChords.Core;

namespace GuitarChords.Core.Tests;

public class ChordShapesTests
{
    // Open strings in standard tuning, low to high: E A D G B E.
    private static readonly int[] OpenStrings = [4, 9, 2, 7, 11, 4];

    public static TheoryData<int, bool> AllChords()
    {
        var data = new TheoryData<int, bool>();
        for (int root = 0; root < 12; root++)
        {
            data.Add(root, false);
            data.Add(root, true);
        }
        return data;
    }

    private static Chord Make(int root, bool minor) => minor ? Chord.Minor(root) : Chord.Major(root);

    private static void AssertSoundsLike(ChordShape shape, Chord chord)
    {
        var sounded = Enumerable.Range(0, 6).Where(s => shape.Frets[s] >= 0)
            .Select(s => Chord.Mod12(OpenStrings[s] + shape.Frets[s])).ToHashSet();
        Assert.True(sounded.SetEquals(chord.PitchClasses()),
            $"{chord} shape {string.Join(",", shape.Frets)} plays {string.Join(",", sounded)}");
        Assert.True(Enumerable.Range(0, 6).Count(s => shape.Frets[s] >= 0) >= 4, "at least four strings sound");
    }

    private static void AssertFingersMatchFrets(ChordShape shape)
    {
        for (int s = 0; s < 6; s++)
        {
            if (shape.Frets[s] > 0) Assert.InRange(shape.Fingers[s], 1, 4);
            else Assert.Equal(0, shape.Fingers[s]);
        }
        // A finger other than the index presses one string only, and fingers go up with the fret.
        foreach (var group in Enumerable.Range(0, 6).Where(s => shape.Fingers[s] > 1).GroupBy(s => shape.Fingers[s]))
            Assert.Single(group.Select(s => shape.Frets[s]).Distinct());
        var span = shape.Frets.Where(f => f > 0).DefaultIfEmpty(0);
        Assert.True(span.Max() - span.Min() <= 3, "a hand can reach it (four frets)");
    }

    [Theory]
    [MemberData(nameof(AllChords))]
    public void Every_major_and_minor_chord_has_a_correct_shape(int root, bool minor)
    {
        var chord = Make(root, minor);
        var shape = ChordShapes.For(chord);

        Assert.NotNull(shape);
        AssertSoundsLike(shape, chord);
        AssertFingersMatchFrets(shape);
    }

    [Theory]
    [MemberData(nameof(AllChords))]
    public void Easy_versions_are_correct_and_have_no_full_barre(int root, bool minor)
    {
        var chord = Make(root, minor);
        if (ChordShapes.EasyFor(chord) is not { } easy) return;

        AssertSoundsLike(easy, chord);
        AssertFingersMatchFrets(easy);
        Assert.Equal(1, easy.BaseFret);
        Assert.True(easy.Barre is null || easy.Barre.From >= 2, "no barre over the bass strings");
        Assert.True(ChordShapes.For(chord)!.IsHard, "easy versions exist only for hard chords");
    }

    [Fact]
    public void No_chord_has_no_shape() => Assert.Null(ChordShapes.For(Chord.NoChord));

    [Fact]
    public void Open_chords_are_not_hard_and_barre_chords_are()
    {
        Assert.False(ChordShapes.For(Chord.Major(7))!.IsHard);   // G
        Assert.False(ChordShapes.For(Chord.Minor(4))!.IsHard);   // Em
        Assert.True(ChordShapes.For(Chord.Major(5))!.IsHard);    // F
        Assert.Equal(new Barre(1, 0, 5), ChordShapes.For(Chord.Major(5))!.Barre);
        Assert.Equal(1, ChordShapes.For(Chord.Minor(11))!.BaseFret); // Bm fits in frets 1-4: drawn from the nut
        Assert.Equal(4, ChordShapes.For(Chord.Minor(1))!.BaseFret);  // C#m x46654 starts at fret 4
    }

    [Fact]
    public void Text_diagram_of_G()
    {
        var lines = ChordDiagrams.Block("G", ChordShapes.For(Chord.Major(7))!);

        Assert.Equal(["G", "    o o o", "===========", "| | | | | |", "| 1 | | | |", "2 | | | | 3", "| | | | | |"], lines);
    }

    [Fact]
    public void Text_diagram_of_Bm_shows_the_barre()
    {
        var lines = ChordDiagrams.Block("Bm", ChordShapes.For(Chord.Minor(11))!);

        Assert.Equal(["Bm", "x", "===========", "| | | | | |", "| 1-1-1-1-1", "| | | | 2 |", "| | 3 4 | |"], lines);
    }

    [Fact]
    public void Text_diagram_up_the_neck_shows_the_base_fret()
    {
        var lines = ChordDiagrams.Block("C#m", ChordShapes.For(Chord.Minor(1))!);

        Assert.Equal("-----------", lines[2]);
        Assert.Equal("| 1-1-1-1-1 4fr", lines[3]);
        Assert.Equal("| | | | 2 |", lines[4]);
        Assert.Equal("| | 3 4 | |", lines[5]);
    }

    [Fact]
    public void Diagram_section_lists_used_chords_with_easy_versions()
    {
        string text = ChordDiagrams.ToText([Chord.Major(7), Chord.Minor(11)], useFlats: false);

        Assert.Contains("Chord diagrams", text);
        Assert.Contains("Fingers: 1 index", text);
        Assert.Contains("Bm (easy)", text);
        Assert.DoesNotContain("G (easy)", text);
        Assert.Equal("", ChordDiagrams.ToText([Chord.NoChord], false));
    }

    [Fact]
    public void ChordPro_define_uses_relative_frets()
    {
        Assert.Equal("{define: C#m base-fret 4 frets x 1 3 3 2 1 fingers 0 1 3 4 2 1}",
            ChordDiagrams.ChordProDefine("C#m", ChordShapes.For(Chord.Minor(1))!));
        Assert.Equal("{define: G base-fret 1 frets 3 2 0 0 0 3 fingers 2 1 0 0 0 3}",
            ChordDiagrams.ChordProDefine("G", ChordShapes.For(Chord.Major(7))!));
    }

    [Fact]
    public void Sheets_end_with_diagrams_unless_turned_off()
    {
        var song = new SongAnalysis([new ChordSegment(TimeSpan.Zero, TimeSpan.FromSeconds(8), Chord.Major(7), 0.9)], 120, "G major", 0);
        var sheet = ChordSheetBuilder.Build(song);

        Assert.Contains("Chord diagrams", sheet.ToText());
        Assert.DoesNotContain("Chord diagrams", sheet.ToText(diagrams: false));

        var lyrics = new Lyrics([new LyricLine(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(4), "Hello there")]);
        var lyricsSheet = LyricsSheetBuilder.Build(song, lyrics);
        Assert.Contains("Chord diagrams", lyricsSheet.ToText());
        Assert.Contains("{define: G base-fret 1", lyricsSheet.ToChordPro());
    }
}
