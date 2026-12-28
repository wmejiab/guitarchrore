using GuitarChords.Audio;
using GuitarChords.Core;

namespace GuitarChords.Audio.Tests;

public class DescriptionLyricsSourceTests
{
    private static TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);

    private static readonly string[] Described =
        ["uno dos tres cuatro", "cinco seis siete ocho", "", "nueve diez once doce"];

    private static Lyrics Captions(params string[] phrases)
    {
        var lines = new List<LyricLine>();
        double t = 5;
        foreach (var phrase in phrases)
        {
            var words = phrase.Split(' ');
            lines.Add(LyricLine.FromWords(words.Select((w, i) => (S(t + i * 0.5), (i == 0 ? "" : " ") + w)), S(t + 2))!);
            t += 3;
        }
        return new Lyrics(lines);
    }

    [Fact]
    public void Reads_the_description_from_yt_dlp_metadata()
    {
        const string json = """{"title":"T","language":null,"description":"line one\nline two","subtitles":{},"automatic_captions":{}}""";
        Assert.Equal("line one\nline two", YtDlpAudioSource.ParseCaptionInfo(json).Description);
    }

    [Fact]
    public void Description_lyrics_are_timed_with_matching_automatic_captions()
    {
        var captions = Captions("uno dos tres cuatro", "cinco seis siete ocho", "nueve diez once doce");

        var lyrics = YtDlpAudioSource.FromDescription(Described, captions, new CaptionTrack("es-orig", true));

        Assert.True(lyrics.IsTimed);
        Assert.Null(lyrics.Note);
        Assert.Contains("video description", lyrics.Origin);
        Assert.Contains("es-orig", lyrics.Origin);
        Assert.Equal(S(5), lyrics.Lines[0].Start);
        Assert.True(lyrics.Lines[2].StartsStanza);
    }

    [Fact]
    public void Without_automatic_captions_the_lyrics_are_kept_without_times_and_the_note_says_why()
    {
        var lyrics = YtDlpAudioSource.FromDescription(Described, null, null);

        Assert.False(lyrics.IsTimed);
        Assert.Equal(3, lyrics.Lines.Count);
        Assert.Equal(YtDlpAudioSource.DescriptionOrigin, lyrics.Origin);
        Assert.Contains("no automatic captions", lyrics.Note);
        Assert.Contains("could not be placed", lyrics.Note);
    }

    [Fact]
    public void When_the_captions_could_not_be_downloaded_the_note_says_so()
    {
        var lyrics = YtDlpAudioSource.FromDescription(Described, null, null, captionsFailed: true);
        Assert.False(lyrics.IsTimed);
        Assert.Contains("could not be downloaded", lyrics.Note);
    }

    [Fact]
    public void Description_that_does_not_match_what_is_heard_is_kept_without_times()
    {
        var captions = Captions("walking along the shore", "with the sand between", "the sun is hiding slowly");

        var lyrics = YtDlpAudioSource.FromDescription(Described, captions, new CaptionTrack("en-orig", true));

        Assert.False(lyrics.IsTimed);
        Assert.Contains("do not match", lyrics.Note);
    }

    [Fact]
    public void Partly_matched_lyrics_say_how_many_lines_are_estimated()
    {
        var captions = Captions("uno dos tres cuatro", "nueve diez once doce");

        var lyrics = YtDlpAudioSource.FromDescription(Described, captions, new CaptionTrack("es", true));

        Assert.True(lyrics.IsTimed);
        Assert.StartsWith("1 of 3 lines", lyrics.Note);
    }
}
