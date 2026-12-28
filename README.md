# GuitarChords

Detects guitar chords (major/minor) in a song and their timing. Phase 1: console engine.
See `PLAN-GuitarChords.md` for the full plan.
Guía en español de cómo funciona y cómo usarlo: [docs/guia-guitarchords.md](docs/guia-guitarchords.md).

## Requirements

- .NET 10 SDK
- FFmpeg on `PATH` (used to decode MP3/WAV/etc.)
- yt-dlp on `PATH`, only for YouTube links (personal use; keep it updated with `yt-dlp -U` or `winget upgrade yt-dlp.yt-dlp`)

## Usage

```bash
dotnet run --project src/GuitarChords.Cli -- song.mp3 --json out.json --sheet chords.txt [--ref song.txt]
dotnet run --project src/GuitarChords.Cli -- "https://youtu.be/VIDEO_ID" --json out.json --sheet chords.txt
dotnet run --project src/GuitarChords.Cli -- song.mp3 --segments
dotnet run --project src/GuitarChords.Cli -- sheet out.json --out chords.txt
dotnet run --project src/GuitarChords.Cli -- "https://youtu.be/VIDEO_ID" --lyrics --lyrics-out lyrics.txt --chordpro song.cho
dotnet run --project src/GuitarChords.Cli -- song.mp3 --lyrics song.lrc --lyrics-out lyrics.txt
dotnet run --project src/GuitarChords.Cli -- lyrics out.json song.lrc --out lyrics.txt
dotnet run --project src/GuitarChords.Cli -- compare out.json song.txt
dotnet run --project src/GuitarChords.Cli -- evaluate songs/ --log accuracy-log.csv
```

## Windows app

```bash
dotnet run --project src/GuitarChords.WinForms
```

A simple window (Spanish UI) over the same engine: drag an audio file from Explorer or a YouTube video
from the browser (the link, the thumbnail or the address bar) anywhere onto the window, or paste a link,
keep "Letra con acordes" checked, choose the lyrics language if the video does not state it, and press
"Analizar". Tabs show the lyrics with chords, the chord sheet, the chord diagrams (drawn, with an
option for the easy versions) and the raw detail; the buttons copy or
save them (text, ChordPro, or the analysis JSON that the console also reads). With "Analizar al soltar"
checked (default) a drop starts the analysis at once. Drops accepted: audio files, an `.lrc` / `.srt` /
`.vtt` lyrics file (sets the lyrics), Internet shortcuts (`.url`) and browser links in any of the usual
formats (`UniformResourceLocatorW`, `text/x-moz-url`, text, HTML); other links and files are refused
with a message in the status line. It needs the same FFmpeg / yt-dlp on `PATH` and warns at
start if one is missing. No extra packages: plain Windows Forms (`net10.0-windows`).

To get one `GuitarChords.exe` (about 48 MB) that runs without .NET installed:

```bash
dotnet publish src/GuitarChords.WinForms -p:PublishProfile=win-x64
```

It lands in `publish/win-x64/` (self-contained, single file, compressed, no symbols) with the two
dependency scripts next to it. Windows Forms does not support trimming, so the .NET runtime is included whole.

## Distribution and dependencies

What the published folder needs on another Windows 10/11 x64 machine:

| Dependency | Where it comes from | Needed for |
| --- | --- | --- |
| .NET 10 runtime, Windows Forms | Inside `GuitarChords.exe` | Everything |
| NWaves, PDFsharp 6.2.4, System.Security.Cryptography.Pkcs | Inside `GuitarChords.exe` | Audio math, PDF |
| FFmpeg | Installed separately (`ffmpeg` on `PATH`) | Reading any audio, also YouTube's |
| yt-dlp | Installed separately (`yt-dlp` on `PATH`) | YouTube links only |
| Arial | Comes with Windows | The PDF |

