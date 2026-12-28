using GuitarChords.Core;

namespace GuitarChords.Core.Tests;

public class LyricsParsingTests
{
    private static TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);

    [Fact]
    public void Lrc_reads_lines_metadata_repeats_and_offset()
    {
        const string lrc = """
            [ar:Someone]
            [ti:Test song]
            [offset:+500]
            [00:10.50]Walking down the road
            [00:14.00][00:30.00]Sun is in my eyes
            [00:20.25]
            [00:22.00]Back home again
            """;

        var lyrics = Lyrics.ParseLrc(lrc);

        Assert.Equal(["Walking down the road", "Sun is in my eyes", "Back home again", "Sun is in my eyes"],
            lyrics.Lines.Select(l => l.Text));
        Assert.Equal(S(10.0), lyrics.Lines[0].Start);          // +500 ms offset shows lyrics earlier
        Assert.Equal(S(13.5), lyrics.Lines[0].End);
        Assert.Equal(S(29.5), lyrics.Lines[3].Start);
    }

    [Fact]
    public void Lrc_enhanced_word_times_are_kept()
    {
        var lyrics = Lyrics.ParseLrc("[00:05.00]<00:05.00>Walking <00:05.80>down <00:06.40>the <00:06.70>road");

        var line = Assert.Single(lyrics.Lines);
        Assert.Equal("Walking down the road", line.Text);
        Assert.Equal([0, 8, 13, 17], line.Words.Select(w => w.Column));
        Assert.Equal(S(6.4), line.Words[2].Start);
    }

    [Fact]
    public void Syllable_pieces_are_joined_and_word_pieces_spaced()
    {
        var line = LyricLine.FromWords([(S(1), "won"), (S(1.2), "der"), (S(1.4), "ful"), (S(1.6), " day")], S(3));

        Assert.NotNull(line);
        Assert.Equal("wonderful day", line.Text);
        Assert.Equal([0, 3, 6, 10], line.Words.Select(w => w.Column));
    }

    [Fact]
    public void Srt_cues_become_lines_split_by_text_length()
    {
        const string srt = """
            1
            00:00:12,000 --> 00:00:16,000
            First row here
            Second row here

            2
            00:00:17,500 --> 00:00:19,000
            <i>Third one</i> &amp; more
            """;

        var lyrics = Lyrics.ParseSubtitles(srt);

        Assert.Equal(["First row here", "Second row here", "Third one & more"], lyrics.Lines.Select(l => l.Text));
        Assert.Equal(S(12), lyrics.Lines[0].Start);
        Assert.Equal(lyrics.Lines[0].End, lyrics.Lines[1].Start);
        Assert.Equal(S(16), lyrics.Lines[1].End);
    }

    [Fact]
    public void Vtt_drops_annotations_and_reads_inline_word_times()
    {
        const string vtt = """
            WEBVTT

            00:01.000 --> 00:04.000
            [Music] ♪

            00:05.000 --> 00:08.000
            Walking<00:00:05.600><c> down</c><00:00:06.200><c> the</c><00:00:06.500><c> road</c>
            """;

        var lyrics = Lyrics.ParseSubtitles(vtt);

        var line = Assert.Single(lyrics.Lines);
        Assert.Equal("Walking down the road", line.Text);
        Assert.Equal(S(5), line.Start);
        Assert.Equal(S(6.2), line.Words[2].Start);
    }

    [Fact]
    public void Youtube_json3_uploaded_subtitles_give_line_times()
    {
        const string json = """
            {"wireMagic":"pb3","events":[
              {"tStartMs":1000,"dDurationMs":2000,"segs":[{"utf8":"[♪♪♪]"}]},
              {"tStartMs":18000,"dDurationMs":4000,"segs":[{"utf8":"Walking down the road"}]},
              {"tStartMs":22000,"dDurationMs":4000,"segs":[{"utf8":"Sun is\nin my eyes"}]}
            ]}
            """;

        var lyrics = Lyrics.ParseYouTubeJson3(json);

        Assert.Equal(["Walking down the road", "Sun is", "in my eyes"], lyrics.Lines.Select(l => l.Text));
        Assert.Equal(S(18), lyrics.Lines[0].Start);
        Assert.Empty(lyrics.Lines[0].Words);
    }

    [Fact]
    public void Youtube_json3_automatic_captions_give_word_times_and_clip_overlaps()
    {
        const string json = """
            {"events":[
              {"tStartMs":0,"dDurationMs":200000,"id":1,"segs":[{"utf8":""}]},
              {"tStartMs":300,"dDurationMs":14000,"wWinId":1,"segs":[{"utf8":"[Music]"}]},
              {"tStartMs":18000,"dDurationMs":7000,"wWinId":1,"segs":[{"utf8":"walking"},{"utf8":" down","tOffsetMs":600},{"utf8":" the","tOffsetMs":1200},{"utf8":" road","tOffsetMs":1500}]},
              {"tStartMs":21000,"wWinId":1,"aAppend":1,"segs":[{"utf8":"\n"}]},
              {"tStartMs":21010,"dDurationMs":5000,"wWinId":1,"segs":[{"utf8":"sun"},{"utf8":" is","tOffsetMs":400}]}
            ]}
            """;

        var lyrics = Lyrics.ParseYouTubeJson3(json);

        Assert.Equal(["walking down the road", "sun is"], lyrics.Lines.Select(l => l.Text));
        Assert.Equal(S(19.2), lyrics.Lines[0].Words[2].Start);
        Assert.Equal(S(21.01), lyrics.Lines[0].End);           // clipped to the next line's start
    }

    [Fact]
    public void Load_rejects_a_timed_format_file_without_times()
    {
        // A plain .txt is accepted as lyrics without times (see DescriptionLyricsTests); an .lrc must have times.
        string path = Path.Combine(Path.GetTempPath(), $"lyrics-{Guid.NewGuid():N}.lrc");
        File.WriteAllText(path, "Just some words\nwithout any times");
        try
        {
            Assert.Throws<InvalidDataException>(() => Lyrics.Load(path));
        }
        finally
        {
            File.Delete(path);
        }
    }
}

