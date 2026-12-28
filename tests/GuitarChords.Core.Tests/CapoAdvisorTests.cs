using GuitarChords.Core;

namespace GuitarChords.Core.Tests;

public class CapoAdvisorTests
{
    private static TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);

    private static SongAnalysis Song(string key, params Chord[] chords) =>
        new(chords.Select((c, i) => new ChordSegment(S(i * 4), S(i * 4 + 4), c, 0.9)).ToList(), 120, key, 0)
        {
            Beats = Enumerable.Range(0, chords.Length * 8).Select(i => S(i * 0.5)).ToList(),
        };

    // Ab, Bbm, Db, Ab: three barre chords without a capo.
    private static readonly SongAnalysis InAb =
        Song("Ab major", Chord.Major(8), Chord.Minor(10), Chord.Major(1), Chord.Major(8));

    [Fact]
    public void Suggests_capo_1_for_Ab_Bbm_Db_played_as_G_Am_C()
    {
        var option = CapoAdvisor.Suggest(InAb);

        Assert.NotNull(option);
        Assert.Equal(1, option.Fret);
        Assert.Equal("G Am C", option.ShapeNames(useFlats: false));
        Assert.Equal("Ab Bbm Db", option.SoundingNames(useFlats: true));
        Assert.Equal(1, option.Difficulty, 3);
        Assert.Equal(0, option.BarreChords);
    }

    [Fact]
    public void Suggests_nothing_when_the_song_is_already_easy()
    {
        var song = Song("G major", Chord.Major(7), Chord.Major(0), Chord.Major(2), Chord.Minor(4));
        Assert.Null(CapoAdvisor.Suggest(song));
    }

    [Fact]
    public void Suggests_nothing_without_chords()
    {
        Assert.Null(CapoAdvisor.Suggest(new SongAnalysis([], null, null, 0)));
    }

    [Fact]
    public void Chords_that_sound_longer_weigh_more()
    {
        // F (barre) for 4 s, C/G/Am for 40 s: capo 0 is fine; nothing to gain worth a capo.
        var song = new SongAnalysis(
        [
            new ChordSegment(S(0), S(40), Chord.Major(0), 0.9),
            new ChordSegment(S(40), S(44), Chord.Major(5), 0.9),
        ], 120, "C major", 0);
        Assert.Null(CapoAdvisor.Suggest(song));
    }

    [Theory]
    [InlineData(7, ChordQuality.Major, 1.0)]   // G: open
    [InlineData(9, ChordQuality.Minor, 1.0)]   // Am: open
    [InlineData(5, ChordQuality.Major, 2.5)]   // F: barre, but has a four-string version
    [InlineData(11, ChordQuality.Minor, 2.5)]  // Bm
    public void Rates_shapes_for_learners(int root, ChordQuality quality, double expected) =>
        Assert.Equal(expected, CapoAdvisor.Difficulty(new Chord(root, quality)));

    [Fact]
    public void With_a_capo_chords_and_key_move_down()
    {
        var played = CapoAdvisor.WithCapo(InAb, 1);

        Assert.Equal("G major", played.Key);
        Assert.Equal([Chord.Major(7), Chord.Minor(9), Chord.Major(0), Chord.Major(7)], played.Segments.Select(s => s.Chord));
        Assert.Same(InAb, CapoAdvisor.WithCapo(InAb, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => CapoAdvisor.WithCapo(InAb, 13));
    }

    [Fact]
    public void The_chord_sheet_suggests_the_capo_and_can_be_written_for_it()
    {
        var plain = ChordSheetBuilder.Build(InAb);
        Assert.Equal("Tip: with a capo on fret 1 you can play G Am C instead of Ab Bbm Db (fewer barre chords).", plain.CapoTip);
        Assert.Contains(plain.CapoTip!, plain.ToText());

        var withCapo = ChordSheetBuilder.Build(InAb, new ChordSheetOptions { Capo = 1 });
        string text = withCapo.ToText();
        Assert.Equal("G major", withCapo.Key);
        Assert.Contains("Capo on fret 1: the chords are the shapes you play; the song sounds in Ab major.", text);
        Assert.Null(withCapo.CapoTip);
        Assert.Contains("| G ", text);
        Assert.DoesNotContain("Ab", withCapo.BarsText());
        Assert.Equal(["G", "Am", "C"], ChordDiagrams.UsedChords(withCapo).Select(c => c.ToName(false)));

        Assert.Null(ChordSheetBuilder.Build(InAb, new ChordSheetOptions { SuggestCapo = false }).CapoTip);
    }

    [Fact]
    public void The_lyrics_sheet_is_written_for_the_capo()
    {
        var lyrics = new Lyrics(
        [
            new LyricLine(S(0), S(8), "first line here"),
            new LyricLine(S(8), S(16), "second line here"),
        ]);

        var sheet = LyricsSheetBuilder.Build(InAb, lyrics, new LyricsSheetOptions { Chords = new ChordSheetOptions { Capo = 1 } });

        Assert.Equal(1, sheet.Capo);
        Assert.Equal("Ab major", sheet.SoundingKey);
        Assert.Contains(sheet.Rows.SelectMany(r => r.Chords), c => c.Name == "Am");
        Assert.DoesNotContain(sheet.Rows.SelectMany(r => r.Chords), c => c.Name == "Bbm");
        Assert.Contains("Capo on fret 1", sheet.ToText());
        string pro = sheet.ToChordPro();
        Assert.Contains("{capo: 1}", pro);
        Assert.Contains("{key: G}", pro);

        var plain = LyricsSheetBuilder.Build(InAb, lyrics);
        Assert.Contains("Tip: with a capo on fret 1", plain.ToText());
        Assert.Contains(plain.Rows.SelectMany(r => r.Chords), c => c.Name == "Bbm");
    }

    [Fact]
    public void Untimed_lyrics_list_the_capo_shapes_after_the_lyrics()
    {
        var sheet = LyricsSheetBuilder.Build(InAb, Lyrics.Untimed(["a line"]),
            new LyricsSheetOptions { Chords = new ChordSheetOptions { Capo = 1 } });
        string text = sheet.ToText();
        Assert.Contains("| G ", text[text.IndexOf("Chords of the song", StringComparison.Ordinal)..]);
    }
}
