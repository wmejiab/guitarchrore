using System.Globalization;
using System.Reflection;
using GuitarChords.Audio;
using GuitarChords.Cli;
using GuitarChords.Core;
using GuitarChords.Pdf;

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
Console.OutputEncoding = System.Text.Encoding.UTF8;

const string Usage = """
    Usage:
      GuitarChords.Cli <audio-file | youtube-link> [--json <output.json>] [--sheet <chords.txt>]
                       [--ref <reference.txt>] [--segments]
                       [--lyrics [<lyrics-file>]] [--lyrics-lang <code>] [--lyrics-out <lyrics.txt>]
                       [--chordpro <song.cho>] [--no-diagrams] [--capo <fret | auto>]
                       [--pdf <song.pdf>] [--paper letter | a4]
      GuitarChords.Cli sheet <analysis.json> [--out <chords.txt>]
      GuitarChords.Cli lyrics <analysis.json> <lyrics-file> [--out <lyrics.txt>] [--chordpro <song.cho>]
      GuitarChords.Cli compare <analysis.json> <reference.txt>
      GuitarChords.Cli evaluate <folder> [--log <results.csv>]

    The chord sheet (bars of 4 beats, short and low-confidence chords removed) is printed by default;
    --segments prints the raw detected spans instead. 'sheet' rebuilds the chord sheet from a saved analysis.
    Reference files have one line per span: "start end chord" in seconds, e.g. "0.00 2.35 G".
    YouTube links are downloaded with yt-dlp (must be installed) to a temporary folder that is always deleted.
    Sheets end with chord diagrams (finger positions, plus an easier version of barre chords) for learners;
    --no-diagrams leaves them out. ChordPro files always carry {define} diagrams.
    When a capo makes the song clearly easier (open chords instead of barre chords), the sheet says where
    to put it. --capo <fret> writes every sheet with the shapes to play with the capo on that fret
    (--capo auto: the suggested fret, or none); 'sheet' and 'lyrics' accept it too.
    --pdf saves a printable practice sheet in Spanish (Windows): song details, the chord diagrams, then
    the lyrics with the chords above the words (or the bars when there are no lyrics). It follows --capo;
    --paper picks Letter (default) or A4. 'sheet' and 'lyrics' accept it too.
    --lyrics prints the lyrics with each chord above the word where it starts. With a YouTube link and no
    file, the video's subtitles in the song's language are used; without them, lyrics written in the video
    description (timed with the automatic captions when their words match), and last the automatic captions;
    --lyrics-lang picks another language. With a local audio file, give an .lrc, .srt or .vtt file, or keep
    one with the same name next to the audio. A plain .txt has no times: the lyrics are printed with the
    chords listed after them, and a note says so. Positions are approximate. Lyrics are for personal use only.
    'evaluate' analyzes every audio file in <folder> that has a reference with the same name (.txt or .lab).
    """;