public class CaptionTrackSelectorTests
{
    [Fact]
    public void Prefers_uploaded_subtitles_in_the_video_language()
    {
        var track = CaptionTrackSelector.Select("en", ["de-DE", "en", "es-419"], ["en-orig", "es-en", "fr-en"]);
        Assert.Equal(new CaptionTrack("en", false), track);
    }

    [Fact]
    public void Matches_regional_variants_of_the_language()
    {
        var track = CaptionTrackSelector.Select("es", ["en", "es-419"], ["es-orig"]);
        Assert.Equal(new CaptionTrack("es-419", false), track);
    }

    [Fact]
    public void Falls_back_to_original_automatic_captions_and_skips_translations()
    {
        var track = CaptionTrackSelector.Select("es", ["en"], ["es-orig", "en-es", "fr-es"]);
        Assert.Equal(new CaptionTrack("es-orig", true), track);
    }

    [Fact]
    public void Uses_the_orig_marker_when_the_video_language_is_unknown()
    {
        var track = CaptionTrackSelector.Select(null, ["en", "ja"], ["pt-orig", "en-pt"]);
        Assert.Equal(new CaptionTrack("pt-orig", true), track);
    }

    [Fact]
    public void Never_picks_a_translation_of_another_language()
    {
        Assert.Null(CaptionTrackSelector.Select("es", ["live_chat"], ["en-orig", "es-en"]));
        Assert.Null(CaptionTrackSelector.Select(null, [], []));
    }

    [Fact]
    public void Honors_an_explicit_language()
    {
        var track = CaptionTrackSelector.Select("en", ["en", "pt-BR"], ["en-orig"], preferredLanguage: "pt");
        Assert.Equal(new CaptionTrack("pt-BR", false), track);
    }
}

public class LyricsSheetTests
{
    private static readonly Chord G = Chord.Major(7), D = Chord.Major(2), Em = Chord.Minor(4), C = Chord.Major(0);

