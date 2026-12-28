using GuitarChords.Core;

namespace GuitarChords.Core.Tests;

public class ChordSheetTests
{
    private static readonly Chord G = Chord.Major(7), D = Chord.Major(2), Em = Chord.Minor(4), C = Chord.Major(0);

    private static ChordSegment Seg(double start, double end, Chord chord, double confidence = 0.9) =>
        new(TimeSpan.FromSeconds(start), TimeSpan.FromSeconds(end), chord, confidence);

    /// <summary>Beats every 0.5 s (120 BPM) from 0 to <paramref name="seconds"/>.</summary>
    private static SongAnalysis Song(double seconds, string? key, params ChordSegment[] segments) =>
        new(segments, 120, key, 0)
        {
            Beats = Enumerable.Range(0, (int)(seconds / 0.5)).Select(i => TimeSpan.FromSeconds(i * 0.5)).ToList(),
        };

    private static List<string> BarNames(ChordSheet sheet, bool flats = false) =>
        sheet.Lines.SelectMany(l => l.Bars)
            .Select(b => string.Join(" ", b.Beats.Select(c => c.IsNoChord ? "N" : c.ToName(flats))))
            .ToList();

    [Fact]
    public void Groups_beats_into_bars_and_lines()
    {
        var song = Song(16, "G major", Seg(0, 2, G), Seg(2, 4, D), Seg(4, 6, Em), Seg(6, 8, C),
            Seg(8, 10, G), Seg(10, 12, D), Seg(12, 14, Em), Seg(14, 16, C));

        var sheet = ChordSheetBuilder.Build(song);

        Assert.Equal(2, sheet.Lines.Count);
        Assert.All(sheet.Lines, l => Assert.Equal(4, l.Bars.Count));
        Assert.Equal(TimeSpan.FromSeconds(8), sheet.Lines[1].Start);
        Assert.Equal(["G G G G", "D D D D", "Em Em Em Em", "C C C C"], BarNames(sheet).Take(4));
    }

    [Fact]
    public void Removes_chords_shorter_than_two_beats()
    {
        var song = Song(4, "G major", Seg(0, 1.0, G), Seg(1.0, 1.4, Em), Seg(1.4, 4, G));

        var sheet = ChordSheetBuilder.Build(song);

        Assert.Equal(["G G G G", "G G G G"], BarNames(sheet));
    }

    [Fact]
    public void Low_confidence_chords_keep_the_previous_chord()
    {
        var song = Song(4, "G major", Seg(0, 2, G), Seg(2, 4, D, confidence: 0.1));

        Assert.Equal(["G G G G", "G G G G"], BarNames(ChordSheetBuilder.Build(song)));
    }

    [Fact]
    public void Two_chords_in_a_bar_are_written_per_beat()
    {
        var song = Song(4, "G major", Seg(0, 1, G), Seg(1, 2, D), Seg(2, 4, Em));

        var sheet = ChordSheetBuilder.Build(song);
        var text = sheet.ToText();

        Assert.Equal(["G G D D", "Em Em Em Em"], BarNames(sheet));
        Assert.Contains("G . D .", text);
    }

    [Fact]
    public void Bars_start_where_most_chords_change_with_a_pickup_bar()
    {
        // Changes every 4 beats, but starting on beat index 1: one pickup beat.
        var song = Song(8.5, "G major", Seg(0, 0.5, C), Seg(0.5, 2.5, G), Seg(2.5, 4.5, D),
            Seg(4.5, 6.5, Em), Seg(6.5, 8.5, C));

        var sheet = ChordSheetBuilder.Build(song, new ChordSheetOptions { MinChordBeats = 1 });

        Assert.Single(sheet.Lines[0].Bars);
        Assert.Single(sheet.Lines[0].Bars[0].Beats);
        Assert.Equal(["C", "G G G G", "D D D D", "Em Em Em Em", "C C C C"], BarNames(sheet));
    }

    [Fact]
    public void Leading_and_trailing_silence_is_trimmed()
    {
        var song = Song(8, "G major", Seg(0, 2, Chord.NoChord), Seg(2, 6, G), Seg(6, 8, Chord.NoChord));

        Assert.Equal(["G G G G", "G G G G"], BarNames(ChordSheetBuilder.Build(song)));
    }

    [Fact]
    public void Uses_flats_when_the_key_does()
    {
        var song = Song(4, "F major", Seg(0, 2, Chord.Major(5)), Seg(2, 4, Chord.Major(10)));

        var text = ChordSheetBuilder.Build(song).ToText("Test");

        Assert.Contains("| F ", text);
        Assert.Contains("| Bb ", text);
        Assert.DoesNotContain("A#", text);
        Assert.StartsWith("Test", text);
    }

    [Fact]
    public void Without_beats_uses_the_tempo_grid()
    {
        var song = new SongAnalysis([Seg(0, 2.4, G), Seg(2.4, 4.8, D)], 100, "G major", 0);

        var sheet = ChordSheetBuilder.Build(song);

        Assert.Equal(["G G G G", "D D D D"], BarNames(sheet));
        Assert.Equal(TimeSpan.FromSeconds(2.4), sheet.Lines[0].Bars[1].Start);
    }

    [Fact]
    public void Empty_or_silent_songs_produce_an_empty_sheet()
    {
        Assert.Empty(ChordSheetBuilder.Build(new SongAnalysis([], null, null, 0)).Lines);
        var silent = ChordSheetBuilder.Build(Song(4, null, Seg(0, 4, Chord.NoChord)));
        Assert.Empty(silent.Lines);
        Assert.Contains("no chords detected", silent.ToText());
    }

    [Fact]
    public void Text_has_header_timestamps_and_aligned_bars()
    {
        var song = Song(16, "G major", Seg(0, 8, G), Seg(8, 16, Em)) with { TuningOffsetCents = 12 };

        var lines = ChordSheetBuilder.Build(song).ToText().Split(Environment.NewLine);

        Assert.Contains("Key: G major", lines[0]);
        Assert.Contains("Tempo: 120 BPM", lines[0]);
        Assert.Contains("Tuning: +12 cents", lines[0]);
        Assert.StartsWith("[0:00]  | G  | G  | G  | G  |", lines[3]);
        Assert.StartsWith("[0:08]  | Em | Em | Em | Em |", lines[4]);
    }
}