On first run .NET may extract a few native files to `%TEMP%\.net\GuitarChords\`; that is automatic.
FFmpeg and yt-dlp are separate programs that GuitarChords runs from the command line, so they cannot
live inside the exe. The app warns at start when one is missing.

### Install and update scripts

`scripts/` (and the published folder) has two scripts that use winget, so FFmpeg (`Gyan.FFmpeg`) and
yt-dlp (`yt-dlp.yt-dlp`) keep getting updates and nothing has to be redistributed. Right click a script
and choose "Ejecutar con PowerShell", or:

```powershell
powershell -ExecutionPolicy Bypass -File install-dependencies.ps1
powershell -ExecutionPolicy Bypass -File update-dependencies.ps1
```

- `install-dependencies.ps1` installs whichever of the two is missing, then checks both are on `PATH`.
- `update-dependencies.ps1` upgrades both and prints their versions; a yt-dlp installed without winget
  is updated with `yt-dlp -U`. Run it when YouTube links start failing: old yt-dlp versions stop working
  when YouTube changes.

Both need winget ("Instalador de aplicación" from Microsoft Store) and internet; they work in Windows
PowerShell 5.1 and PowerShell 7. GuitarChords must be reopened afterwards to see the new `PATH`.

### Shipping FFmpeg and yt-dlp with the exe instead

Windows looks for a program in the folder of the exe that starts it before `PATH`, so `ffmpeg.exe` and
`yt-dlp.exe` copied next to `GuitarChords.exe` should be found (not tested yet). The folder then grows to
150 MB or more, and redistributing them brings obligations (not legal advice):

- **FFmpeg** is LGPL or GPL depending on the build (the gyan.dev builds that winget installs are GPL).
  Ship its license text and give access to the exact source of that build. Prefer an LGPL build (for
  example BtbN's "lgpl" variant): GuitarChords only decodes audio. Running FFmpeg as a separate process
  does not change the MIT license of this code.
- **yt-dlp** is Unlicense (public domain), but its Windows exe bundles Python and other libraries:
  include the third-party notices its release publishes. A bundled copy goes stale quickly; it updates
  itself with `yt-dlp -U` only if its folder is writable (not under Program Files).
- Recent yt-dlp releases announced that YouTube needs an external JavaScript runtime (such as Deno);
  check its release notes before shipping.

## Chord sheet

The console prints a chord sheet by default (`--segments` prints the raw detected spans instead):

```
Key: E major   Tempo: 114 BPM
4 beats per bar; "." = previous chord continues; N.C. = no chord

[0:00]  | C#m       | B         | E         | A . B .   |
```

`ChordSheetBuilder` (Core) gives each beat the chord that covers most of it, ignores segments with
confidence below 0.3 (the previous chord continues), absorbs chords shorter than 2 beats, picks the
bar start that puts most chord changes on beat 1 (with a pickup bar if needed), trims silence at both
ends and writes 4 bars per line with a timestamp. Without beat times it uses the tempo (or 120 BPM).
`sheet` rebuilds it from a saved JSON without re-analyzing; JSON files written before this feature
have no beat times, so re-analyze them for better bars. The sheet cleans up the presentation; it does
not make the detection more accurate.

## Chord diagrams

For people learning, the chord sheet and the lyrics sheet end with a diagram of every chord used in
the song, in order of first appearance (`--no-diagrams` leaves them out):

```
Bm              Bm (easy)       G
x               x x                 o o o
===========     ===========     ===========
| | | | | |     | | | | | |     | | | | | |
| 1-1-1-1-1     | | | | | 1     | 1 | | | |
| | | | 2 |     | | | | 2 |     2 | | | | 3
| | 3 4 | |     | | 3 4 | |     | | | | | |
```

Numbers are fingers (1 index … 4 little), `x` = do not play, `o` = open, `1-1-1` = barre; strings go
from low E (left) to high E. `ChordShapes` (Core) has one standard shape for each of the 24 major and
minor chords (open position when there is one, else the usual E- or A-shape barre) and a simpler
four-string version without a full barre for 16 of the barre chords. A test checks every shape note
by note against the chord and that one hand can reach it. ChordPro files carry `{define: …}` lines so
ChordPro apps draw the same shapes. The Windows app has a "Diagramas" tab that draws them.

## Capo

A capo lets a song in a key full of barre chords be played with open shapes. `CapoAdvisor` (Core) tries
every capo fret from 0 to 7, rates each shape for a learner (open chord 1, barre chord with a
four-string version 2.5, other barre chord 4), weights each chord by how long it sounds, and suggests
the easiest fret when it is clearly easier (at least 0.5 points and fewer barre chords; lower frets
win ties). The sheets then say:

```
Tip: with a capo on fret 1 you can play G Am C instead of Ab Bbm Db (fewer barre chords).
```

`--capo <fret>` (or `--capo auto` for the suggested fret) writes every sheet, the diagrams and the
ChordPro file (`{capo: N}`) with the shapes to play, and says which key the song really sounds in.
In the Windows app, "Cejuela (capo)" marks the suggested fret "(recomendado)"; choosing a fret rewrites
the sheets at once, and each diagram says what it sounds as ("suena Bm").

## Printable PDF

`--pdf song.pdf` (also with `sheet` and `lyrics`; `--paper a4` for A4, Letter by default) and the
"Guardar PDF para imprimir…" button make a practice sheet for the music stand, in Spanish:

- the song name, key, tempo and the capo (the fret in use, or a tip when one makes it easier);
- the diagrams of every chord in the song (and the four-string version of barre chords, unless the
  "versiones fáciles" box is off), with "suena X" under each one when a capo is used;
- the lyrics in large type with each chord in bold blue above its word, a small time on the left,
  intro / instrumental / final rows, and stanzas kept on one page when they fit;
- without lyrics, the bars of the chord sheet; with lyrics that have no times, the notice in a yellow
  box, the lyrics, then the bars.

`GuitarChords.Pdf` uses PDFsharp **6.2.4, pinned on purpose**: it is the last MIT release (6.5.0 and
later are AGPL-3.0). Its old System.Security.Cryptography.Pkcs dependency is lifted to a fixed version.
The PDF uses the Windows fonts (Arial), so it is made on Windows only.

## Lyrics with chords

`--lyrics` prints the lyrics with each chord written above the word that is sung when the chord starts
(`--lyrics-out` saves it, `--chordpro` also saves a ChordPro file such as `[G]Walking down the [D]road`):

```
[0:00]  Intro:  G   D   Em   C

