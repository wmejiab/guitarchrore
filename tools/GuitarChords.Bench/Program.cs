using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using GuitarChords.Audio;
using GuitarChords.Bench;
using GuitarChords.Core;

// Benchmark of the chord recognizer on GuitarSet (CC BY 4.0, https://zenodo.org/records/3371780).
//   prepare <guitarset-dir>                  writes refs/<id>.txt from the instructed chords of each JAMS file
//   run <guitarset-dir> [variant ...]        evaluates variants (default: all) on train/test players
//   errors <guitarset-dir> [variant]         error breakdown on the train split
// Train = players 00–03, test = players 04–05. Tune on train only; look at test to confirm.

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

return args switch
{
    ["prepare", var dir] => Prepare(dir),
    ["run", var dir, .. var names] => await Run(dir, names, breakdown: false),
    ["errors", var dir, .. var names] => await Run(dir, names, breakdown: true),
    _ => Usage(),
};

static int Usage()
{
    Console.WriteLine("Usage: prepare <dir> | run <dir> [variant ...] | errors <dir> [variant ...]");
    Console.WriteLine("Variants: " + string.Join(", ", Variants.All.Keys));
    return 1;
}

static int Prepare(string dir)
{
    var refs = Directory.CreateDirectory(Path.Combine(dir, "refs"));
    int count = 0;
    var labels = new Dictionary<string, int>();
    foreach (var file in Directory.EnumerateFiles(Path.Combine(dir, "annotation"), "*.jams"))
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(file));
        // The first chord annotation holds the instructed (lead sheet) chords; the second, the performed ones.
        var chordAnnotation = doc.RootElement.GetProperty("annotations").EnumerateArray()
            .First(a => a.GetProperty("namespace").GetString() == "chord");

        var lines = new List<string>();
        foreach (var obs in chordAnnotation.GetProperty("data").EnumerateArray())
        {
            double t = obs.GetProperty("time").GetDouble();
            double d = obs.GetProperty("duration").GetDouble();
            string value = obs.GetProperty("value").GetString()!;
            labels[value] = labels.GetValueOrDefault(value) + 1;
            lines.Add($"{t:0.000} {t + d:0.000} {value}");
        }
        File.WriteAllLines(Path.Combine(refs.FullName, Path.GetFileNameWithoutExtension(file) + ".txt"), lines);
        count++;
    }

    Console.WriteLine($"Wrote {count} reference files to {refs.FullName}");
    Console.WriteLine("Chord qualities: " + string.Join(", ", labels
        .GroupBy(l => l.Key.Contains(':') ? l.Key[(l.Key.IndexOf(':') + 1)..] : l.Key)
        .OrderByDescending(g => g.Sum(x => x.Value))
        .Select(g => $"{g.Key}={g.Sum(x => x.Value)}")));
    return 0;
}

static async Task<int> Run(string dir, string[] names, bool breakdown)
{
    var selected = names.Length == 0 ? Variants.All.Keys.ToArray() : names;
    foreach (var n in selected)
        if (!Variants.All.ContainsKey(n)) { Console.WriteLine($"Unknown variant '{n}'."); return Usage(); }

    var songs = await LoadSongs(dir);
    Console.WriteLine($"{songs.Count} recordings, {songs.Sum(s => s.Audio.Duration.TotalMinutes):0} minutes of audio\n");
    Console.WriteLine($"{"variant",-22} {"train comp",11} {"train solo",11} {"train all",10} | {"test comp",10} {"test solo",10} {"test all",9} | {"time",6}");

    foreach (var name in selected)
    {
        var options = Variants.All[name];
        var sw = Stopwatch.StartNew();
        var results = new ConcurrentBag<(Song Song, EvaluationResult Result, SongAnalysis Analysis)>();
        await Parallel.ForEachAsync(songs, async (song, ct) =>
        {
            var analysis = await new TemplateChordRecognizer(options).AnalyzeAsync(song.Audio, null, ct);
            results.Add((song, ChordEvaluator.Evaluate(analysis.Segments, song.Reference), analysis));
        });

        string Acc(bool test, string? style)
        {
            var subset = results.Where(r => r.Song.IsTest == test && (style is null || r.Song.Style == style)).ToList();
            double scored = subset.Sum(r => r.Result.ScoredDuration.TotalSeconds);
            return scored > 0 ? $"{100 * subset.Sum(r => r.Result.CorrectDuration.TotalSeconds) / scored:0.0}%" : "-";
        }

        Console.WriteLine($"{name,-22} {Acc(false, "comp"),11} {Acc(false, "solo"),11} {Acc(false, null),10} | " +
                          $"{Acc(true, "comp"),10} {Acc(true, "solo"),10} {Acc(true, null),9} | {sw.Elapsed.TotalSeconds,5:0}s");

        if (breakdown)
            ErrorBreakdown.Print(results.Where(r => !r.Song.IsTest).Select(r => (r.Song.Reference, r.Analysis.Segments)));
    }
    return 0;
}

static async Task<List<Song>> LoadSongs(string dir)
{
    string audioDir = Path.Combine(dir, "audio_mono-mic");
    var refFiles = Directory.EnumerateFiles(Path.Combine(dir, "refs"), "*.txt").ToList();
    if (refFiles.Count == 0) throw new InvalidOperationException("No references: run 'prepare' first.");

    var songs = new ConcurrentBag<Song>();
    await Parallel.ForEachAsync(refFiles, async (refFile, ct) =>
    {
        string id = Path.GetFileNameWithoutExtension(refFile);
        string wav = Path.Combine(audioDir, id + "_mic.wav");
        if (!File.Exists(wav)) return;
        var audio = await new FFmpegAudioSource(wav).LoadAsync(ct);
        songs.Add(new Song(id, audio, ReferenceFile.Load(refFile)));
    });
    return songs.OrderBy(s => s.Id).ToList();
}

namespace GuitarChords.Bench
{
    public sealed record Song(string Id, AudioBuffer Audio, List<ReferenceSegment> Reference)
    {
        public string Player => Id[..2];
        public bool IsTest => Player is "04" or "05";
        public string Style => Id.EndsWith("_comp") ? "comp" : "solo";
    }
}
