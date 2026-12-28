using GuitarChords.Core;

namespace GuitarChords.Audio.Tests;

public class YtDlpAudioSourceTests
{
    [Theory]
    [InlineData("ERROR: [youtube] abc: Private video. Sign in if you've been granted access", "private")]
    [InlineData("ERROR: [youtube] abc: Sign in to confirm your age. This video may be inappropriate", "age-restricted")]
    [InlineData("ERROR: [youtube] abc: Video unavailable", "unavailable")]
    [InlineData("ERROR: [youtube] abc: This live event will begin in 3 hours.", "not started")]
    [InlineData("ERROR: [youtube] abc: Join this channel to get access to members-only content", "members")]
    [InlineData("ERROR: [youtube] abc: Sign in to confirm you're not a bot", "bot")]
    [InlineData("WARNING: x\nERROR: something new", "something new")]
    public void Explains_yt_dlp_errors(string stderr, string expected) =>
        Assert.Contains(expected, YtDlpAudioSource.Explain(stderr), StringComparison.OrdinalIgnoreCase);

    [Fact]
    public void Reads_caption_tracks_from_yt_dlp_info()
    {
        const string json = """
            {"title":"Some song","language":"es",
             "subtitles":{"es-419":[{"ext":"json3"}],"live_chat":[]},
             "automatic_captions":{"es-orig":[{"ext":"json3"}],"en-es":[{"ext":"json3"}]}}
            """;

        var info = YtDlpAudioSource.ParseCaptionInfo(json);

        Assert.Equal("Some song", info.Title);
        Assert.Equal("es", info.Language);
        Assert.Equal(["es-419", "live_chat"], info.Uploaded);
        Assert.Equal(["es-orig", "en-es"], info.Automatic);
    }

    [Fact]
    public void Caption_info_without_tracks_is_empty()
    {
        var info = YtDlpAudioSource.ParseCaptionInfo("""{"title":"x","language":null}""");
        Assert.Null(info.Language);
        Assert.Empty(info.Uploaded);
        Assert.Empty(info.Automatic);
    }

    [Fact]
    public void Unknown_language_note_lists_the_subtitle_languages()
    {
        var info = new YtDlpAudioSource.CaptionInfo("x", null,
            ["en-nP7-2PuUl7o", "en-US-njLgzgtehjs", "ja", "es", "es-ES-7eCR4kqQbL4"], ["en", "es"]);

        string note = YtDlpAudioSource.CaptionsMissingNote(info, null);

        Assert.Contains("does not say which language", note);
        Assert.Contains("en, ja, es", note);
        Assert.Contains("--lyrics-lang", note);
    }

    [Fact]
    public async Task Missing_yt_dlp_gives_a_clear_error()
    {
        Assert.True(YouTubeVideoId.TryParse("dQw4w9WgXcQ", out var id));
        var source = new YtDlpAudioSource(id, ytDlpPath: "yt-dlp-does-not-exist");

        var ex = await Assert.ThrowsAsync<YouTubeDownloadException>(
            () => source.LoadAsync(TestContext.Current.CancellationToken));
        Assert.Contains("Install yt-dlp", ex.Message);
    }

    [Fact]
    public async Task Temporary_folder_is_deleted_even_on_error()
    {
        Assert.True(YouTubeVideoId.TryParse("dQw4w9WgXcQ", out var id));
        var before = Directory.GetDirectories(Path.GetTempPath(), "guitarchords-*").ToHashSet();

        await Assert.ThrowsAsync<YouTubeDownloadException>(
            () => new YtDlpAudioSource(id, ytDlpPath: "yt-dlp-does-not-exist")
                .LoadAsync(TestContext.Current.CancellationToken));

        var after = Directory.GetDirectories(Path.GetTempPath(), "guitarchords-*");
        Assert.All(after, d => Assert.Contains(d, before));
    }
}
