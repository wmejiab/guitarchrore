using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GuitarChords.Core;

/// <summary>A word of a lyric line: when it is sung and where it sits in <see cref="LyricLine.Text"/>.</summary>
public sealed record LyricWord(TimeSpan Start, int Column, int Length);

/// <summary>
/// One line of lyrics. <see cref="Words"/> is empty when only the line times are known; chord positions
/// inside the line are then interpolated.
/// </summary>
public sealed record LyricLine(TimeSpan Start, TimeSpan End, string Text)
{
    public IReadOnlyList<LyricWord> Words { get; init; } = [];

    /// <summary>The text had a blank line before this one (used when the lyrics have no times).</summary>
    public bool StartsStanza { get; init; }

    /// <summary>
    /// Builds a line from timed pieces of text. A space separates two pieces when either side had one,
    /// so word pieces (" word") get spaces and syllable pieces ("won", "der") are joined.
    /// </summary>
    public static LyricLine? FromWords(IEnumerable<(TimeSpan Start, string Text)> pieces, TimeSpan end)
    {
        var text = new StringBuilder();
        var words = new List<LyricWord>();
        bool trailingSpace = false;
        foreach (var (start, raw) in pieces)
        {
            string piece = Lyrics.Clean(raw, keepEdges: true);
            string word = piece.Trim();
            if (word.Length == 0)
            {
                trailingSpace |= raw.Length > 0;
                continue;
            }

            if (text.Length > 0 && (trailingSpace || char.IsWhiteSpace(piece[0]))) text.Append(' ');
            words.Add(new LyricWord(start, text.Length, word.Length));
            text.Append(word);
            trailingSpace = raw.Length > 0 && char.IsWhiteSpace(raw[^1]);
        }
        if (words.Count == 0) return null;
        return new LyricLine(words[0].Start, end < words[0].Start ? words[0].Start : end, text.ToString())
        {
            Words = words,
        };
    }
}

/// <summary>
/// Lyrics read from LRC, SubRip (.srt), WebVTT (.vtt) or YouTube json3 captions (timed), or plain text
/// without times (<see cref="IsTimed"/> false: chords cannot be placed over the words).
/// </summary>
public sealed record Lyrics(IReadOnlyList<LyricLine> Lines)
{
    /// <summary>Where the lyrics came from, for the sheet header (e.g. "YouTube subtitles (en)").</summary>
    public string? Origin { get; init; }

    /// <summary>Something the reader should know about these lyrics (e.g. why chords could not be placed).</summary>
    public string? Note { get; init; }

    /// <summary>False for plain text: the lines have no times, so chords cannot be placed over them.</summary>
    public bool IsTimed { get; init; } = true;

    private static readonly TimeSpan LastLineLength = TimeSpan.FromSeconds(4);

    /// <summary>Lyrics without times. Empty strings in <paramref name="lines"/> mark stanza breaks.</summary>
    public static Lyrics Untimed(IEnumerable<string> lines, string? origin = null, string? note = null)
    {
        var result = new List<LyricLine>();
        bool stanza = false;
        foreach (var raw in lines)
        {
            string line = Clean(raw);
            if (line.Length == 0)
            {
                stanza = result.Count > 0;
                continue;
            }
            result.Add(new LyricLine(TimeSpan.Zero, TimeSpan.Zero, line) { StartsStanza = stanza });
            stanza = false;
        }
        return new Lyrics(result) { Origin = origin, Note = note, IsTimed = false };
    }

