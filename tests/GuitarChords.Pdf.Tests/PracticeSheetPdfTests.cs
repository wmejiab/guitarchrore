using GuitarChords.Core;
using GuitarChords.Pdf;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace GuitarChords.Pdf.Tests;

public class PracticeSheetPdfTests
{
    private static TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);

    // Ab, Bbm, Db, Ab repeated for a minute (capo 1 → G, Am, C).
    private static SongAnalysis Song(double seconds = 64)
    {
        Chord[] cycle = [Chord.Major(8), Chord.Minor(10), Chord.Major(1), Chord.Major(8)];
        var segments = Enumerable.Range(0, (int)(seconds / 4))
            .Select(i => new ChordSegment(S(i * 4), S(i * 4 + 4), cycle[i % 4], 0.9)).ToList();
        return new SongAnalysis(segments, 120, "Ab major", 0)
        {
            Beats = Enumerable.Range(0, (int)(seconds * 2)).Select(i => S(i * 0.5)).ToList(),
        };
    }

    private static Lyrics TimedLyrics(int lines) =>
        new(Enumerable.Range(0, lines).Select(i =>
            new LyricLine(S(i * 4), S(i * 4 + 3.5), $"Línea número {i + 1} de la canción, con acentos y eñes")
            {
                StartsStanza = i % 4 == 0,
            }).ToList());

    private static PdfDocument Open(byte[] bytes) => PdfReader.Open(new MemoryStream(bytes), PdfDocumentOpenMode.Import);

    [Fact]
    public void Makes_a_letter_pdf_with_lyrics_and_chords()
    {
        byte[] pdf = PracticeSheetPdf.Create("Mi canción [https://www.youtube.com/watch?v=abc]", Song(), TimedLyrics(16));

        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
        using var doc = Open(pdf);
        Assert.Equal("Mi canción", doc.Info.Title);
        Assert.True(doc.PageCount >= 1);
        Assert.Equal(612, doc.Pages[0].Width.Point, 0);
        Assert.Equal(792, doc.Pages[0].Height.Point, 0);
    }

    [Fact]
    public void A4_paper_is_supported()
    {
        using var doc = Open(PracticeSheetPdf.Create("Song", Song(), null, new PracticePdfOptions { Paper = PaperSize.A4 }));
        Assert.Equal(595, doc.Pages[0].Width.Point, 0);
        Assert.Equal(842, doc.Pages[0].Height.Point, 0);
    }

    [Fact]
    public void Long_songs_continue_on_more_pages()
    {
        using var shortDoc = Open(PracticeSheetPdf.Create("Song", Song(400), TimedLyrics(8)));
        using var longDoc = Open(PracticeSheetPdf.Create("Song", Song(400), TimedLyrics(100)));
        Assert.True(longDoc.PageCount > shortDoc.PageCount);
    }

    [Fact]
    public void Works_without_lyrics_with_untimed_lyrics_with_a_capo_and_without_chords()
    {
        Assert.NotEmpty(PracticeSheetPdf.Create(null, Song(), null));
        Assert.NotEmpty(PracticeSheetPdf.Create("Song", Song(), Lyrics.Untimed(["una línea", "", "otra línea"], "file.txt", "No times.")));
        Assert.NotEmpty(PracticeSheetPdf.Create("Song", Song(), TimedLyrics(8), new PracticePdfOptions { Capo = 1, EasyVersions = false }));
        Assert.NotEmpty(PracticeSheetPdf.Create("Song", new SongAnalysis([], null, null, 0), null));
    }

    [Fact]
    public void A_very_long_line_still_fits()
    {
        var lyrics = new Lyrics([new LyricLine(S(0), S(10), string.Join(" ", Enumerable.Repeat("palabra", 40)))]);
        Assert.NotEmpty(PracticeSheetPdf.Create("Song", Song(), lyrics));
    }

    [Theory]
    [InlineData("Song [https://www.youtube.com/watch?v=x]", "Song", "https://www.youtube.com/watch?v=x")]
    [InlineData("song.mp3", "song.mp3", null)]
    [InlineData(null, "Canción", null)]
    public void Splits_the_title_and_the_link(string? title, string name, string? link) =>
        Assert.Equal((name, link), PracticeSheetPdf.SplitTitle(title));

    [Theory]
    [InlineData("Ab major", "Ab mayor")]
    [InlineData("F# minor", "F# menor")]
    [InlineData(null, "desconocida")]
    [InlineData("Outro", "Outro")]
    public void Translates_keys(string? text, string expected) => Assert.Equal(expected, SpanishText.Translate(text));

    [Fact]
    public void Translates_the_untimed_lyrics_note()
    {
        string note = "The lyrics come from the video description, which has no times, and the video has no automatic " +
                      "captions to give them times. The chords could not be placed over the words; they are listed after the lyrics.";
        Assert.StartsWith("la letra viene de la descripción del video", SpanishText.Translate(note));
        Assert.Equal("Final", SpanishText.Label("Outro"));
    }
}
