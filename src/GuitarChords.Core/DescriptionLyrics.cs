using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace GuitarChords.Core;

/// <summary>
/// Finds song lyrics written in a video description: the longest block of short text lines, skipping
/// links, hashtags, credits, social-media and promotion lines. Returns null when there is no such block.
/// </summary>
public static partial class DescriptionLyrics
{
    /// <summary>Fewest lyric lines a block needs to count as lyrics.</summary>
    public const int MinLines = 8;

    /// <summary>
    /// The lyric lines of the description, in order; an empty string marks a stanza break.
    /// Section labels such as "[Coro]" or "Verso 1:" become stanza breaks.
    /// </summary>
    public static IReadOnlyList<string>? Extract(string? description)
    {
        if (string.IsNullOrWhiteSpace(description)) return null;
        var rows = description.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n')
            .Select(r => System.Net.WebUtility.HtmlDecode(r).Trim())
            .ToList();

        // A "Lyrics:" / "Letra y acordes:" heading says where the lyrics start.
        int heading = rows.FindIndex(r => LyricsHeading().IsMatch(r));
        if (heading >= 0) rows = rows.Skip(heading + 1).ToList();

        // Chord lines written over the lyrics ("Am   G   C", "Lam  Sol  Do") are not sung: drop them
        // without breaking the block.
        rows = rows.Where(r => r.Length == 0 || !IsChordLine(r)).ToList();

        // The text lines with the number of blank rows before each. Some descriptions put blank rows
        // between every line (and change the spacing midway): the usual gap around each line is
        // subtracted, so only larger gaps break stanzas.
        var texts = new List<(string Row, int Blanks)>();
        int run = 0;
        foreach (var row in rows)
        {
            if (row.Length == 0) { run++; continue; }
            texts.Add((row, texts.Count == 0 ? 0 : run));
            run = 0;
        }
        if (texts.Count < MinLines) return null;
        int UsualGap(int i)
        {
            // The lower median of the gaps around the line, robust to a stanza break or a lone tight line.
            int from = Math.Max(1, i - 3), to = Math.Min(texts.Count - 1, i + 3);
            var near = Enumerable.Range(from, Math.Max(0, to - from + 1)).Select(j => texts[j].Blanks).Order().ToList();
            return near.Count == 0 ? 0 : near[(near.Count - 1) / 2];
        }

        List<string>? best = null;
        int bestCount = 0;
        var current = new List<string>();
        int count = 0;
        for (int i = 0; i <= texts.Count; i++)
        {
            var (row, rawBlanks) = i < texts.Count ? texts[i] : ("\u0000", 0);
            int blanks = i < texts.Count ? Math.Max(0, rawBlanks - UsualGap(i)) : 0;
            if (blanks > 2) Close();

            if (row == "\u0000" || IsJunk(row))
            {
                Close();
                continue;
            }

            bool label = SectionLabel().IsMatch(row) || SingerLabel().IsMatch(row);
            if ((label || blanks > 0) && current.Count > 0 && current[^1].Length > 0) current.Add("");
            if (label) continue;

            current.Add(CleanLine(row));
            count++;
        }

        if (best is null || bestCount < MinLines) return null;
        while (best.Count > 0 && best[^1].Length == 0) best.RemoveAt(best.Count - 1);
        double averageLength = best.Where(l => l.Length > 0).Average(l => l.Length);
        return averageLength is >= 6 and <= 70 ? best : null;

        void Close()
        {
            if (count > bestCount)
            {
                best = current;
                bestCount = count;
            }
            current = [];
            count = 0;
        }
    }

    private static string CleanLine(string row)
    {
        string s = Lyrics.Clean(row);
        // "Line (x2)" / "Line x2": the repeat mark is not sung.
        s = RepeatMark().Replace(s, "").Trim();
        return s;
    }

    /// <summary>A line made only of chord names (English or Do-Re-Mi), e.g. "Am  G/B  C7" or "Lam Sol Do".</summary>
    public static bool IsChordLine(string row)
    {
        var tokens = row.Split([' ', '\t', '|', '-', ','], StringSplitOptions.RemoveEmptyEntries)
            .Where(t => t != "x2" && t != "(x2)").ToList();
        // "Solo: C G Am", "Intro Am F C G": a section name followed by chords.
        if (tokens.Count > 1 && PassageWord().IsMatch(tokens[0])) tokens.RemoveAt(0);
        return tokens.Count > 0 && tokens.All(t => ChordToken().IsMatch(t));
    }

    [GeneratedRegex(@"^\(?([A-G]|Do|Re|Mi|Fa|Sol|La|Si|DO|RE|MI|FA|SOL|LA|SI)(#|b|♯|♭)?(m|min|maj|M|dim|aug|sus|add|º|°|\+)?\d{0,2}(sus\d|add\d{1,2}|maj\d|b\d|#\d)*(/([A-G]|Do|Re|Mi|Fa|Sol|La|Si)(#|b)?)?\)?$")]
    private static partial Regex ChordToken();

