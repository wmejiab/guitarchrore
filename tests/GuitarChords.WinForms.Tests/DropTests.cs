using System.Text;
using GuitarChords.WinForms;

namespace GuitarChords.WinForms.Tests;

public class DropTests
{
    private static DataObject Data(string format, object value)
    {
        var data = new DataObject();
        data.SetData(format, value);
        return data;
    }

    private static MemoryStream Unicode(string text) => new(Encoding.Unicode.GetBytes(text + "\0"));

    [Fact]
    public void Link_dragged_from_chrome_or_edge()
    {
        var content = MainForm.ReadDrop(Data("UniformResourceLocatorW",
            Unicode("https://www.youtube.com/watch?v=dQw4w9WgXcQ&list=RDdQw4w9WgXcQ")));

        Assert.Equal("dQw4w9WgXcQ", content.Link?.Value);
        Assert.Null(content.AudioFile);
    }

    [Fact]
    public void Link_dragged_from_firefox()
    {
        var content = MainForm.ReadDrop(Data("text/x-moz-url",
            Unicode("https://youtu.be/dQw4w9WgXcQ\nRick Astley - Never Gonna Give You Up")));
        Assert.Equal("dQw4w9WgXcQ", content.Link?.Value);
    }

    [Fact]
    public void Link_as_plain_text_or_html()
    {
        Assert.Equal("dQw4w9WgXcQ", MainForm.ReadDrop(Data(DataFormats.UnicodeText, "https://m.youtube.com/watch?v=dQw4w9WgXcQ")).Link?.Value);
        Assert.Equal("dQw4w9WgXcQ", MainForm.ReadDrop(Data(DataFormats.Html,
            "<html><body><a href=\"https://www.youtube.com/watch?v=dQw4w9WgXcQ\"><img src=\"x.jpg\"></a></body></html>")).Link?.Value);
    }

    [Fact]
    public void Other_web_links_are_refused_with_a_reason()
    {
        var content = MainForm.ReadDrop(Data(DataFormats.UnicodeText, "https://vimeo.com/123456"));
        Assert.False(content.IsUsable);
        Assert.Contains("YouTube", content.Problem);
    }

    [Fact]
    public void Audio_and_lyrics_files_from_explorer()
    {
        var content = MainForm.ReadDrop(Data(DataFormats.FileDrop,
            new[] { @"C:\music\song.lrc", @"C:\music\Song.MP3", @"C:\music\other.wav" }));

        Assert.Equal(@"C:\music\Song.MP3", content.AudioFile);
        Assert.Equal(@"C:\music\song.lrc", content.LyricsFile);
    }

    [Fact]
    public void Internet_shortcut_file_with_a_youtube_link()
    {
        string path = Path.Combine(Path.GetTempPath(), $"video-{Guid.NewGuid():N}.url");
        File.WriteAllText(path, "[InternetShortcut]\r\nURL=https://www.youtube.com/watch?v=dQw4w9WgXcQ\r\n");
        try
        {
            Assert.Equal("dQw4w9WgXcQ", MainForm.ReadDrop(Data(DataFormats.FileDrop, new[] { path })).Link?.Value);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Unsupported_files_are_refused_with_a_reason()
    {
        var content = MainForm.ReadDrop(Data(DataFormats.FileDrop, new[] { @"C:\docs\report.pdf" }));
        Assert.False(content.IsUsable);
        Assert.Contains("report.pdf", content.Problem);
    }
}
