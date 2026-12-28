using GuitarChords.Core;

namespace GuitarChords.Core.Tests;

public class DescriptionLyricsTests
{
    private static TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);

    // Invented lyrics in a typical music-video description.
    private const string Description = """
        Video oficial de "Camino al Mar" 🌊
        Escúchala en Spotify: https://open.spotify.com/track/abc123
        Suscríbete al canal ➜ https://youtube.com/@artista

        Dirección: Ana Gómez
        Prod. by DJ Norte
        Mix & Master: Estudio Sur

        Letra:

        [Verso 1]
        Caminando por la orilla
        con la arena entre los pies
        el sol se esconde despacio
        y te vuelvo a ver otra vez

        [Coro]
        Camino al mar, camino al mar (x2)
        llévame contigo a navegar
        no quiero volver a la ciudad
        quiero quedarme junto al mar

        Daddy Norte:
        La luna sale temprano
        y la noche empieza a cantar

        #CaminoAlMar #Musica #2026
        © 2026 Sello Inventado. Todos los derechos reservados.
        """;

    [Fact]
    public void Extracts_the_lyric_block_skipping_links_credits_labels_and_hashtags()
    {
        var lines = DescriptionLyrics.Extract(Description);

        Assert.NotNull(lines);
        Assert.Equal(
        [
            "Caminando por la orilla", "con la arena entre los pies", "el sol se esconde despacio",
            "y te vuelvo a ver otra vez", "",
            "Camino al mar, camino al mar", "llévame contigo a navegar", "no quiero volver a la ciudad",
            "quiero quedarme junto al mar", "",
            "La luna sale temprano", "y la noche empieza a cantar",
        ], lines);
    }

    [Fact]
    public void Works_without_a_lyrics_heading()
    {
        string text = string.Join("\n", Description.Split('\n').Where(l => l.Trim() != "Letra:"));
        var lines = DescriptionLyrics.Extract(text);
        Assert.NotNull(lines);
        Assert.Equal("Caminando por la orilla", lines[0]);
    }

    [Fact]
    public void Handles_double_spaced_lyrics_with_chord_lines_in_between()
    {
        const string text = """
            Instagram: https://www.instagram.com/someone/
            Letra y acordes:

            C              Em            F

             Caminando por la orilla

            Am                 G

             con la arena entre los pies

            C              Em            F

            el sol se esconde despacio

                       G      Am

            y te vuelvo a ver otra vez



                  Dm              Em

            Camino al mar, camino al mar

            Lam   Sol   Do

            llévame contigo a navegar

            G7     C/G

            no quiero volver a la ciudad

            quiero quedarme junto al mar
            """;

        var lines = DescriptionLyrics.Extract(text);

        Assert.NotNull(lines);
        Assert.Equal(
        [
            "Caminando por la orilla", "con la arena entre los pies", "el sol se esconde despacio",
            "y te vuelvo a ver otra vez", "",
            "Camino al mar, camino al mar", "llévame contigo a navegar", "no quiero volver a la ciudad",
            "quiero quedarme junto al mar",
        ], lines);
    }

    [Theory]
    [InlineData("Am   G   C", true)]
    [InlineData("Lam  Sol  Do  Rem", true)]
    [InlineData("F#m7  Bb/D  Csus4  Gadd9", true)]
    [InlineData("Mi corazón", false)]
    [InlineData("A veces", false)]
    public void Recognizes_chord_lines(string row, bool chords) => Assert.Equal(chords, DescriptionLyrics.IsChordLine(row));

    [Theory]
    [InlineData("")]
    [InlineData("Official video. Stream it now: https://example.com/song\nFollow us on Instagram @band\n#music")]
    [InlineData("This song was written during a long winter in the mountains, when we had nothing else to do " +
                "than play guitar by the fire.\nThanks for watching!")]
    public void Returns_null_when_the_description_has_no_lyrics(string description) =>
        Assert.Null(DescriptionLyrics.Extract(description));

    [Theory]
    [InlineData("https://bit.ly/abc", true)]
    [InlineData("Instagram: @someone", true)]
    [InlineData("Director: Ana Gómez", true)]
    [InlineData("Música de Juan Pérez", true)]
    [InlineData("----------", true)]
    [InlineData("la música de fondo suena", false)]
    [InlineData("y te vuelvo a ver otra vez", false)]
    public void Recognizes_lines_that_are_not_lyrics(string row, bool junk) =>
        Assert.Equal(junk, DescriptionLyrics.IsJunk(row));

    // ---- alignment -------------------------------------------------------------------------------

    /// <summary>Automatic captions: one timed line per phrase, one word every <paramref name="step"/> seconds.</summary>
    private static Lyrics Captions(double start, double step, params string[] phrases)
    {
        var lines = new List<LyricLine>();
        double t = start;
        foreach (var phrase in phrases)
        {
            var words = phrase.Split(' ');
            var pieces = words.Select((w, i) => (S(t + i * step), (i == 0 ? "" : " ") + w)).ToList();
            lines.Add(LyricLine.FromWords(pieces, S(t + words.Length * step))!);
            t += words.Length * step + 1;
        }
        return new Lyrics(lines);
    }

    [Fact]
    public void Gives_each_description_word_the_time_of_the_matching_caption_word()
    {
        string[] described = ["Caminando por la orilla", "con la arena entre los pies"];
        // ASR errors: "kaminando", "areña" and a missing "los".
        var captions = Captions(10, 0.5, "kaminando por la orilla con la", "areña entre pies");

        var result = LyricsAligner.Align(described, captions);

        Assert.NotNull(result);
        var lines = result.Lyrics.Lines;
        Assert.Equal(2, lines.Count);
        Assert.Equal(S(10), lines[0].Start);
        Assert.Equal("con la arena entre los pies", lines[1].Text);
        Assert.Equal(S(12), lines[1].Start);                    // "con" is the 5th caption word
        var arena = lines[1].Words[2];
        Assert.Equal("arena", lines[1].Text.Substring(arena.Column, arena.Length));
        Assert.Equal(S(14), arena.Start);                         // matched to "areña"
        var los = lines[1].Words[4];
        Assert.True(los.Start > S(14.5) && los.Start < S(15));    // interpolated between "entre" and "pies"
        Assert.Equal(0, result.EstimatedLines);
        Assert.True(result.MatchedFraction > 0.8);
    }

    [Fact]
    public void Estimates_lines_that_are_not_heard_and_counts_them()
    {
        string[] described = ["el sol se esconde despacio", "una línea que nadie canta", "y te vuelvo a ver otra vez"];
        var captions = Captions(0, 0.5, "el sol se esconde despacio", "y te vuelvo a ver otra vez");

        var result = LyricsAligner.Align(described, captions);

        Assert.NotNull(result);
        Assert.Equal(1, result.EstimatedLines);
        Assert.Equal(3, result.TotalLines);
        var lines = result.Lyrics.Lines;
        Assert.True(lines[0].Start < lines[1].Start && lines[1].Start <= lines[2].Start);
    }

    [Fact]
    public void Returns_null_when_the_description_is_another_language()
    {
        string[] described = ["Walking along the shore", "with the sand between my feet", "the sun is slowly hiding"];
        var captions = Captions(0, 0.5, "caminando por la orilla", "con la arena entre los pies", "el sol se esconde despacio");

        Assert.Null(LyricsAligner.Align(described, captions));
    }

    [Fact]
    public void A_long_pause_after_a_line_is_not_part_of_the_line()
    {
        string[] described = ["uno dos tres cuatro", "cinco seis siete ocho"];
        var captions = new Lyrics(
        [
            LyricLine.FromWords([(S(1), "uno"), (S(1.5), " dos"), (S(2), " tres"), (S(2.5), " cuatro")], S(3))!,
            LyricLine.FromWords([(S(30), "cinco"), (S(30.5), " seis"), (S(31), " siete"), (S(31.5), " ocho")], S(32))!,
        ]);

        var lines = LyricsAligner.Align(described, captions)!.Lyrics.Lines;

        Assert.True(lines[0].End < S(6));
        Assert.Equal(S(30), lines[1].Start);
    }

    [Fact]
    public void A_word_heard_far_from_its_line_is_ignored_and_follows_its_line()
    {
        // The captions put the last word of the line in the middle of a 40-second solo.
        string[] described = ["dile que solo ya no puedo continuar", "guitarra si sabes de ella"];
        var captions = new Lyrics(
        [
            LyricLine.FromWords([(S(66.5), "dile"), (S(66.9), " que"), (S(67.1), " solo"), (S(67.6), " ya"), (S(67.9), " no"), (S(68.2), " puedo")], S(69))!,
            LyricLine.FromWords([(S(88.8), "continuar")], S(91))!,
            LyricLine.FromWords([(S(112.2), "guitarra"), (S(113.2), " si"), (S(113.6), " sabes"), (S(114.1), " de"), (S(114.7), " ella")], S(116))!,
        ]);

        var lines = LyricsAligner.Align(described, captions)!.Lyrics.Lines;

        var last = lines[0].Words[^1];
        Assert.True(last.Start > S(68.2) && last.Start < S(70), $"'continuar' at {last.Start}");
        Assert.True(lines[0].End < S(72));
        Assert.Equal(S(112.2), lines[1].Start);
    }

    [Fact]
    public void Keeps_the_stanza_breaks_of_the_description()
    {
        string[] described = ["uno dos tres cuatro", "", "cinco seis siete ocho"];
        var captions = Captions(0, 0.5, "uno dos tres cuatro", "cinco seis siete ocho");

        var lines = LyricsAligner.Align(described, captions)!.Lyrics.Lines;

        Assert.False(lines[0].StartsStanza);
        Assert.True(lines[1].StartsStanza);
    }

    [Theory]
    [InlineData("¡Despacito!", "despacito")]
    [InlineData("Corazón,", "corazon")]
    [InlineData("...", "")]
    public void Normalizes_words(string word, string expected) => Assert.Equal(expected, LyricsAligner.Normalize(word));

    [Fact]
    public void Short_words_must_match_exactly()
    {
        Assert.Equal(0, LyricsAligner.Similarity("y", "a"));
        Assert.Equal(1, LyricsAligner.Similarity("mar", "mar"));
        Assert.True(LyricsAligner.Similarity("caminando", "kaminando") > 0.8);
    }

    // ---- lyrics without times --------------------------------------------------------------------

    private static readonly Chord G = Chord.Major(7), D = Chord.Major(2), Em = Chord.Minor(4);

    private static SongAnalysis Song() =>
        new([new ChordSegment(S(0), S(8), G, 0.9), new ChordSegment(S(8), S(16), D, 0.9), new ChordSegment(S(16), S(24), Em, 0.9)],
            120, "G major", 0)
        {
            Beats = Enumerable.Range(0, 48).Select(i => S(i * 0.5)).ToList(),
        };

    [Fact]
    public void Untimed_lyrics_are_shown_without_chords_over_them_with_a_note_and_the_chords_after()
    {
        var lyrics = Lyrics.Untimed(["Caminando por la orilla", "con la arena", "", "Camino al mar"], "YouTube video description",
            "No times here.");

        var sheet = LyricsSheetBuilder.Build(Song(), lyrics);
        string text = sheet.ToText("Song");

        Assert.False(sheet.IsTimed);
        Assert.All(sheet.Rows, r => Assert.Empty(r.Chords));
        Assert.True(sheet.Rows[2].StartsStanza);
        Assert.Contains("Note: No times here.", text);
        Assert.Contains("Caminando por la orilla\r\ncon la arena\r\n\r\nCamino al mar".ReplaceLineEndings(), text);
        Assert.DoesNotContain("[0:00]  Caminando", text);
        int lyricsAt = text.IndexOf("Camino al mar", StringComparison.Ordinal);
        int chordsAt = text.IndexOf("Chords of the song", StringComparison.Ordinal);
        Assert.True(chordsAt > lyricsAt);
        Assert.Contains("| G ", text[chordsAt..]);
        Assert.Contains("Chord diagrams", text);
        Assert.Contains("Em", ChordDiagrams.UsedChords(sheet).Select(c => c.ToName(false)));

        string pro = sheet.ToChordPro("Song");
        Assert.Contains("{comment: No times here.}", pro);
        Assert.Contains("Caminando por la orilla", pro);
        Assert.Contains("[G]", pro);
        Assert.Contains("{define: Em", pro);
    }

    [Fact]
    public void Untimed_lyrics_get_a_default_note()
    {
        var sheet = LyricsSheetBuilder.Build(Song(), Lyrics.Untimed(["una línea"]));
        Assert.NotNull(sheet.Note);
        Assert.Contains("could not be placed", sheet.ToText());
    }

    [Fact]
    public void A_plain_text_file_loads_as_untimed_lyrics()
    {
        string path = Path.Combine(Path.GetTempPath(), $"gc-{Guid.NewGuid():N}.txt");
        File.WriteAllText(path, "Primera línea\nSegunda línea\n\nTercera línea\n");
        try
        {
            var lyrics = Lyrics.Load(path);
            Assert.False(lyrics.IsTimed);
            Assert.Equal(3, lyrics.Lines.Count);
            Assert.True(lyrics.Lines[2].StartsStanza);
            Assert.NotNull(lyrics.Note);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void A_text_file_with_lrc_times_is_still_timed()
    {
        string path = Path.Combine(Path.GetTempPath(), $"gc-{Guid.NewGuid():N}.txt");
        File.WriteAllText(path, "[00:01.00]Primera línea\n[00:03.00]Segunda línea\n");
        try
        {
            Assert.True(Lyrics.Load(path).IsTimed);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Description_lines_timed_by_alignment_keep_chords_over_words()
    {
        string[] described = ["uno dos tres cuatro", "cinco seis siete ocho"];
        var captions = Captions(7, 0.5, "uno dos tres cuatro", "cinco seis siete ocho");
        var lyrics = LyricsAligner.Align(described, captions)!.Lyrics;

        var sheet = LyricsSheetBuilder.Build(Song(), lyrics);

        Assert.True(sheet.IsTimed);
        var first = sheet.Rows.First(r => r.Label is null);
        Assert.Contains(first.Chords, c => c.Name == "D" && c.Column > 0);   // D starts at 8 s, on "tres"
    }
}