    [GeneratedRegex(@"^[\[(]?(intro|solo|outro|final|puente|interludio|instrumental|riff|bridge)[\])]?:?$", RegexOptions.IgnoreCase)]
    private static partial Regex PassageWord();

    /// <summary>Whether a description line is not lyrics (links, credits, promotion…).</summary>
    public static bool IsJunk(string row)
    {
        if (row.Length > 90) return true;
        if (Link().IsMatch(row)) return true;
        if (row.StartsWith('#') || row.StartsWith('@')) return true;
        if (row.Contains('©') || row.Contains('℗') || row.Contains('®') || row.Contains('™')) return true;
        if (CreditOrPromo().IsMatch(row)) return true;
        if (Credit().IsMatch(row)) return true;
        if (Separator().IsMatch(row)) return true;

        int letters = row.Count(char.IsLetter);
        return letters < Math.Max(2, row.Length / 3);
    }

    [GeneratedRegex(@"^[\W_]*(lyrics|letra|lyric|paroles|testo|letras)(\s*(y|and|e|et|&|\+|/)\s*(acordes|chords|cifras?|cifrado|accords|accordi))?\b[^\p{L}]*$", RegexOptions.IgnoreCase)]
    private static partial Regex LyricsHeading();

    [GeneratedRegex(@"^[\[(]?\s*(coro|estribillo|pre-?coro|puente|verso|estrofa|intro|outro|chorus|pre-?chorus|verse|bridge|hook|refr[aã]o|refrain|ponte|couplet|ritornello|strofa)\b[^\]\)]{0,25}[\])]?\s*:?\s*$",
        RegexOptions.IgnoreCase)]
    private static partial Regex SectionLabel();