[0:18]  G            D
        Walking down the road
```

Where the lyrics come from:

- **YouTube link, no file:** yt-dlp downloads the video's captions together with the audio (one extra
  metadata request first) and deletes them with it. `CaptionTrackSelector` takes uploaded subtitles in
  the song's language, else YouTube's automatic captions in that language (`xx-orig`); translated
  tracks are never used. `--lyrics-lang es` picks a language. Many videos (live versions, covers) have
  no usable captions; the console then says why and prints the chord sheet.
- **YouTube video description:** when there are no uploaded subtitles in the song's language,
  `DescriptionLyrics` looks for lyrics written in the description: the longest block of short lines,
  skipping links, hashtags, credits, promotion, section labels (`[Coro]`) and chord lines (`Am  G  C`,
  `Lam Sol Do`). `LyricsAligner` then matches its words to the automatic captions (`xx-orig`), which
  have word times but often wrong words, keeping the right text with real times. Words heard far from
  their line are taken as recognition errors. The sheet notes how many lines were not heard (their
  chords are estimated). When there are no automatic captions, or fewer than 30 % of the words match
  (another version or language), the lyrics are still shown, **without chords over them**, followed by
  the song's chords in time order, and a note says why. Priority: uploaded subtitles → description
  lyrics → automatic captions alone.
- **A file:** `.lrc` (also enhanced `<mm:ss.xx>` word times and `[offset:]`), `.srt`, `.vtt` or YouTube
  `.json3`. A plain `.txt` has no times: it is shown like untimed description lyrics, with a note.
  For a local audio file, a file with the same name next to it is used when `--lyrics` has
  no value. `lyrics <analysis.json> <file>` rebuilds the sheet from a saved analysis.

`LyricsSheetBuilder` (Core) uses the same cleaned chords as the chord sheet. With word times (automatic
captions, enhanced LRC, YouTube-style VTT) a chord goes over the word being sung; with line times only,
its position is interpolated by characters and snapped to the nearest word. A chord shown at the start
of each line is the one playing there. Pauses of 4 s or more with chords become "Instrumental" rows,
plus "Intro" and "Outro". Positions are approximate and only as good as the detected chords; check
them by ear. Lyrics are copyrighted: personal use only.

## Accuracy

Reference files: one span per line, `start end chord` in seconds, e.g. `0.00 2.35 G`.
Chords are reduced to major/minor (`G7` → `G`, `Am7` → `Am`); `dim`, `aug`, `sus` and power
chords are excluded from scoring. Accuracy = fraction of reference time with the right chord.

`evaluate` analyzes every audio file in the folder that has a reference with the same name
(`.txt` or `.lab`) and appends per-song and overall results to the CSV log, tagged with the
engine version. Do not commit the audio files.

## Engine (TemplateChordRecognizer)

1. FFmpeg → mono, 22 050 Hz, float.
2. STFT, Hann 8192 / hop 2048 (NWaves FFT), spectral peaks 60–2000 Hz.
3. Tuning offset from A = 440 Hz (weighted circular mean of peak deviations), removed before chroma.
4. 12-bin chroma from peak magnitude^0.5, averaged over ±4 frames, L2-normalized; silent frames
   (−40 dB from the loudest) are "no chord".
5. Cosine similarity with 24 harmonic templates + a flat "no chord" template, plus a 0.1 bonus for
   the chords of the key estimated from the chroma.
6. Viterbi with a stay probability of 0.95 and emission sharpness 10.
7. Tempo (onset autocorrelation) and beats (dynamic programming); chord changes within
   0.35 beat (max 250 ms) of a beat move onto it.
8. Merge equal neighbors, Krumhansl key estimate, names with sharps or flats by key.

## Measured accuracy

On GuitarSet accompaniment recordings (clean solo guitar): **78.6 %** on the players used for tuning,
**60.3 %** on players never used for tuning. Full songs with drums and vocals have not been measured.
Details, history and everything that was tried: [docs/accuracy-log.md](docs/accuracy-log.md).

To reproduce (downloads ~663 MB into `datasets/`, ignored by git):

```bash
# GuitarSet (CC BY 4.0): https://zenodo.org/records/3371780
# extract annotation.zip into datasets/guitarset/annotation and the wav files of
# audio_mono-mic.zip into datasets/guitarset/audio_mono-mic, then:
dotnet run -c Release --project tools/GuitarChords.Bench -- prepare datasets/guitarset
dotnet run -c Release --project tools/GuitarChords.Bench -- run datasets/guitarset v1 baseline
dotnet run -c Release --project tools/GuitarChords.Bench -- errors datasets/guitarset baseline
```

Choose settings on the train split only; the test split is for confirmation.

## Tests

```bash
dotnet test
```