    private static TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);

    private static ChordSegment Seg(double start, double end, Chord chord) => new(S(start), S(end), chord, 0.9);

    private static SongAnalysis Song(double seconds, params ChordSegment[] segments) =>
        new(segments, 120, "G major", 0)
        {
            Beats = Enumerable.Range(0, (int)(seconds / 0.5)).Select(i => S(i * 0.5)).ToList(),
        };

    private static LyricLine Timed(double start, double end, params (double Time, string Word)[] words) =>
        LyricLine.FromWords(words.Select((w, i) => (S(w.Time), (i == 0 ? "" : " ") + w.Word)), S(end))!
            with { Start = S(start) };

    [Fact]
    public void Places_each_chord_over_the_word_sung_when_it_starts()
    {
        var song = Song(20, Seg(0, 10, G), Seg(10, 12, D), Seg(12, 20, Em));
        var lyrics = new Lyrics([Timed(8, 13, (8, "Walking"), (9, "down"), (10, "the"), (12, "road"))]);

        var row = Assert.Single(LyricsSheetBuilder.Build(song, lyrics).Rows, r => r.Label is null);

        Assert.Equal("Walking down the road", row.Text);
        Assert.Equal([(0, "G"), (13, "D"), (17, "Em")], row.Chords.Select(c => (c.Column, c.Name)));
    }

    [Fact]
    public void Text_output_writes_chords_above_the_lyrics()
    {
        var song = Song(20, Seg(0, 10, G), Seg(10, 20, D));
        var lyrics = new Lyrics([Timed(8, 13, (8, "Walking"), (9, "down"), (10, "the"), (12, "road"))])
        {
            Origin = "test.lrc",
        };

        string text = LyricsSheetBuilder.Build(song, lyrics).ToText("Song");
        var rows = text.Split('\n').Select(r => r.TrimEnd('\r')).ToList();
        int lyric = rows.FindIndex(r => r.EndsWith("Walking down the road"));

        Assert.Equal("[0:08]  G            D", rows[lyric - 1]);
        Assert.Equal("        Walking down the road", rows[lyric]);
        Assert.Contains("Lyrics: test.lrc", text);
        Assert.Contains("Intro:  G", text);
    }

    [Fact]
    public void Line_without_word_times_interpolates_and_snaps_to_word_starts()
    {
        var song = Song(20, Seg(0, 12, G), Seg(12, 20, C));
        // "Walking down the road" (21 chars) sung over 4 s: the change at 12 s is halfway (character 10.5),
        // so the chord snaps to the nearest word start, "down" (8) or "the" (13).
        var lyrics = new Lyrics([new LyricLine(S(10), S(14), "Walking down the road")]);

        var row = LyricsSheetBuilder.Build(song, lyrics).Rows.Single(r => r.Label is null);

        Assert.Equal(2, row.Chords.Count);
        Assert.Contains(row.Chords[1].Column, new[] { 8, 13 });
        Assert.Equal("C", row.Chords[1].Name);
    }

    [Fact]
    public void Long_gaps_between_lines_become_instrumental_rows()
    {
        var song = Song(40, Seg(0, 10, G), Seg(10, 20, Em), Seg(20, 30, C), Seg(30, 40, D));
        var lyrics = new Lyrics([
            new LyricLine(S(4), S(8), "First line here"),
            new LyricLine(S(28), S(32), "Second line here"),
        ]);

        var rows = LyricsSheetBuilder.Build(song, lyrics).Rows;

        Assert.Equal(["Intro", null, "Instrumental", null, "Outro"], rows.Select(r => r.Label));
        Assert.Equal(["G", "Em", "C"], rows[2].Chords.Select(c => c.Name));
        Assert.Equal(["D"], rows[4].Chords.Select(c => c.Name));
    }

    [Fact]
    public void Close_chords_are_pushed_apart_in_the_chord_line()
    {
        string line = LyricsSheet.ChordLine([new PlacedChord(0, "Em", S(0)), new PlacedChord(1, "C", S(1)),
            new PlacedChord(2, "D", S(2))]);
        Assert.Equal("Em C D", line);
    }

    [Fact]
    public void ChordPro_inserts_chords_in_brackets()
    {
        var song = Song(20, Seg(0, 10, G), Seg(10, 20, D));
        var lyrics = new Lyrics([Timed(8, 13, (8, "Walking"), (9, "down"), (10, "the"), (12, "road"))]);

        string cho = LyricsSheetBuilder.Build(song, lyrics).ToChordPro("Song");

        Assert.Contains("{title: Song}", cho);
        Assert.Contains("{key: G}", cho);
        Assert.Contains("[G]Walking down [D]the road", cho);
    }

    [Fact]
    public void ChordPro_puts_chords_after_the_end_of_a_short_line()
    {
        var sheet = new LyricsSheet("G major", 120, 0, null,
            [new LyricsSheetRow(S(0), "Hey", [new PlacedChord(0, "G", S(0)), new PlacedChord(6, "D", S(1))])]);

        Assert.Contains("[G]Hey   [D]", sheet.ToChordPro());
    }

    [Fact]
    public void Lyrics_without_chords_are_still_listed()
    {
        var lyrics = new Lyrics([new LyricLine(S(1), S(3), "Only words")]);
        var sheet = LyricsSheetBuilder.Build(new SongAnalysis([], null, null, 0), lyrics);

        var row = Assert.Single(sheet.Rows);
        Assert.Empty(row.Chords);
        Assert.Contains("Only words", sheet.ToText());
    }
}
