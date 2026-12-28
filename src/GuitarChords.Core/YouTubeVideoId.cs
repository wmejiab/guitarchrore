using System.Text.RegularExpressions;

namespace GuitarChords.Core;

/// <summary>An 11-character YouTube video id, extracted from the usual link formats.</summary>
public readonly partial record struct YouTubeVideoId
{
    private YouTubeVideoId(string value) => Value = value;

    public string Value { get; }

    /// <summary>Canonical watch URL: never carries playlist or other parameters.</summary>
    public string WatchUrl => $"https://www.youtube.com/watch?v={Value}";

    public override string ToString() => Value;

    /// <summary>
    /// Accepts a bare id or links such as youtube.com/watch?v=, youtu.be/, /shorts/, /embed/, /live/,
    /// /v/, m.youtube.com, music.youtube.com and youtube-nocookie.com.
    /// </summary>
    public static bool TryParse(string? input, out YouTubeVideoId id)
    {
        id = default;
        if (string.IsNullOrWhiteSpace(input)) return false;
        var text = input.Trim();

        if (IdPattern().IsMatch(text))
        {
            id = new YouTubeVideoId(text);
            return true;
        }

        if (!text.Contains("://")) text = "https://" + text;
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
        {
            return false;
        }

        string host = uri.Host.ToLowerInvariant();
        if (host.StartsWith("www.")) host = host[4..];
        var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);

        string? candidate = null;
        if (host == "youtu.be")
        {
            candidate = segments.FirstOrDefault();
        }
        else if (host is "youtube.com" or "m.youtube.com" or "music.youtube.com" or "youtube-nocookie.com")
        {
            if (segments is ["watch"])
                candidate = QueryValue(uri.Query, "v");
            else if (segments is ["shorts" or "embed" or "live" or "v", var value, ..])
                candidate = value;
        }

        if (candidate is null || !IdPattern().IsMatch(candidate)) return false;
        id = new YouTubeVideoId(candidate);
        return true;
    }

    /// <summary>
    /// Finds the first YouTube video link inside free text, such as what a browser gives when a link,
    /// a thumbnail or the address bar is dragged (plain text, "url\ntitle" or HTML with href="...").
    /// A bare id is accepted only when it is the whole text.
    /// </summary>
    public static bool TryFind(string? text, out YouTubeVideoId id)
    {
        id = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        if (TryParse(text.Trim(), out id)) return true;

        foreach (Match m in LinkPattern().Matches(text))
        {
            string link = System.Net.WebUtility.HtmlDecode(m.Value).TrimEnd('.', ',', ')', ';');
            if (TryParse(link, out id)) return true;
        }
        return false;
    }

    private static string? QueryValue(string query, string name)
    {
        foreach (var pair in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = pair.IndexOf('=');
            if (eq > 0 && pair[..eq] == name) return Uri.UnescapeDataString(pair[(eq + 1)..]);
        }
        return null;
    }

    [GeneratedRegex(@"(?<![\w.-])(?:https?://)?(?:[a-z]+\.)?(?:youtube(?:-nocookie)?\.com|youtu\.be)/[^\s""'<>]+",
        RegexOptions.IgnoreCase)]
    private static partial Regex LinkPattern();

    [GeneratedRegex("^[A-Za-z0-9_-]{11}$")]
    private static partial Regex IdPattern();
}