    [GeneratedRegex(@"\s*[\[(]?\s*[x×]\s*\d\s*[\])]?\s*$|\s*[\[(]\s*\d\s*[x×]\s*[\])]\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex RepeatMark();

    [GeneratedRegex(@"https?://|www\.|\b[\w-]+\.(com|net|org|ly|be|io|me|co|tv|fm|to|lnk)\b(/|\s|$)", RegexOptions.IgnoreCase)]
    private static partial Regex Link();

    // Only words that do not appear in song lyrics ("escucha", "sígueme" or "tour" do).
    [GeneratedRegex(@"\b(subscribe|suscr[ií]bete|suscribete|s[ií]guenos|follow (us|me)|spotify|apple music|deezer|itunes|amazon music|instagram|facebook|twitter|tiktok|youtube|soundcloud|official (music |lyric )?video|video oficial|v[ií]deo oficial|videoclip oficial|provided to youtube|auto-generated|all rights|derechos reservados|copyright|booking|contrataciones|management|merch|vevo|out now|ya disponible|disponible en|link in bio|turn on notifications|activa la campana)\b",
        RegexOptions.IgnoreCase)]
    private static partial Regex CreditOrPromo();

    // "Director: Name", "Mix & Master: Name", "Prod. by X", "Música de Juan Pérez".
    [GeneratedRegex(@"^[^:]{2,40}:\s*\S|^(prod\.?|produced|producido|producida|directed|dirigido|written|escrit[oa]|composed|compuest[oa]|mixed|mezclado|mastered|masterizado|lyrics|letra|music|m[uú]sica|arreglos?)\s+(by|por|de)\s+(?-i:\p{Lu})",
        RegexOptions.IgnoreCase)]
    private static partial Regex Credit();

    // "Daddy Yankee:" / "[Luis Fonsi]" on a line of its own: who sings next.
    [GeneratedRegex(@"^(\[[^\]]{1,40}\]|[^:\s][^:]{0,40}:)$")]
    private static partial Regex SingerLabel();

    [GeneratedRegex(@"^[\s\-–—=_*~•·.|]+$")]
    private static partial Regex Separator();
}

/// <summary>How description lyrics were matched to the automatic captions.</summary>
public sealed record LyricsAlignment(Lyrics Lyrics, double MatchedFraction, int EstimatedLines, int TotalLines);

/// <summary>
/// Gives times to lyrics without times (e.g. from a video description) by matching their words to the
/// words of YouTube's automatic captions, which have times but often wrong words.
/// </summary>
public static class LyricsAligner
{
    /// <summary>Below this share of matched words the lyrics are taken not to be what is sung.</summary>
    public const double MinMatchedFraction = 0.3;

    private const double MinWordSimilarity = 0.6;

    /// <summary>A heard word further than this from the middle of its line is taken as a recognition error.</summary>
    private const double MaxSecondsFromLine = 6;
    private static readonly TimeSpan LastLineLength = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Matches <paramref name="lines"/> (empty strings are stanza breaks) to the timed <paramref name="captions"/>.
    /// Returns null when too few words match, which usually means another language or version.
    /// </summary>
    public static LyricsAlignment? Align(IReadOnlyList<string> lines, Lyrics captions)
    {
        var heard = CaptionWords(captions);
        var text = new List<(int Line, int Column, int Length, string Key)>();
        var textLines = new List<(string Text, bool StanzaStart)>();
        bool stanza = false;
        foreach (var raw in lines)
        {
            if (raw.Trim().Length == 0)
            {
                stanza = textLines.Count > 0;
                continue;
            }
            string line = raw.Trim();
            int index = textLines.Count;
            textLines.Add((line, stanza));
            stanza = false;
            foreach (var (column, length) in WordSpans(line))
            {
                string key = Normalize(line.Substring(column, length));
                if (key.Length > 0) text.Add((index, column, length, key));
            }
        }
        if (text.Count == 0 || heard.Count == 0) return null;

        var match = Match(text.Select(t => t.Key).ToList(), heard.Select(h => h.Key).ToList());
        int matched = match.Count(m => m >= 0);
        double fraction = (double)matched / text.Count;
        if (fraction < MinMatchedFraction) return null;

        // Times of matched words; unmatched words are interpolated between their matched neighbours
        // (by word position), and words before the first or after the last match use the average pace.
        var times = new double?[text.Count];
        for (int i = 0; i < text.Count; i++)
            if (match[i] >= 0) times[i] = heard[match[i]].Time.TotalSeconds;

        // A word heard far from the rest of its line is a recognition error (e.g. a word "heard" during a
        // solo): it is dropped and estimated like an unmatched word.
        foreach (var line in text.Select((t, i) => (t.Line, i)).GroupBy(x => x.Line))
        {
            var heardTimes = line.Where(x => times[x.i] is not null).Select(x => times[x.i]!.Value).Order().ToList();
            if (heardTimes.Count < 2) continue;
            double median = heardTimes[(heardTimes.Count - 1) / 2];
            foreach (var (_, i) in line)
                if (times[i] is { } t && Math.Abs(t - median) > MaxSecondsFromLine)
                {
                    times[i] = null;
                    match[i] = -1;
                }
        }
        if (!times.Any(t => t is not null)) return null;
        Interpolate(times, text.Select(t => t.Line).ToArray());

        var result = new List<LyricLine>();
        int estimated = 0;
        for (int li = 0; li < textLines.Count; li++)
        {
            var words = Enumerable.Range(0, text.Count).Where(i => text[i].Line == li).ToList();
            if (words.Count == 0) continue;
            if (words.All(i => match[i] < 0)) estimated++;
            var lyricWords = words.Select(i => new LyricWord(TimeSpan.FromSeconds(times[i]!.Value), text[i].Column, text[i].Length)).ToList();
            var start = lyricWords[0].Start;
            result.Add(new LyricLine(start, start, textLines[li].Text)
            {
                Words = lyricWords,
                StartsStanza = textLines[li].StanzaStart,
            });
        }
        for (int i = 0; i < result.Count; i++)
        {
            // A line ends shortly after its last word, so a long pause before the next line (a solo)
            // stays a pause and gets its own instrumental row.
            var end = result[i].Words[^1].Start + LastLineLength;
            if (i + 1 < result.Count && result[i + 1].Start < end) end = result[i + 1].Start;
            if (end < result[i].Start) end = result[i].Start;
            result[i] = result[i] with { End = end };
        }

        return new LyricsAlignment(new Lyrics(result), fraction, estimated, textLines.Count);
    }

    /// <summary>
    /// Monotonic word matching maximizing total similarity (a weighted longest common subsequence).
    /// Returns, for each text word, the index of its heard word or -1.
    /// </summary>
    internal static int[] Match(IReadOnlyList<string> text, IReadOnlyList<string> heard)
    {
        int n = text.Count, m = heard.Count;
        var score = new double[n + 1, m + 1];
        var sim = new Dictionary<(string, string), double>();
        double Sim(int i, int j)
        {
            var k = (text[i], heard[j]);
            if (!sim.TryGetValue(k, out var s)) sim[k] = s = Similarity(text[i], heard[j]);
            return s;
        }

        for (int i = 1; i <= n; i++)
        for (int j = 1; j <= m; j++)
        {
            double best = Math.Max(score[i - 1, j], score[i, j - 1]);
            double s = Sim(i - 1, j - 1);
            if (s >= MinWordSimilarity) best = Math.Max(best, score[i - 1, j - 1] + s);
            score[i, j] = best;
        }

        var result = Enumerable.Repeat(-1, n).ToArray();
        for (int i = n, j = m; i > 0 && j > 0;)
        {
            double s = Sim(i - 1, j - 1);
            if (s >= MinWordSimilarity && Math.Abs(score[i, j] - (score[i - 1, j - 1] + s)) < 1e-9)
            {
                result[i - 1] = j - 1;
                i--; j--;
            }
            else if (score[i - 1, j] >= score[i, j - 1]) i--;
            else j--;
        }
        return result;
    }

    /// <summary>
    /// Fills the missing times. Between two heard words, a missing word of the same line as the earlier
    /// one follows it at the singing pace, one of the same line as the later one precedes it, and whole
    /// lines in between are spread evenly; before the first and after the last heard word the pace is used.
    /// </summary>
    private static void Interpolate(double?[] times, int[] lineOf)
    {
        var known = Enumerable.Range(0, times.Length).Where(i => times[i] is not null).ToList();
        // Pace: the median time between neighbouring heard words of the same line.
        var steps = known.Zip(known.Skip(1))
            .Where(p => p.Second == p.First + 1 && lineOf[p.First] == lineOf[p.Second])
            .Select(p => times[p.Second]!.Value - times[p.First]!.Value).Order().ToList();
        double pace = steps.Count > 0 ? Math.Clamp(steps[steps.Count / 2], 0.15, 1.0) : 0.4;

        for (int i = 0; i < known[0]; i++)
            times[i] = Math.Max(0, times[known[0]]!.Value - (known[0] - i) * pace);
        for (int i = known[^1] + 1; i < times.Length; i++)
            times[i] = times[known[^1]]!.Value + (i - known[^1]) * pace;
        for (int k = 0; k + 1 < known.Count; k++)
        {
            int a = known[k], b = known[k + 1];
            double ta = times[a]!.Value, tb = Math.Max(ta, times[b]!.Value);
            for (int i = a + 1; i < b; i++)
            {
                double linear = ta + (tb - ta) * (i - a) / (b - a);
                times[i] = lineOf[i] == lineOf[a] ? Math.Min(linear, ta + (i - a) * pace)
                    : lineOf[i] == lineOf[b] ? Math.Max(linear, tb - (b - i) * pace)
                    : linear;
            }
        }
        // Keep times in order even if the captions were slightly out of order.
        for (int i = 1; i < times.Length; i++)
            if (times[i] < times[i - 1]) times[i] = times[i - 1];
    }

    private static List<(TimeSpan Time, string Key)> CaptionWords(Lyrics captions)
    {
        var words = new List<(TimeSpan, string)>();
        foreach (var line in captions.Lines.OrderBy(l => l.Start))
        {
            if (line.Words.Count > 0)
            {
                foreach (var w in line.Words)
                foreach (var (col, len) in WordSpans(line.Text.Substring(w.Column, w.Length)))
                    if (Normalize(line.Text.Substring(w.Column + col, len)) is { Length: > 0 } key) words.Add((w.Start, key));
                continue;
            }

            // Only line times: spread the words over the line by character position.
            var span = line.End - line.Start;
            foreach (var (col, len) in WordSpans(line.Text))
            {
                if (Normalize(line.Text.Substring(col, len)) is not { Length: > 0 } key) continue;
                double fraction = line.Text.Length == 0 ? 0 : (double)col / line.Text.Length;
                words.Add((line.Start + span * fraction, key));
            }
        }
        return words;
    }

    private static IEnumerable<(int Column, int Length)> WordSpans(string s)
    {
        int i = 0;
        while (i < s.Length)
        {
            while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
            int start = i;
            while (i < s.Length && !char.IsWhiteSpace(s[i])) i++;
            if (i > start) yield return (start, i - start);
        }
    }

    /// <summary>Lower case, accents and punctuation removed ("¡Despacito!" → "despacito").</summary>
    public static string Normalize(string word)
    {
        var sb = new StringBuilder();
        foreach (char c in word.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
        }
        return sb.ToString();
    }

    /// <summary>1 for equal words, falling with the edit distance relative to the longer word.</summary>
    public static double Similarity(string a, string b)
    {
        if (a == b) return 1;
        if (a.Length == 0 || b.Length == 0) return 0;
        int longer = Math.Max(a.Length, b.Length);
        // Short words must match exactly: "y" and "a" are not the same word.
        if (longer <= 3) return 0;
        var prev = new int[b.Length + 1];
        var cur = new int[b.Length + 1];
        for (int j = 0; j <= b.Length; j++) prev[j] = j;
        for (int i = 1; i <= a.Length; i++)
        {
            cur[0] = i;
            for (int j = 1; j <= b.Length; j++)
                cur[j] = Math.Min(Math.Min(prev[j] + 1, cur[j - 1] + 1), prev[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            (prev, cur) = (cur, prev);
        }
        return 1.0 - (double)prev[b.Length] / longer;
    }
}