    public static Lyrics Load(string path)
    {
        if (!File.Exists(path)) throw new FileNotFoundException("Lyrics file not found.", path);
        string text = File.ReadAllText(path);
        string ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext == ".txt" && !LrcTime.IsMatch(text) && !text.Contains("-->"))
        {
            var plain = Untimed(text.Replace("\r\n", "\n").Split('\n'), Path.GetFileName(path),
                "The lyrics file has no times, so the chords could not be placed over the words.");
            if (plain.Lines.Count == 0) throw new InvalidDataException($"'{Path.GetFileName(path)}' is empty.");
            return plain;
        }
        var lyrics = ext switch
        {
            ".lrc" => ParseLrc(text),
            ".srt" or ".vtt" => ParseSubtitles(text),
            ".json3" or ".json" => ParseYouTubeJson3(text),
            _ => text.TrimStart().StartsWith('{') ? ParseYouTubeJson3(text)
                : text.Contains("-->") ? ParseSubtitles(text)
                : ParseLrc(text),
        };
        if (lyrics.Lines.Count == 0)
            throw new InvalidDataException($"No timed lyric lines found in '{Path.GetFileName(path)}'. " +
                                           "Use an .lrc file with [mm:ss.xx] times, or an .srt / .vtt subtitle file.");
        return lyrics with { Origin = Path.GetFileName(path) };
    }

    // ---- LRC ------------------------------------------------------------------------------------

    private static readonly Regex LrcTime = new(@"\[(\d{1,3}):(\d{1,2}(?:[.:]\d{1,3})?)\]", RegexOptions.Compiled);
    private static readonly Regex LrcWordTime = new(@"<(\d{1,3}):(\d{1,2}(?:[.:]\d{1,3})?)>", RegexOptions.Compiled);
    private static readonly Regex LrcOffset = new(@"^\[offset:\s*([+-]?\d+)\s*\]", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>
    /// Parses LRC: "[mm:ss.xx]text", several time tags per line allowed, metadata tags ignored,
    /// [offset:±ms] applied, and enhanced word times "&lt;mm:ss.xx&gt;word" used when present.
    /// </summary>
    public static Lyrics ParseLrc(string text)
    {
        var offset = TimeSpan.Zero;
        var entries = new List<(TimeSpan Start, string Body)>();
        foreach (var rawLine in text.Split('\n'))
        {
            string line = rawLine.Trim().TrimStart('\uFEFF');
            if (LrcOffset.Match(line) is { Success: true } om)
            {
                // A positive offset means the lyrics should appear earlier.
                offset = -TimeSpan.FromMilliseconds(int.Parse(om.Groups[1].Value, CultureInfo.InvariantCulture));
                continue;
            }

            var times = new List<TimeSpan>();
            int pos = 0;
            Match m;
            while ((m = LrcTime.Match(line, pos)).Success && m.Index == pos)
            {
                times.Add(LrcTimeSpan(m));
                pos = m.Index + m.Length;
            }
            if (times.Count == 0) continue;
            string body = line[pos..];
            foreach (var t in times) entries.Add((t, body));
        }

        entries.Sort((a, b) => a.Start.CompareTo(b.Start));
        var lines = new List<LyricLine>();
        for (int i = 0; i < entries.Count; i++)
        {
            var start = entries[i].Start + offset;
            var end = i + 1 < entries.Count ? entries[i + 1].Start + offset : start + LastLineLength;
            if (start < TimeSpan.Zero) start = TimeSpan.Zero;
            var line = LrcLine(entries[i].Body, start, end);
            if (line is not null) lines.Add(line);
        }
        return new Lyrics(lines);

        LyricLine? LrcLine(string body, TimeSpan start, TimeSpan end)
        {
            var wordTags = LrcWordTime.Matches(body);
            if (wordTags.Count == 0)
            {
                string clean = Clean(body);
                return clean.Length == 0 ? null : new LyricLine(start, end, clean);
            }

            var pieces = new List<(TimeSpan, string)>();
            string before = body[..wordTags[0].Index];
            if (before.Trim().Length > 0) pieces.Add((start, before));
            for (int w = 0; w < wordTags.Count; w++)
            {
                int from = wordTags[w].Index + wordTags[w].Length;
                int to = w + 1 < wordTags.Count ? wordTags[w + 1].Index : body.Length;
                pieces.Add((LrcTimeSpan(wordTags[w]) + offset, body[from..to]));
            }
            var built = LyricLine.FromWords(pieces, end);
            return built is null ? null : built with { Start = start < built.Start ? start : built.Start };
        }
    }

    private static TimeSpan LrcTimeSpan(Match m)
    {
        int minutes = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        double seconds = double.Parse(m.Groups[2].Value.Replace(':', '.'), CultureInfo.InvariantCulture);
        return TimeSpan.FromMinutes(minutes) + TimeSpan.FromSeconds(seconds);
    }

    // ---- SubRip / WebVTT -------------------------------------------------------------------------

    private static readonly Regex CueTiming = new(
        @"^\s*((?:\d+:)?\d{1,2}:\d{2}[.,]\d{1,3})\s*-->\s*((?:\d+:)?\d{1,2}:\d{2}[.,]\d{1,3})",
        RegexOptions.Compiled);
    private static readonly Regex CueTag = new(@"<[^>]*>", RegexOptions.Compiled);
    private static readonly Regex CueWordTime = new(@"<((?:\d+:)?\d{1,2}:\d{2}[.,]\d{1,3})>", RegexOptions.Compiled);

    /// <summary>Parses SubRip (.srt) or WebVTT (.vtt) cues; inline word times (&lt;00:00:01.234&gt;) are used.</summary>
    public static Lyrics ParseSubtitles(string text)
    {
        var lines = new List<LyricLine>();
        var blocks = Regex.Split(text.Replace("\r\n", "\n").Replace('\r', '\n'), @"\n\s*\n");
        foreach (var block in blocks)
        {
            var rows = block.Split('\n');
            int timing = Array.FindIndex(rows, r => CueTiming.IsMatch(r));
            if (timing < 0) continue;

            var m = CueTiming.Match(rows[timing]);
            var start = CueTime(m.Groups[1].Value);
            var end = CueTime(m.Groups[2].Value);
            var textRows = rows.Skip(timing + 1).Where(r => r.Trim().Length > 0).ToList();
            if (textRows.Count == 0) continue;

            // YouTube-style rolling captions repeat the previous row above the new one: keep new rows only.
            var fresh = textRows.Where(r => lines.Count == 0 || Clean(CueTag.Replace(r, "")) != lines[^1].Text).ToList();
            if (fresh.Count == 0) continue;

            var timedRow = fresh.FirstOrDefault(r => CueWordTime.IsMatch(r));
            if (timedRow is not null && fresh.Count == 1)
            {
                var pieces = new List<(TimeSpan, string)>();
                var tags = CueWordTime.Matches(timedRow);
                string first = CueTag.Replace(timedRow[..tags[0].Index], "");
                if (first.Trim().Length > 0) pieces.Add((start, first));
                for (int w = 0; w < tags.Count; w++)
                {
                    int from = tags[w].Index + tags[w].Length;
                    int to = w + 1 < tags.Count ? tags[w + 1].Index : timedRow.Length;
                    pieces.Add((CueTime(tags[w].Groups[1].Value), CueTag.Replace(timedRow[from..to], "")));
                }
                if (LyricLine.FromWords(pieces, end) is { } line) lines.Add(line with { Start = start });
                continue;
            }

            AddSplitRows(lines, fresh.Select(r => Clean(CueTag.Replace(r, ""))).ToList(), start, end);
        }

        lines.Sort((a, b) => a.Start.CompareTo(b.Start));
        return new Lyrics(ClipEnds(lines));
    }

    private static TimeSpan CueTime(string value)
    {
        var parts = value.Replace(',', '.').Split(':');
        double seconds = double.Parse(parts[^1], CultureInfo.InvariantCulture);
        int minutes = int.Parse(parts[^2], CultureInfo.InvariantCulture);
        int hours = parts.Length > 2 ? int.Parse(parts[0], CultureInfo.InvariantCulture) : 0;
        return new TimeSpan(hours, minutes, 0) + TimeSpan.FromSeconds(seconds);
    }

    // ---- YouTube json3 ---------------------------------------------------------------------------

    /// <summary>
    /// Parses YouTube's json3 caption format. Uploaded subtitles give one event per caption (line times);
    /// automatic captions give word offsets (tOffsetMs), which are kept.
    /// </summary>
    public static Lyrics ParseYouTubeJson3(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var lines = new List<LyricLine>();
        if (!doc.RootElement.TryGetProperty("events", out var events) || events.ValueKind != JsonValueKind.Array)
            return new Lyrics(lines);

        foreach (var ev in events.EnumerateArray())
        {
            if (ev.TryGetProperty("aAppend", out _)) continue;
            if (!ev.TryGetProperty("segs", out var segs) || segs.ValueKind != JsonValueKind.Array) continue;

            var start = TimeSpan.FromMilliseconds(Number(ev, "tStartMs"));
            var end = start + TimeSpan.FromMilliseconds(Number(ev, "dDurationMs"));
            var pieces = new List<(TimeSpan Start, string Text)>();
            foreach (var seg in segs.EnumerateArray())
            {
                string piece = seg.TryGetProperty("utf8", out var u) ? u.GetString() ?? "" : "";
                pieces.Add((start + TimeSpan.FromMilliseconds(Number(seg, "tOffsetMs")), piece));
            }

            bool wordTimed = pieces.Count > 1 && segs.EnumerateArray().Any(s => s.TryGetProperty("tOffsetMs", out _));
            if (wordTimed)
            {
                if (LyricLine.FromWords(pieces.Where(p => p.Text != "\n"), end) is { } line) lines.Add(line);
            }
            else
            {
                string all = string.Concat(pieces.Select(p => p.Text));
                AddSplitRows(lines, all.Split('\n').Select(r => Clean(r)).ToList(), start, end);
            }
        }

        lines.Sort((a, b) => a.Start.CompareTo(b.Start));
        return new Lyrics(ClipEnds(lines));
    }

    private static double Number(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : 0;

    // ---- shared helpers --------------------------------------------------------------------------

    /// <summary>Adds the rows of one caption as separate lines, splitting its time by text length.</summary>
    private static void AddSplitRows(List<LyricLine> lines, List<string> rows, TimeSpan start, TimeSpan end)
    {
        rows = rows.Where(r => r.Length > 0).ToList();
        if (rows.Count == 0) return;
        double total = rows.Sum(r => r.Length);
        var t = start;
        foreach (var row in rows)
        {
            var next = t + (end - start) * (row.Length / total);
            lines.Add(new LyricLine(t, next, row));
            t = next;
        }
    }

    /// <summary>A line ends no later than the next one starts (automatic captions overlap).</summary>
    private static List<LyricLine> ClipEnds(List<LyricLine> lines)
    {
        for (int i = 0; i + 1 < lines.Count; i++)
            if (lines[i].End > lines[i + 1].Start)
                lines[i] = lines[i] with { End = lines[i + 1].Start > lines[i].Start ? lines[i + 1].Start : lines[i].Start };
        return lines;
    }

    private static readonly Regex Annotation = new(@"\[[^\]]*\]|\([^)]*(?:music|música|musica|instrumental|applause|aplausos)[^)]*\)|[♪♫♬]",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex Spaces = new(@"\s+", RegexOptions.Compiled);

    /// <summary>Removes caption annotations such as [Music] and ♪, decodes entities and collapses spaces.</summary>
    internal static string Clean(string text, bool keepEdges = false)
    {
        string s = System.Net.WebUtility.HtmlDecode(text);
        s = Annotation.Replace(s, " ");
        if (keepEdges)
        {
            bool lead = s.Length > 0 && char.IsWhiteSpace(s[0]);
            string core = Spaces.Replace(s, " ").Trim();
            return core.Length == 0 ? "" : (lead ? " " : "") + core;
        }
        return Spaces.Replace(s, " ").Trim();
    }
}

/// <summary>A caption track offered by YouTube.</summary>
public sealed record CaptionTrack(string Language, bool IsAutomatic);

/// <summary>
/// Picks the caption track that most likely holds the sung lyrics: uploaded subtitles in the spoken
/// language first, then YouTube's automatic captions in that language. Translations are never chosen.
/// </summary>
public static class CaptionTrackSelector
{
    public static CaptionTrack? Select(
        string? videoLanguage, IReadOnlyCollection<string> uploaded, IReadOnlyCollection<string> automatic,
        string? preferredLanguage = null)
    {
        var manual = uploaded.Where(k => !k.Equals("live_chat", StringComparison.OrdinalIgnoreCase)).ToList();
        var auto = automatic.ToList();
        string? original = auto.FirstOrDefault(k => k.EndsWith("-orig", StringComparison.OrdinalIgnoreCase));

        string? spoken = preferredLanguage
                         ?? NullIfEmpty(videoLanguage)
                         ?? (original is null ? null : original[..^"-orig".Length]);

        if (spoken is null)
        {
            if (manual.Count == 1) return new CaptionTrack(manual[0], false);
            return original is null ? null : new CaptionTrack(original, true);
        }

        string? exact = manual.FirstOrDefault(k => k.Equals(spoken, StringComparison.OrdinalIgnoreCase));
        string? sameBase = manual.FirstOrDefault(k => Base(k) == Base(spoken));
        if ((exact ?? sameBase) is { } m) return new CaptionTrack(m, false);

        string? autoOriginal = auto.FirstOrDefault(k => k.Equals(Base(spoken) + "-orig", StringComparison.OrdinalIgnoreCase))
                               ?? auto.FirstOrDefault(k => k.EndsWith("-orig", StringComparison.OrdinalIgnoreCase) &&
                                                           Base(k) == Base(spoken));
        if (autoOriginal is not null) return new CaptionTrack(autoOriginal, true);

        // Without an "-orig" marker the plain code is the original only when nothing marks a different one,
        // or when the user asked for that language explicitly.
        if (original is null || preferredLanguage is not null)
        {
            string? plain = auto.FirstOrDefault(k => k.Equals(spoken, StringComparison.OrdinalIgnoreCase))
                            ?? auto.FirstOrDefault(k => k.Equals(Base(spoken), StringComparison.OrdinalIgnoreCase));
            if (plain is not null) return new CaptionTrack(plain, true);
        }
        return null;
    }

    private static string Base(string code) => code.Split('-')[0].ToLowerInvariant();
    private static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;
}
