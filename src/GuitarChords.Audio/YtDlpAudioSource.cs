using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using GuitarChords.Core;

namespace GuitarChords.Audio;

public sealed class YouTubeDownloadException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// Downloads the audio track of a YouTube video with yt-dlp into a temporary folder, decodes it with
/// FFmpeg and always deletes the folder afterwards. For personal use only (see the plan, section 3).
/// </summary>
public sealed class YtDlpAudioSource(
    YouTubeVideoId videoId,
    int sampleRate = FFmpegAudioSource.DefaultSampleRate,
    string ytDlpPath = "yt-dlp",
    string ffmpegPath = "ffmpeg") : IAudioSource
{
    /// <summary>Video title, available after <see cref="LoadAsync"/>.</summary>
    public string? Title { get; private set; }

    /// <summary>Also download the video's captions (uploaded subtitles or automatic captions) as lyrics.</summary>
    public bool IncludeCaptions { get; init; }

    /// <summary>Language code of the captions to use (e.g. "es"); by default the video's spoken language.</summary>
    public string? CaptionLanguage { get; init; }

    /// <summary>
    /// Lyrics from the subtitles, the automatic captions or the video description, when
    /// <see cref="IncludeCaptions"/> was set and some were found. Description lyrics that could not be
    /// timed have <see cref="Core.Lyrics.IsTimed"/> false and a <see cref="Core.Lyrics.Note"/> saying why.
    /// </summary>
    public Lyrics? Lyrics { get; private set; }

    /// <summary>Why no lyrics were obtained, when <see cref="IncludeCaptions"/> was set.</summary>
    public string? CaptionsNote { get; private set; }

    public async Task<AudioBuffer> LoadAsync(CancellationToken ct)
    {
        string folder = Path.Combine(Path.GetTempPath(), $"guitarchords-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        try
        {
            CaptionTrack? track = null;
            IReadOnlyList<string>? described = null;
            if (IncludeCaptions)
            {
                var (exit, stdout, stderr) = await RunAsync(
                    ["--skip-download", "--dump-single-json", "--no-playlist", "--", videoId.WatchUrl], ct);
                if (exit != 0) throw new YouTubeDownloadException(Explain(stderr));
                var info = ParseCaptionInfo(stdout);
                track = CaptionTrackSelector.Select(info.Language, info.Uploaded, info.Automatic, CaptionLanguage);

                // Uploaded subtitles are timed and written by the channel: they win. Otherwise lyrics in the
                // description have the right words, and the automatic captions (if any) give them times.
                if (track is not { IsAutomatic: false })
                {
                    described = DescriptionLyrics.Extract(info.Description);
                    if (described is not null) track ??= OriginalAutomaticTrack(info);
                }
                if (track is null && described is null) CaptionsNote = CaptionsMissingNote(info, CaptionLanguage);
            }

            string file;
            bool captionsFailed = false;
            try
            {
                file = await DownloadAsync(folder, track, ct);
            }
            catch (YouTubeDownloadException) when (track is not null)
            {
                // A caption failure (e.g. HTTP 429 on the subtitle URL) must not stop the chord analysis.
                CaptionsNote = "The captions could not be downloaded; the chords are analyzed without lyrics.";
                captionsFailed = true;
                foreach (var f in Directory.EnumerateFiles(folder)) File.Delete(f);
                track = null;
                file = await DownloadAsync(folder, null, ct);
            }

            var captions = track is null ? null : ReadCaptions(folder, track);
            Lyrics = described is null ? captions : FromDescription(described, captions, track, captionsFailed);
            if (Lyrics is not null && described is not null) CaptionsNote = null;
            return await new FFmpegAudioSource(file, sampleRate, ffmpegPath).LoadAsync(ct);
        }
        finally
        {
            try { Directory.Delete(folder, recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private Lyrics? ReadCaptions(string folder, CaptionTrack track)
    {
        string? captionFile = Directory.EnumerateFiles(folder, "*.json3").FirstOrDefault();
        if (captionFile is null)
        {
            CaptionsNote = "yt-dlp did not save the captions.";
            return null;
        }

        var lyrics = Lyrics.ParseYouTubeJson3(File.ReadAllText(captionFile));
        if (lyrics.Lines.Count == 0)
        {
            CaptionsNote = "The captions contain no lyrics (only markers such as [Music]).";
            return null;
        }
        string kind = track.IsAutomatic ? "YouTube automatic captions" : "YouTube subtitles";
        return lyrics with { Origin = $"{kind} ({track.Language})" };
    }

    /// <summary>YouTube's automatic captions in the spoken language (marked "-orig"), used only to time lyrics.</summary>
    private static CaptionTrack? OriginalAutomaticTrack(CaptionInfo info) =>
        info.Automatic.FirstOrDefault(k => k.EndsWith("-orig", StringComparison.OrdinalIgnoreCase)) is { } key
            ? new CaptionTrack(key, true)
            : null;

    public const string DescriptionOrigin = "YouTube video description";

    /// <summary>
    /// Lyrics from the description: timed with the automatic captions when their words match, otherwise
    /// shown without chords over them, with a note saying why.
    /// </summary>
    public static Lyrics FromDescription(
        IReadOnlyList<string> described, Lyrics? captions, CaptionTrack? track, bool captionsFailed = false)
    {
        if (captions is not null && track is not null && LyricsAligner.Align(described, captions) is { } aligned)
        {
            string? note = aligned.EstimatedLines == 0 ? null
                : $"{aligned.EstimatedLines} of {aligned.TotalLines} lines were not recognized in the automatic captions; " +
                  "their chord positions are estimated.";
            return aligned.Lyrics with
            {
                Origin = $"{DescriptionOrigin}, timed with the automatic captions ({track.Language})",
                Note = note,
            };
        }

        string reason = captions is not null
            ? "they do not match what is heard in the automatic captions (maybe another version or language)"
            : captionsFailed
                ? "the automatic captions that would give them times could not be downloaded"
                : "the video has no automatic captions to give them times";
        return Lyrics.Untimed(described, DescriptionOrigin,
            $"The lyrics come from the video description, which has no times, and {reason}. " +
            "The chords could not be placed over the words; they are listed after the lyrics.");
    }

    /// <summary>Explains why no caption track was chosen, listing the uploaded languages to pick from.</summary>
    public static string CaptionsMissingNote(CaptionInfo info, string? requestedLanguage)
    {
        var uploaded = info.Uploaded
            .Where(k => !k.Equals("live_chat", StringComparison.OrdinalIgnoreCase))
            .Select(k => k.Split('-')[0].ToLowerInvariant())
            .Distinct()
            .ToList();
        string choices = uploaded.Count > 0 ? $" Subtitles exist in: {string.Join(", ", uploaded)}." : "";

        if (uploaded.Count == 0 && info.Automatic.Count == 0) return "This video has no subtitles or automatic captions.";
        if (requestedLanguage is not null) return $"No captions in '{requestedLanguage}' were found.{choices}";
        if (string.IsNullOrWhiteSpace(info.Language) && uploaded.Count > 1)
            return $"The video does not say which language is sung.{choices} Pick one with --lyrics-lang <code>.";
        return $"No captions in the language of the song were found (only translations).{choices}";
    }

    public sealed record CaptionInfo(
        string? Title, string? Language, IReadOnlyList<string> Uploaded, IReadOnlyList<string> Automatic,
        string? Description = null);

    /// <summary>Reads the caption tracks listed in yt-dlp's --dump-single-json output.</summary>
    public static CaptionInfo ParseCaptionInfo(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        string? Text(string name) =>
            root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        List<string> Keys(string name) =>
            root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Object
                ? v.EnumerateObject().Select(p => p.Name).ToList()
                : [];
        return new CaptionInfo(Text("title"), Text("language"), Keys("subtitles"), Keys("automatic_captions"),
            Text("description"));
    }

    private async Task<string> DownloadAsync(string folder, CaptionTrack? track, CancellationToken ct)
    {
        var args = new List<string>
        {
            "--format", "bestaudio/best",
            "--no-playlist", "--no-progress", "--no-part", "--no-mtime",
            "--match-filters", "!is_live",
            "--no-simulate",
            "--print", "after_move:%(title)s",
            "--print", "after_move:filepath",
            "--output", Path.Combine(folder, "audio.%(ext)s"),
        };
        if (track is not null)
        {
            args.AddRange([track.IsAutomatic ? "--write-auto-subs" : "--write-subs",
                "--sub-langs", track.Language, "--sub-format", "json3"]);
        }
        args.AddRange(["--", videoId.WatchUrl]);

        var (exitCode, stdout, stderr) = await RunAsync(args, ct);
        if (exitCode != 0) throw new YouTubeDownloadException(Explain(stderr));

        var lines = stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (lines.Length >= 1) Title = lines[0];

        string? file = lines.LastOrDefault(File.Exists)
                       ?? Directory.EnumerateFiles(folder).FirstOrDefault(f => !f.EndsWith(".json3", StringComparison.OrdinalIgnoreCase));
        if (file is null)
        {
            throw new YouTubeDownloadException(stderr.Contains("is_live", StringComparison.OrdinalIgnoreCase) ||
                                               stdout.Contains("does not pass filter")
                ? "Live streams cannot be analyzed."
                : $"yt-dlp did not produce an audio file. {stderr.Trim()}");
        }
        return file;
    }

    private async Task<(int ExitCode, string Stdout, string Stderr)> RunAsync(IEnumerable<string> args, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(ytDlpPath)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8,
        };
        psi.ArgumentList.Add("--encoding");
        psi.ArgumentList.Add("utf-8");
        foreach (var arg in args) psi.ArgumentList.Add(arg);

        using var process = new Process { StartInfo = psi };
        try
        {
            process.Start();
        }
        catch (Win32Exception ex)
        {
            throw new YouTubeDownloadException(
                $"Could not start '{ytDlpPath}'. Install yt-dlp and make sure it is on PATH.", ex);
        }

        var stdoutTask = process.StandardOutput.ReadToEndAsync(ct);
        var stderrTask = process.StandardError.ReadToEndAsync(ct);
        try
        {
            await Task.WhenAll(stdoutTask, stderrTask);
            await process.WaitForExitAsync(ct);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
            throw;
        }
        return (process.ExitCode, stdoutTask.Result, stderrTask.Result);
    }

    public static string Explain(string stderr)
    {
        string s = stderr.ToLowerInvariant();
        if (s.Contains("private video")) return "This video is private.";
        if (s.Contains("confirm your age") || s.Contains("age-restricted") || s.Contains("inappropriate for some users"))
            return "This video is age-restricted and cannot be downloaded without signing in.";
        if (s.Contains("members-only") || s.Contains("join this channel")) return "This video is for channel members only.";
        if (s.Contains("live event will begin") || s.Contains("premieres in")) return "This video has not started yet.";
        if (s.Contains("not available in your country") || s.Contains("blocked it in your country"))
            return "This video is not available in your country.";
        if (s.Contains("video unavailable") || s.Contains("has been removed")) return "This video is unavailable.";
        if (s.Contains("sign in to confirm you") && s.Contains("bot"))
            return "YouTube is asking to confirm you are not a bot. Try again later or update yt-dlp.";

        string? lastError = stderr.Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.StartsWith("ERROR:"));
        return $"yt-dlp failed: {lastError ?? stderr.Trim()}. If YouTube changed recently, update yt-dlp.";
    }

    public static bool IsAvailable(string ytDlpPath = "yt-dlp")
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(ytDlpPath, "--version")
            {
                RedirectStandardOutput = true, RedirectStandardError = true,
                UseShellExecute = false, CreateNoWindow = true,
            });
            if (p is null) return false;
            p.StandardOutput.ReadToEnd();
            p.WaitForExit(15000);
            return p.ExitCode == 0;
        }
        catch (Win32Exception)
        {
            return false;
        }
    }
}
