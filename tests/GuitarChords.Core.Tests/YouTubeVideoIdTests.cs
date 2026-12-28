using GuitarChords.Core;

namespace GuitarChords.Core.Tests;

public class YouTubeVideoIdTests
{
    [Theory]
    [InlineData("dQw4w9WgXcQ")]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXcQ&list=PL123&index=2&t=42s")]
    [InlineData("https://www.youtube.com/watch?feature=share&v=dQw4w9WgXcQ")]
    [InlineData("youtube.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("https://m.youtube.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("https://music.youtube.com/watch?v=dQw4w9WgXcQ&si=abc")]
    [InlineData("https://youtu.be/dQw4w9WgXcQ")]
    [InlineData("https://youtu.be/dQw4w9WgXcQ?si=xyz&t=10")]
    [InlineData("https://www.youtube.com/shorts/dQw4w9WgXcQ")]
    [InlineData("https://www.youtube.com/embed/dQw4w9WgXcQ?start=5")]
    [InlineData("https://www.youtube.com/live/dQw4w9WgXcQ")]
    [InlineData("https://www.youtube-nocookie.com/embed/dQw4w9WgXcQ")]
    [InlineData("  https://youtu.be/dQw4w9WgXcQ  ")]
    public void Extracts_the_id_from_common_links(string input)
    {
        Assert.True(YouTubeVideoId.TryParse(input, out var id));
        Assert.Equal("dQw4w9WgXcQ", id.Value);
        Assert.Equal("https://www.youtube.com/watch?v=dQw4w9WgXcQ", id.WatchUrl);
    }

    [Theory]
    [InlineData("")]
    [InlineData("song.mp3")]
    [InlineData("dQw4w9WgXc")]
    [InlineData("dQw4w9WgXcQQ")]
    [InlineData("https://www.youtube.com/watch?v=short")]
    [InlineData("https://www.youtube.com/playlist?list=PL123")]
    [InlineData("https://www.youtube.com/@channel")]
    [InlineData("https://vimeo.com/dQw4w9WgXcQ")]
    [InlineData("https://evil.example/watch?v=dQw4w9WgXcQ")]
    [InlineData("ftp://youtube.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("--exec=calc")]
    public void Rejects_invalid_links(string input) =>
        Assert.False(YouTubeVideoId.TryParse(input, out _));

    [Theory]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXcQ\nRick Astley - Never Gonna Give You Up")]
    [InlineData("<a href=\"https://www.youtube.com/watch?v=dQw4w9WgXcQ&amp;t=10s\">video</a>")]
    [InlineData("Mira esto: youtu.be/dQw4w9WgXcQ, está bueno")]
    [InlineData("  https://m.youtube.com/shorts/dQw4w9WgXcQ  ")]
    [InlineData("dQw4w9WgXcQ")]
    public void Finds_a_link_inside_dropped_text(string text)
    {
        Assert.True(YouTubeVideoId.TryFind(text, out var id));
        Assert.Equal("dQw4w9WgXcQ", id.Value);
    }

    [Theory]
    [InlineData("")]
    [InlineData("just some words dQw4w9WgXcQ here")]
    [InlineData("https://notyoutube.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("https://youtube.com.evil.example/watch?v=dQw4w9WgXcQ")]
    [InlineData("https://www.youtube.com/@channel")]
    public void Finds_nothing_without_a_video_link(string text) =>
        Assert.False(YouTubeVideoId.TryFind(text, out _));
}