string engine = "template-v" + (Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0");
bool diagrams = !args.Contains("--no-diagrams");
args = args.Where(a => a != "--no-diagrams").ToArray();
// --capo <fret|auto>: write the chords as the shapes played with a capo (auto = the suggested fret).
string? capoArg = null;
if (Array.IndexOf(args, "--capo") is var capoAt and >= 0)
{
    capoArg = capoAt + 1 < args.Length ? args[capoAt + 1].ToLowerInvariant() : "";
    if (capoArg != "auto" && !(int.TryParse(capoArg, out int fret) && fret is >= 0 and <= 12))
    {
        Console.Error.WriteLine("Error: --capo needs a fret from 0 to 12, or 'auto'.");
        return 1;
    }
    args = args.Where((_, i) => i != capoAt && i != capoAt + 1).ToArray();
}
// --pdf <file.pdf> [--paper letter|a4]: a printable practice sheet (any command that makes a sheet).
string? pdfPath = TakeOption("--pdf");
string paperArg = (TakeOption("--paper") ?? "letter").ToLowerInvariant();
if (paperArg is not ("letter" or "a4"))
{
    Console.Error.WriteLine("Error: --paper must be 'letter' or 'a4'.");
    return 1;
}
var paper = paperArg == "a4" ? PaperSize.A4 : PaperSize.Letter;

string? TakeOption(string name)
{
    int at = Array.IndexOf(args, name);
    if (at < 0) return null;
    string? value = at + 1 < args.Length ? args[at + 1] : null;
    args = args.Where((_, i) => i != at && i != at + 1).ToArray();
    return value ?? throw new ArgumentException($"Missing value for {name}.");
}
using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

try
{
    return args switch
    {
        [] or ["-h" or "--help"] => PrintUsage(),
        ["compare", var json, var reference] => Compare(json, reference),
        ["sheet", var json, .. var rest] => Sheet(json, Option(rest, "--out")),
        ["lyrics", var json, var lyricsFile, .. var rest] =>
            LyricsCommand(json, lyricsFile, Option(rest, "--out"), Option(rest, "--chordpro")),
        ["evaluate", var folder, .. var rest] => await Evaluate(folder, Option(rest, "--log"), cts.Token),
        [var audio, .. var rest] when !audio.StartsWith('-') =>
            await Analyze(audio, Option(rest, "--json"), Option(rest, "--sheet"), Option(rest, "--ref"),
                rest.Contains("--segments"), LyricsRequest.From(rest), cts.Token),
        _ => PrintUsage(),
    };
}
catch (Exception ex) when (ex is FileNotFoundException or FFmpegNotFoundException or YouTubeDownloadException
                              or InvalidOperationException
                              or InvalidDataException or FormatException or ArgumentException)
{
    Console.Error.WriteLine($"Error: {ex.Message}");
    return 1;
}
catch (OperationCanceledException)
{
    Console.Error.WriteLine("Cancelled.");
    return 2;
}

int PrintUsage()
{
    Console.WriteLine(Usage);
    return 1;
}

ChordSheetOptions SheetOptions(SongAnalysis analysis) => new()
{
    Capo = capoArg switch
    {
        null => 0,
        "auto" => CapoAdvisor.Suggest(analysis)?.Fret ?? 0,
        _ => int.Parse(capoArg, CultureInfo.InvariantCulture),
    },
};

LyricsSheet BuildLyricsSheet(SongAnalysis analysis, Lyrics lyrics) =>
    LyricsSheetBuilder.Build(analysis, lyrics, new LyricsSheetOptions { Chords = SheetOptions(analysis) });

void SavePdf(string? title, SongAnalysis analysis, Lyrics? lyrics)
{
    if (pdfPath is null) return;
    PracticeSheetPdf.Save(pdfPath, title, analysis, lyrics, new PracticePdfOptions
    {
        Capo = SheetOptions(analysis).Capo,
        Paper = paper,
    });
    Console.WriteLine($"Saved {pdfPath}");
}

static string? Option(string[] rest, string name)
{
    int i = Array.IndexOf(rest, name);
    if (i < 0) return null;
    if (i + 1 >= rest.Length) throw new ArgumentException($"Missing value for {name}.");
    return rest[i + 1];
}

async Task<int> Analyze(
    string audioPath, string? jsonPath, string? sheetPath, string? referencePath, bool printSegments,
    LyricsRequest? lyricsRequest, CancellationToken ct)
{
    AudioBuffer buffer;
    string sourceName;
    Lyrics? lyrics = null;
    if (!File.Exists(audioPath) && YouTubeVideoId.TryParse(audioPath, out var videoId))
    {
        bool captions = lyricsRequest is { File: null };
        Console.Error.WriteLine($"Downloading audio{(captions ? " and captions" : "")} of YouTube video {videoId} with yt-dlp...");
        var youtube = new YtDlpAudioSource(videoId)
        {
            IncludeCaptions = captions,
            CaptionLanguage = lyricsRequest?.Language,
        };
        buffer = await youtube.LoadAsync(ct);
        sourceName = $"{youtube.Title ?? videoId.Value} [{videoId.WatchUrl}]";
        if (captions)
        {
            lyrics = youtube.Lyrics;
            if (lyrics is null)
                Console.Error.WriteLine($"No lyrics: {youtube.CaptionsNote} You can also give a file with --lyrics <file.lrc>. " +
                                        "Showing the chord sheet instead.");
            else
                Console.Error.WriteLine($"Lyrics: {lyrics.Origin}, {lyrics.Lines.Count} lines." +
                                        (lyrics.Note is null ? "" : $"\nNote: {lyrics.Note}"));
        }
    }
    else
    {
        buffer = await new FFmpegAudioSource(audioPath).LoadAsync(ct);
        sourceName = Path.GetFileName(audioPath);
        if (lyricsRequest is not null)
        {
            string? file = lyricsRequest.File ?? new[] { ".lrc", ".srt", ".vtt" }
                .Select(ext => Path.ChangeExtension(audioPath, ext)).FirstOrDefault(File.Exists);
            if (file is null)
                throw new ArgumentException("--lyrics needs a lyrics file (.lrc, .srt, .vtt, or .txt without times) for a local audio file, " +
                                            "or one with the same name next to the audio.");
            lyrics = Lyrics.Load(file);
        }
    }
    if (lyricsRequest?.File is { } lyricsFile && lyrics is null) lyrics = Lyrics.Load(lyricsFile);

    var progress = new Progress<double>(p => Console.Error.Write($"\rAnalyzing... {p:P0}   "));
    var analysis = await new TemplateChordRecognizer().AnalyzeAsync(buffer, progress, ct);
    Console.Error.WriteLine();

    var document = AnalysisJson.ToDocument(analysis, engine, sourceName);
    // Built from the saved form so that 'sheet <analysis.json>' later gives exactly the same result.
    string sheet = ChordSheetBuilder.Build(AnalysisJson.ToAnalysis(document), SheetOptions(AnalysisJson.ToAnalysis(document))).ToText(sourceName, diagrams);

    if (printSegments)
    {
        Console.WriteLine($"Source:   {sourceName} ({buffer.Duration:mm\\:ss\\.f})");
        Console.WriteLine($"Key:      {document.Key ?? "unknown"}");
        Console.WriteLine($"Tempo:    {(document.Bpm is { } bpm ? $"{bpm:0.#} BPM" : "not detected")}");
        Console.WriteLine($"Tuning:   {document.TuningOffsetCents:+0.0;-0.0;0} cents from A=440");
        Console.WriteLine();
        foreach (var s in document.Segments)
            Console.WriteLine($"  {s.Start,8:0.00} - {s.End,8:0.00}  {s.Chord,-4}  ({s.Confidence:0.00})");
    }
    else if (lyrics is not null)
    {
        Console.Write(BuildLyricsSheet(AnalysisJson.ToAnalysis(document), lyrics).ToText(sourceName, diagrams));
    }
    else
    {
        Console.Write(sheet);
    }

    if (jsonPath is not null)
    {
        AnalysisJson.Save(jsonPath, document);
        Console.WriteLine($"\nSaved {jsonPath}");
    }
    if (sheetPath is not null)
    {
        File.WriteAllText(sheetPath, sheet);
        Console.WriteLine($"{(jsonPath is null ? "\n" : "")}Saved {sheetPath}");
    }

    if (lyrics is not null)
        SaveLyricsSheet(BuildLyricsSheet(AnalysisJson.ToAnalysis(document), lyrics), sourceName,
            lyricsRequest?.OutPath, lyricsRequest?.ChordProPath);
    else if (lyricsRequest is { OutPath: not null } or { ChordProPath: not null })
        Console.Error.WriteLine("No lyrics, so --lyrics-out / --chordpro files were not written.");
    SavePdf(sourceName, AnalysisJson.ToAnalysis(document), lyrics);

    if (referencePath is not null)
        PrintEvaluation(ChordEvaluator.Evaluate(analysis.Segments, ReferenceFile.Load(referencePath)));
    return 0;
}

int Sheet(string jsonPath, string? outPath)
{
    var document = AnalysisJson.Load(jsonPath);
    if (document.Beats is not { Count: > 0 })
        Console.Error.WriteLine("Note: this analysis has no beat times; bars use the tempo grid. Re-analyze for better bars.");

    string sheet = ChordSheetBuilder.Build(AnalysisJson.ToAnalysis(document), SheetOptions(AnalysisJson.ToAnalysis(document))).ToText(document.Source, diagrams);
    Console.Write(sheet);
    if (outPath is not null)
    {
        File.WriteAllText(outPath, sheet);
        Console.WriteLine($"\nSaved {outPath}");
    }
    SavePdf(document.Source, AnalysisJson.ToAnalysis(document), null);
    return 0;
}

int LyricsCommand(string jsonPath, string lyricsPath, string? outPath, string? chordProPath)
{
    var document = AnalysisJson.Load(jsonPath);
    var lyrics = Lyrics.Load(lyricsPath);
    var lyricsSheet = BuildLyricsSheet(AnalysisJson.ToAnalysis(document), lyrics);
    Console.Write(lyricsSheet.ToText(document.Source, diagrams));
    SaveLyricsSheet(lyricsSheet, document.Source, outPath, chordProPath);
    SavePdf(document.Source, AnalysisJson.ToAnalysis(document), lyrics);
    return 0;
}

void SaveLyricsSheet(LyricsSheet lyricsSheet, string? title, string? outPath, string? chordProPath)
{
    if (outPath is not null)
    {
        File.WriteAllText(outPath, lyricsSheet.ToText(title, diagrams));
        Console.WriteLine($"Saved {outPath}");
    }
    if (chordProPath is not null)
    {
        File.WriteAllText(chordProPath, lyricsSheet.ToChordPro(title));
        Console.WriteLine($"Saved {chordProPath}");
    }
}

int Compare(string jsonPath, string referencePath)
{
    var segments = AnalysisJson.ToSegments(AnalysisJson.Load(jsonPath));
    PrintEvaluation(ChordEvaluator.Evaluate(segments, ReferenceFile.Load(referencePath)));
    return 0;
}

static void PrintEvaluation(EvaluationResult r)
{
    Console.WriteLine();
    Console.WriteLine($"Accuracy (major/minor): {r.Accuracy:P1} of {r.ScoredDuration.TotalSeconds:0.0} s");
    if (r.ExcludedDuration > TimeSpan.Zero)
        Console.WriteLine($"Excluded (no major/minor reduction): {r.ExcludedDuration.TotalSeconds:0.0} s");
}

async Task<int> Evaluate(string folder, string? logPath, CancellationToken ct)
{
    if (!Directory.Exists(folder)) throw new FileNotFoundException("Folder not found.", folder);
    string[] audioExtensions = [".mp3", ".wav", ".flac", ".ogg", ".m4a", ".aac", ".opus", ".webm"];

    var songs = Directory.EnumerateFiles(folder)
        .Where(f => audioExtensions.Contains(Path.GetExtension(f).ToLowerInvariant()))
        .Select(f => (Audio: f, Reference: new[] { ".txt", ".lab" }
            .Select(ext => Path.ChangeExtension(f, ext)).FirstOrDefault(File.Exists)))
        .Where(s => s.Reference is not null)
        .OrderBy(s => s.Audio)
        .ToList();

    if (songs.Count == 0)
    {
        Console.WriteLine("No audio files with a matching reference (.txt or .lab) were found.");
        return 1;
    }

    var recognizer = new TemplateChordRecognizer();
    var rows = new List<(string Song, EvaluationResult Result)>();
    foreach (var (audio, reference) in songs)
    {
        ct.ThrowIfCancellationRequested();
        var buffer = await new FFmpegAudioSource(audio).LoadAsync(ct);
        var analysis = await recognizer.AnalyzeAsync(buffer, null, ct);
        var result = ChordEvaluator.Evaluate(analysis.Segments, ReferenceFile.Load(reference!));
        rows.Add((Path.GetFileName(audio), result));
        Console.WriteLine($"  {result.Accuracy,7:P1}  {result.ScoredDuration.TotalSeconds,7:0.0} s  {Path.GetFileName(audio)}");
    }

    double scored = rows.Sum(r => r.Result.ScoredDuration.TotalSeconds);
    double correct = rows.Sum(r => r.Result.CorrectDuration.TotalSeconds);
    double overall = scored > 0 ? correct / scored : 0;
    double meanPerSong = rows.Average(r => r.Result.Accuracy);
    Console.WriteLine();
    Console.WriteLine($"Songs: {rows.Count}   Overall (time-weighted): {overall:P1}   Mean per song: {meanPerSong:P1}");

    if (logPath is not null)
    {
        bool newFile = !File.Exists(logPath);
        using var log = new StreamWriter(logPath, append: true);
        if (newFile) log.WriteLine("timestamp,engine,song,accuracy,scored_seconds");
        string stamp = DateTimeOffset.Now.ToString("yyyy-MM-ddTHH:mm:sszzz");
        foreach (var (song, r) in rows)
            log.WriteLine($"{stamp},{engine},\"{song.Replace("\"", "\"\"")}\",{r.Accuracy:0.0000},{r.ScoredDuration.TotalSeconds:0.0}");
        log.WriteLine($"{stamp},{engine},OVERALL,{overall:0.0000},{scored:0.0}");
        Console.WriteLine($"Appended results to {logPath}");
    }
    return 0;
}


/// <summary>What --lyrics and its companion options asked for; null when --lyrics was not given.</summary>
sealed record LyricsRequest(string? File, string? Language, string? OutPath, string? ChordProPath)
{
    public static LyricsRequest? From(string[] rest)
    {
        int i = Array.IndexOf(rest, "--lyrics");
        string? language = Value("--lyrics-lang"), outPath = Value("--lyrics-out"), chordPro = Value("--chordpro");
        if (i < 0)
        {
            if (language is not null || outPath is not null || chordPro is not null)
                throw new ArgumentException("--lyrics-lang, --lyrics-out and --chordpro need --lyrics.");
            return null;
        }
        string? file = i + 1 < rest.Length && !rest[i + 1].StartsWith("--") ? rest[i + 1] : null;
        return new LyricsRequest(file, language, outPath, chordPro);

        string? Value(string name)
        {
            int j = Array.IndexOf(rest, name);
            if (j < 0) return null;
            if (j + 1 >= rest.Length) throw new ArgumentException($"Missing value for {name}.");
            return rest[j + 1];
        }
    }
}
