using System.Text;
using GuitarChords.Audio;
using GuitarChords.Cli;
using GuitarChords.Core;
using GuitarChords.Pdf;

namespace GuitarChords.WinForms;

/// <summary>
/// One window: pick a song (file or YouTube link), press Analizar, read the lyrics with chords or the
/// chord sheet, and save or copy them. Uses the same engine and formats as the console.
/// </summary>
public sealed class MainForm : Form
{
    private static readonly string[] AudioExtensions = [".mp3", ".wav", ".flac", ".ogg", ".m4a", ".aac", ".opus", ".webm", ".mp4"];
    // Timed formats first: next to an audio file they are preferred over a plain .txt.
    private static readonly string[] LyricsExtensions = [".lrc", ".srt", ".vtt", ".txt"];

    private static readonly (string Label, string? Code)[] Languages =
    [
        ("Automático", null), ("Español", "es"), ("Inglés", "en"), ("Portugués", "pt"),
        ("Italiano", "it"), ("Francés", "fr"),
    ];

    private readonly TextBox _source = new() { Dock = DockStyle.Fill, PlaceholderText = "Arrastra aquí un archivo de audio o pega un link de YouTube" };
    private readonly Button _browse = new() { Text = "Abrir archivo…", AutoSize = true };
    private readonly Button _analyze = new() { Text = "Analizar", AutoSize = true, Font = new Font(SystemFonts.MessageBoxFont!, FontStyle.Bold) };
    private readonly CheckBox _withLyrics = new() { Text = "Letra con acordes", Checked = true, AutoSize = true };
    private readonly CheckBox _analyzeOnDrop = new() { Text = "Analizar al soltar", Checked = true, AutoSize = true, Padding = new Padding(12, 0, 0, 0) };
    private readonly ComboBox _language = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120 };
    private readonly Button _lyricsFileButton = new() { Text = "Archivo de letra…", AutoSize = true };
    private readonly LinkLabel _lyricsFileLabel = new() { AutoSize = true, Text = "", Padding = new Padding(0, 6, 0, 0) };
    private readonly ProgressBar _progress = new() { Dock = DockStyle.Fill, Height = 18 };
    private readonly Label _status = new() { AutoSize = true, Padding = new Padding(0, 4, 0, 0), Text = "Listo." };
    private readonly Button _cancel = new() { Text = "Cancelar", AutoSize = true, Enabled = false };
    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill };
    private readonly RichTextBox _lyricsText = Output();
    private readonly RichTextBox _sheetText = Output();
    private readonly RichTextBox _detailText = Output();
    private readonly Button _copy = new() { Text = "Copiar", AutoSize = true, Enabled = false };
    private readonly Button _save = new() { Text = "Guardar…", AutoSize = true, Enabled = false };
    private readonly Button _saveChordPro = new() { Text = "Guardar ChordPro…", AutoSize = true, Enabled = false };
    private readonly Button _saveJson = new() { Text = "Guardar análisis…", AutoSize = true, Enabled = false };
    private readonly Button _savePdf = new() { Text = "Guardar PDF para imprimir…", AutoSize = true, Enabled = false };

    private readonly TabPage _lyricsTab = new("Letra y acordes");
    private readonly TabPage _sheetTab = new("Hoja de acordes");
    private readonly TabPage _detailTab = new("Detalle");
    private readonly TabPage _diagramsTab = new("Diagramas");
    private readonly FlowLayoutPanel _diagrams = new() { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Color.FromArgb(246, 247, 249), Padding = new Padding(6) };
    private readonly CheckBox _showEasy = new() { Text = "Mostrar también versiones fáciles (sin cejilla)", Checked = true, AutoSize = true };
    private readonly ComboBox _capo = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160 };
    private readonly Label _capoTip = new() { AutoSize = true, MaximumSize = new Size(900, 0), ForeColor = Color.DarkGreen, Padding = new Padding(0, 4, 0, 4) };

    private CancellationTokenSource? _cts;
    private string? _lyricsFile;
    private string _songName = "cancion";
    private LyricsSheet? _lyricsSheet;
    private ChordSheet? _chordSheet;
    private AnalysisDocument? _document;
    private SongAnalysis? _analysis;
    private Lyrics? _lyrics;
    private string? _lyricsNote;
    private CapoOption? _capoSuggestion;

    public MainForm()
    {
        Text = "GuitarChords – acordes de guitarra";
        MinimumSize = new Size(760, 520);
        Size = new Size(1000, 720);
        StartPosition = FormStartPosition.CenterScreen;
        AllowDrop = true;
        AcceptButton = _analyze;

        foreach (var (label, _) in Languages) _language.Items.Add(label);
        _language.SelectedIndex = 0;
        FillCapoChoices();

        _lyricsTab.Controls.Add(_lyricsText);
        _sheetTab.Controls.Add(_sheetText);
        _detailTab.Controls.Add(_detailText);
        _diagramsTab.Controls.Add(_diagrams);
        _diagramsTab.Controls.Add(DiagramsHeader());
        _tabs.TabPages.AddRange([_lyricsTab, _sheetTab, _diagramsTab, _detailTab]);
        _showEasy.CheckedChanged += (_, _) => FillDiagrams();
        FillDiagrams();

        var tips = new ToolTip();
        tips.SetToolTip(_language, "Idioma de los subtítulos de YouTube. «Automático» usa el idioma del video si YouTube lo indica.");
        tips.SetToolTip(_lyricsFileButton, "Opcional: letra con tiempos (.lrc, .srt o .vtt), o un .txt sin tiempos (la letra sale sin acordes encima). " +
                                           "Si no eliges ninguna, se usan los subtítulos o la descripción del video de YouTube.");
        tips.SetToolTip(_saveJson, "Guarda el análisis completo (JSON), que también abre la consola.");

        Controls.Add(BuildLayout());
        WireEvents();
        SetText(_lyricsText, "1. Arrastra a la ventana un archivo de audio (MP3, WAV, …) o un video de YouTube desde el\n" +
                             "   navegador (el link, la miniatura o la barra de direcciones). También puedes pegar el link.\n" +
                             "2. Pulsa «Analizar».\n\n" +
                             "Con «Letra con acordes» marcado, la letra sale de los subtítulos del video de YouTube o de\n" +
                             "la letra escrita en su descripción, o de un archivo .lrc / .srt / .vtt / .txt que elijas.\n\n" +
                             "Ctrl + rueda del ratón cambia el tamaño del texto.\n" +
                             "Uso personal: el audio y los subtítulos descargados se borran al terminar.");
    }

    private static RichTextBox Output() => new()
    {
        Dock = DockStyle.Fill,
        ReadOnly = true,
        BackColor = Color.White,
        BorderStyle = BorderStyle.None,
        WordWrap = false,
        DetectUrls = false,
        Font = new Font("Consolas", 11f),
        ScrollBars = RichTextBoxScrollBars.Both,
    };

    private TableLayoutPanel BuildLayout()
    {
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(10) };

        var sourceRow = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3 };
        sourceRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        sourceRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        sourceRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _source.Margin = new Padding(3, 5, 3, 3);
        sourceRow.Controls.Add(_source, 0, 0);
        sourceRow.Controls.Add(_browse, 1, 0);
        sourceRow.Controls.Add(_analyze, 2, 0);

        var options = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true };
        options.Controls.AddRange([
            _withLyrics,
            new Label { Text = "Idioma de la letra:", AutoSize = true, Padding = new Padding(12, 6, 0, 0) },
            _language, _lyricsFileButton, _lyricsFileLabel,
            new Label { Text = "Cejuela (capo):", AutoSize = true, Padding = new Padding(12, 6, 0, 0) },
            _capo, _analyzeOnDrop,
        ]);

        var progressRow = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3 };
        progressRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 220));
        progressRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        progressRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _progress.Margin = new Padding(3, 6, 3, 3);
        progressRow.Controls.Add(_progress, 0, 0);
        progressRow.Controls.Add(_status, 1, 0);
        progressRow.Controls.Add(_cancel, 2, 0);

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.RightToLeft };
        buttons.Controls.AddRange([_saveJson, _saveChordPro, _save, _copy, _savePdf]);

        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.Controls.Add(new Label { Text = "Canción (archivo de audio o link de YouTube):", AutoSize = true }, 0, 0);
        root.Controls.Add(sourceRow, 0, 1);
        root.Controls.Add(options, 0, 2);
        root.Controls.Add(progressRow, 0, 3);
        root.Controls.Add(_tabs, 0, 4);
        root.Controls.Add(buttons, 0, 5);
        return root;
    }

    private void WireEvents()
    {
        _browse.Click += (_, _) => BrowseAudio();
        _analyze.Click += async (_, _) => await AnalyzeAsync();
        _cancel.Click += (_, _) => _cts?.Cancel();
        _lyricsFileButton.Click += (_, _) => BrowseLyrics();
        _lyricsFileLabel.LinkClicked += (_, _) => SetLyricsFile(null);
        _withLyrics.CheckedChanged += (_, _) => UpdateOptionState();
        _capo.SelectedIndexChanged += (_, _) => { if (_analysis is not null) RenderSheets(keepTab: true); };
        _tabs.SelectedIndexChanged += (_, _) => UpdateSaveButtons();
        _copy.Click += (_, _) => CopyCurrent();
        _save.Click += (_, _) => SaveCurrent();
        _saveChordPro.Click += (_, _) => SaveChordPro();
        _saveJson.Click += (_, _) => SaveJson();
        _savePdf.Click += (_, _) => SavePdf();
        EnableDrop(this);
        FormClosing += (_, _) => _cts?.Cancel();
        Shown += async (_, _) => await CheckToolsAsync();
    }

    private async Task CheckToolsAsync()
    {
        var (ffmpeg, ytDlp) = await Task.Run(() => (FFmpegAudioSource.IsAvailable(), YtDlpAudioSource.IsAvailable()));
        var missing = new List<string>();
        if (!ffmpeg) missing.Add("FFmpeg (necesario para leer audio)");
        if (!ytDlp) missing.Add("yt-dlp (solo para links de YouTube)");
        if (missing.Count > 0) SetStatus("Falta instalar: " + string.Join("; ", missing) + ".", error: true);
    }

    // ---- drag and drop ----------------------------------------------------------------------------

    /// <summary>What a drop would give: audio file, lyrics file and/or YouTube link, or why it is unusable.</summary>
    internal sealed record DropContent(string? AudioFile, string? LyricsFile, YouTubeVideoId? Link, string? Problem)
    {
        public bool IsUsable => AudioFile is not null || LyricsFile is not null || Link is not null;
    }

    private string? _statusBeforeDrag;
    private Color _statusColorBeforeDrag;

    /// <summary>Every control accepts drops, so a file or link can be dropped anywhere in the window.</summary>
    private void EnableDrop(Control control)
    {
        control.AllowDrop = true;
        control.DragEnter += OnDragEnter;
        control.DragOver += (_, e) => e.Effect = _dragUsable ? DragDropEffects.Copy : DragDropEffects.None;
        control.DragLeave += (_, _) => EndDragFeedback();
        control.DragDrop += OnDragDrop;
        foreach (Control child in control.Controls) EnableDrop(child);
    }

    private bool _dragUsable;

    private void OnDragEnter(object? sender, DragEventArgs e)
    {
        var content = ReadDrop(e.Data);
        _dragUsable = content.IsUsable && _cts is null;
        e.Effect = _dragUsable ? DragDropEffects.Copy : DragDropEffects.None;

        _statusBeforeDrag ??= _status.Text;
        _statusColorBeforeDrag = _status.ForeColor;
        if (_cts is not null) SetStatus("Espera a que termine el análisis actual.", error: true);
        else if (!content.IsUsable) SetStatus(content.Problem ?? "Esto no es un audio, una letra ni un link de YouTube.", error: true);
        else
        {
            SetStatus("Suelta para " + Describe(content) + ".");
            _source.BackColor = Color.LightYellow;
        }
    }

    private void EndDragFeedback()
    {
        _source.BackColor = SystemColors.Window;
        if (_statusBeforeDrag is not null)
        {
            _status.Text = _statusBeforeDrag;
            _status.ForeColor = _statusColorBeforeDrag;
            _statusBeforeDrag = null;
        }
    }

    private async void OnDragDrop(object? sender, DragEventArgs e)
    {
        var content = ReadDrop(e.Data);
        EndDragFeedback();
        if (!content.IsUsable || _cts is not null) return;

        // Let the source app (Explorer, the browser) finish the drag before doing any work.
        await Task.Yield();
        Activate();

        if (content.LyricsFile is not null) SetLyricsFile(content.LyricsFile);
        if (content.AudioFile is not null) _source.Text = content.AudioFile;
        else if (content.Link is { } link) _source.Text = link.WatchUrl;

        bool newSong = content.AudioFile is not null || content.Link is not null;
        if (newSong && _analyzeOnDrop.Checked) await AnalyzeAsync();
        else SetStatus(newSong ? "Listo para analizar." : $"Letra elegida: {Path.GetFileName(content.LyricsFile)}.");
    }

    private static string Describe(DropContent c)
    {
        var parts = new List<string>();
        if (c.AudioFile is not null) parts.Add($"analizar «{Path.GetFileName(c.AudioFile)}»");
        if (c.Link is { } link) parts.Add($"analizar el video de YouTube {link.Value}");
        if (c.LyricsFile is not null) parts.Add($"usar la letra «{Path.GetFileName(c.LyricsFile)}»");
        return string.Join(" y ", parts);
    }

    /// <summary>
    /// Reads files from Explorer (audio, lyrics, or an Internet shortcut .url) and links from a browser:
    /// a dragged link, thumbnail or address bar gives the URL as UniformResourceLocatorW, text/x-moz-url,
    /// plain text or HTML, depending on the browser.
    /// </summary>
    internal static DropContent ReadDrop(IDataObject? data)
    {
        if (data is null) return new DropContent(null, null, null, null);
        string? audio = null, lyrics = null, problem = null;
        YouTubeVideoId? link = null;

        if (data.GetData(DataFormats.FileDrop) is string[] files)
        {
            foreach (var file in files)
            {
                string ext = Path.GetExtension(file).ToLowerInvariant();
                if (AudioExtensions.Contains(ext)) audio ??= file;
                else if (LyricsExtensions.Contains(ext)) lyrics ??= file;
                else if (ext == ".url" && ReadShortcut(file) is { } url && YouTubeVideoId.TryFind(url, out var id)) link ??= id;
                else problem ??= Directory.Exists(file)
                    ? "Suelta un archivo, no una carpeta."
                    : $"«{Path.GetFileName(file)}» no es un formato de audio ni de letra que se pueda leer.";
            }
            if (audio is not null || lyrics is not null || link is not null) return new DropContent(audio, lyrics, link, null);
        }

        foreach (string format in (string[])["UniformResourceLocatorW", "text/x-moz-url", DataFormats.UnicodeText,
                     DataFormats.Text, "UniformResourceLocator", DataFormats.Html])
        {
            if (ReadText(data, format) is { } text)
            {
                if (YouTubeVideoId.TryFind(text, out var id)) return new DropContent(null, null, id, null);
                if (text.Contains("://")) problem ??= "Solo se pueden usar links de videos de YouTube.";
            }
        }
        return new DropContent(null, null, null, problem);
    }

    private static string? ReadText(IDataObject data, string format)
    {
        try
        {
            if (!data.GetDataPresent(format)) return null;
            return data.GetData(format) switch
            {
                string s => s,
                MemoryStream ms => format is "UniformResourceLocator"
                    ? Encoding.Default.GetString(ms.ToArray()).TrimEnd('\0')
                    : Encoding.Unicode.GetString(ms.ToArray()).TrimEnd('\0'),
                _ => null,
            };
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException
                                      or OutOfMemoryException or ArgumentException)
        {
            return null;
        }
    }

    private static string? ReadShortcut(string path)
    {
        try
        {
            return File.ReadLines(path).FirstOrDefault(l => l.StartsWith("URL=", StringComparison.OrdinalIgnoreCase))?[4..];
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    private void BrowseAudio()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Elegir canción",
            Filter = "Audio|" + string.Join(";", AudioExtensions.Select(e => "*" + e)) + "|Todos los archivos|*.*",
        };
        if (dialog.ShowDialog(this) == DialogResult.OK) _source.Text = dialog.FileName;
    }

    private void BrowseLyrics()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Elegir letra",
            Filter = "Letra (*.lrc;*.srt;*.vtt;*.txt)|*.lrc;*.srt;*.vtt;*.txt|Todos los archivos|*.*",
        };
        if (dialog.ShowDialog(this) == DialogResult.OK) SetLyricsFile(dialog.FileName);
    }

    private void SetLyricsFile(string? path)
    {
        _lyricsFile = path;
        _lyricsFileLabel.Text = path is null ? "" : $"{Path.GetFileName(path)}  (quitar)";
        if (path is not null) _withLyrics.Checked = true;
        UpdateOptionState();
    }

    private void UpdateOptionState()
    {
        _language.Enabled = _withLyrics.Checked && _lyricsFile is null;
        _lyricsFileButton.Enabled = _withLyrics.Checked;
    }

    private string? SelectedLanguage => Languages[Math.Max(0, _language.SelectedIndex)].Code;

    private async Task AnalyzeAsync()
    {
        string input = _source.Text.Trim().Trim('"');
        if (input.Length == 0)
        {
            SetStatus("Elige un archivo de audio o pega un link de YouTube.", error: true);
            _source.Focus();
            return;
        }

        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        SetBusy(true);
        try
        {
            bool wantLyrics = _withLyrics.Checked;
            AudioBuffer buffer;
            Lyrics? lyrics = null;
            string? lyricsNote = null;

            if (File.Exists(input))
            {
                SetStatus("Leyendo el audio…", marquee: true);
                buffer = await new FFmpegAudioSource(input).LoadAsync(ct);
                _songName = Path.GetFileName(input);
                if (wantLyrics)
                {
                    string? file = _lyricsFile ?? LyricsExtensions
                        .Select(ext => Path.ChangeExtension(input, ext)).FirstOrDefault(File.Exists);
                    if (file is not null) lyrics = Lyrics.Load(file);
                    else lyricsNote = "No hay letra: para un archivo de audio elige una con «Archivo de letra…» " +
                                      "(.lrc, .srt, .vtt o .txt), o pon una con el mismo nombre junto al audio.";
                }
            }
            else if (YouTubeVideoId.TryParse(input, out var videoId))
            {
                bool captions = wantLyrics && _lyricsFile is null;
                SetStatus(captions ? "Descargando audio y subtítulos de YouTube…" : "Descargando audio de YouTube…", marquee: true);
                var youtube = new YtDlpAudioSource(videoId) { IncludeCaptions = captions, CaptionLanguage = SelectedLanguage };
                buffer = await youtube.LoadAsync(ct);
                _songName = $"{youtube.Title ?? videoId.Value} [{videoId.WatchUrl}]";
                if (wantLyrics && _lyricsFile is not null) lyrics = Lyrics.Load(_lyricsFile);
                else if (captions)
                {
                    lyrics = youtube.Lyrics;
                    if (lyrics is null) lyricsNote = "No hay letra: " + Spanish(youtube.CaptionsNote);
                }
            }
            else
            {
                SetStatus("No es un archivo que exista ni un link de YouTube válido.", error: true);
                return;
            }

            SetStatus("Analizando los acordes…");
            _progress.Style = ProgressBarStyle.Continuous;
            var progress = new Progress<double>(p => _progress.Value = (int)Math.Clamp(p * 100, 0, 100));
            var raw = await new TemplateChordRecognizer().AnalyzeAsync(buffer, progress, ct);

            string engine = "template-v" + (typeof(TemplateChordRecognizer).Assembly.GetName().Version?.ToString(3) ?? "0");
            _document = AnalysisJson.ToDocument(raw, engine, _songName);
            // Built from the saved form, exactly like the console, so both give the same sheets.
            var analysis = AnalysisJson.ToAnalysis(_document);
            ShowResults(analysis, lyrics, lyricsNote);

            string summary = $"Listo. Tonalidad: {Spanish(analysis.Key)}" +
                             (analysis.Bpm is { } bpm ? $"   Tempo: {bpm:0} BPM" : "") +
                             (lyrics is null ? "" : $"   Letra: {lyrics.Lines.Count} líneas") +
                             (lyrics is { IsTimed: false } ? " (sin acordes encima: lee el aviso)"
                                 : lyrics?.Note is not null ? " (lee el aviso)" : "") +
                             (_capoSuggestion is { } capo ? $"   Sugerencia: cejuela en el traste {capo.Fret}" : "");
            SetStatus(summary, warning: lyrics is { IsTimed: false });
        }
        catch (OperationCanceledException)
        {
            SetStatus("Cancelado.");
        }
        catch (Exception ex) when (ex is FileNotFoundException or FFmpegNotFoundException or YouTubeDownloadException
                                      or InvalidDataException or InvalidOperationException or FormatException
                                      or IOException or UnauthorizedAccessException or ArgumentException)
        {
            SetStatus("Error: " + ex.Message, error: true);
            MessageBox.Show(this, ex.Message, "No se pudo analizar", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            SetBusy(false);
            _cts.Dispose();
            _cts = null;
        }
    }

    private Control DiagramsHeader()
    {
        var header = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.TopDown, Padding = new Padding(6, 6, 6, 2), WrapContents = false };
        header.Controls.Add(new Label
        {
            AutoSize = true,
            MaximumSize = new Size(900, 0),
            Text = "Los acordes de la canción, en el orden en que aparecen. Los números son los dedos: 1 índice, 2 medio, " +
                   "3 anular, 4 meñique. ○ = cuerda al aire, × = esa cuerda no se toca. La barra azul es la cejilla " +
                   "(el índice aprieta varias cuerdas). Las cuerdas van de la 6.ª (Mi grave, a la izquierda) a la 1.ª (Mi agudo).",
        });
        header.Controls.Add(_capoTip);
        header.Controls.Add(_showEasy);
        _capoTip.Visible = false;
        return header;
    }

    private int SelectedCapo => Math.Max(0, _capo.SelectedIndex);

    /// <summary>"Sin cejuela", "Traste 1" … "Traste 7"; the suggested fret is marked.</summary>
    private void FillCapoChoices()
    {
        int selected = Math.Max(0, _capo.SelectedIndex);
        _capo.BeginUpdate();
        _capo.Items.Clear();
        _capo.Items.Add("Sin cejuela");
        for (int fret = 1; fret <= CapoAdvisor.MaxFret; fret++)
            _capo.Items.Add($"Traste {fret}{(_capoSuggestion?.Fret == fret ? " (recomendado)" : "")}");
        _capo.SelectedIndex = selected;
        _capo.EndUpdate();
    }

    /// <summary>The capo hint above the diagrams, in Spanish.</summary>
    private void UpdateCapoTip()
    {
        string text = "";
        if (SelectedCapo > 0)
            text = $"Cejuela en el traste {SelectedCapo}: los acordes y los diagramas son las posiciones que tocas; " +
                   $"la canción suena en {Spanish(_analysis?.Key)}.";
        else if (_capoSuggestion is { } s)
        {
            bool soundingFlats = CapoAdvisor.PrefersFlats(_analysis?.Key);
            bool shapeFlats = _analysis is not null && CapoAdvisor.PrefersFlats(CapoAdvisor.WithCapo(_analysis, s.Fret).Key);
            text = $"Consejo: con la cejuela (capo) en el traste {s.Fret} puedes tocar {s.ShapeNames(shapeFlats)} en lugar de " +
                   $"{s.SoundingNames(soundingFlats)} (menos cejillas). Elígela arriba, en «Cejuela (capo)».";
        }
        _capoTip.Text = text;
        _capoTip.Visible = text.Length > 0;
    }

    /// <summary>Draws the diagrams of the chords used in the song (or a hint before the first analysis).</summary>
    private void FillDiagrams()
    {
        _diagrams.SuspendLayout();
        foreach (Control c in _diagrams.Controls.Cast<Control>().ToList()) c.Dispose();
        _diagrams.Controls.Clear();

        var chords = _chordSheet is null ? [] : ChordDiagrams.UsedChords(_chordSheet);
        if (chords.Count == 0)
        {
            _diagrams.Controls.Add(new Label
            {
                AutoSize = true,
                Text = _chordSheet is null ? "Analiza una canción para ver los diagramas de sus acordes." : "No se detectaron acordes.",
                Padding = new Padding(6),
            });
        }
        int capo = _chordSheet?.Capo ?? 0;
        bool soundingFlats = CapoAdvisor.PrefersFlats(_chordSheet?.SoundingKey);
        foreach (var chord in chords)
        {
            string name = chord.ToName(_chordSheet!.UsesFlats);
            string? sounding = capo > 0 ? CapoAdvisor.Transpose(chord, capo).ToName(soundingFlats) : null;
            if (ChordShapes.For(chord) is { } shape) _diagrams.Controls.Add(new ChordDiagramView(name, shape, sounding));
            if (_showEasy.Checked && ChordShapes.EasyFor(chord) is { } easy) _diagrams.Controls.Add(new ChordDiagramView(name, easy, sounding));
        }
        _diagrams.ResumeLayout();
    }

    private void ShowResults(SongAnalysis analysis, Lyrics? lyrics, string? lyricsNote)
    {
        // A new song starts without a capo; the suggested fret is marked in the list. _analysis is set
        // afterwards so that rebuilding the list does not render the sheets twice.
        _analysis = null;
        _capoSuggestion = CapoAdvisor.Suggest(analysis);
        FillCapoChoices();
        _capo.SelectedIndex = 0;
        _analysis = analysis;
        _lyrics = lyrics;
        _lyricsNote = lyricsNote;
        RenderSheets(keepTab: false);

        var detail = new StringBuilder();
        detail.AppendLine(_songName).AppendLine();
        detail.AppendLine($"Tonalidad: {Spanish(analysis.Key)}");
        detail.AppendLine($"Tempo:     {(analysis.Bpm is { } bpm ? $"{bpm:0.#} BPM" : "no detectado")}");
        detail.AppendLine($"Afinación: {analysis.TuningOffsetCents:+0.0;-0.0;0} cents respecto de La=440");
        detail.AppendLine().AppendLine("  Inicio     Fin       Acorde  Confianza");
        bool flats = MusicalKey.TryParse(analysis.Key, out var key) && key.PrefersFlats;
        foreach (var s in analysis.Segments)
        {
            string name = s.Chord.IsNoChord ? "N.C." : s.Chord.ToName(flats);
            detail.AppendLine($"  {s.Start.TotalSeconds,7:0.00}  {s.End.TotalSeconds,7:0.00}    {name,-6}  {s.Confidence,5:0.00}");
        }
        SetText(_detailText, detail.ToString());

        _tabs.SelectedTab = _lyricsSheet is not null ? _lyricsTab : _sheetTab;
        UpdateSaveButtons();
    }

    /// <summary>Builds the chord sheet, the lyrics sheet and the diagrams for the chosen capo fret.</summary>
    private void RenderSheets(bool keepTab)
    {
        if (_analysis is null) return;
        var chordOptions = new ChordSheetOptions { Capo = SelectedCapo };

        // The diagrams have their own tab here; saved and copied text includes them as text.
        _chordSheet = ChordSheetBuilder.Build(_analysis, chordOptions);
        SetText(_sheetText, _chordSheet.ToText(_songName, diagrams: false));
        FillDiagrams();
        UpdateCapoTip();

        _lyricsSheet = _lyrics is null ? null
            : LyricsSheetBuilder.Build(_analysis, _lyrics, new LyricsSheetOptions { Chords = chordOptions });
        string notice = _lyricsSheet?.Note is { } note ? $"AVISO: {Spanish(note)}\n\n" : "";
        SetText(_lyricsText, notice + (_lyricsSheet?.ToText(_songName, diagrams: false) ??
                             (_lyricsNote ?? "No se pidió la letra. Marca «Letra con acordes» y vuelve a analizar.") +
                             "\n\nLa hoja de acordes está en la pestaña «Hoja de acordes»."));
        if (keepTab) UpdateSaveButtons();
    }

    /// <summary>Text of the selected tab for copying or saving (sheets include the text diagrams).</summary>
    private string ExportText()
    {
        if (_tabs.SelectedTab == _lyricsTab) return _lyricsSheet?.ToText(_songName) ?? _lyricsText.Text;
        if (_tabs.SelectedTab == _sheetTab) return _chordSheet?.ToText(_songName) ?? _sheetText.Text;
        if (_tabs.SelectedTab == _diagramsTab)
            return _chordSheet is null ? "" : ChordDiagrams.ToText(ChordDiagrams.UsedChords(_chordSheet), _chordSheet.UsesFlats);
        return _detailText.Text;
    }

    private void UpdateSaveButtons()
    {
        bool hasResult = _document is not null;
        _copy.Enabled = hasResult;
        _save.Enabled = hasResult && (_tabs.SelectedTab != _lyricsTab || _lyricsSheet is not null);
        _saveChordPro.Enabled = _lyricsSheet is not null;
        _saveJson.Enabled = hasResult;
        _savePdf.Enabled = hasResult;
    }

    private void CopyCurrent()
    {
        string text = ExportText();
        if (text.Length == 0) return;
        Clipboard.SetText(text);
        SetStatus("Copiado al portapapeles.");
    }

    private void SaveCurrent()
    {
        string suffix = _tabs.SelectedTab == _lyricsTab ? "letra" : _tabs.SelectedTab == _sheetTab ? "acordes"
            : _tabs.SelectedTab == _diagramsTab ? "diagramas" : "detalle";
        SaveText(ExportText().ReplaceLineEndings(Environment.NewLine), $"{SafeName()} - {suffix}.txt", "Texto (*.txt)|*.txt");
    }

    private void SaveChordPro()
    {
        if (_lyricsSheet is null) return;
        SaveText(_lyricsSheet.ToChordPro(_songName), $"{SafeName()}.cho", "ChordPro (*.cho;*.chordpro)|*.cho;*.chordpro");
    }

    /// <summary>A printable practice sheet: the lyrics sheet when there is one, else the chord sheet, with the chosen capo.</summary>
    private void SavePdf()
    {
        if (_analysis is null) return;
        using var dialog = new SaveFileDialog
        {
            FileName = $"{SafeName()}.pdf",
            Filter = "PDF tamaño carta (*.pdf)|*.pdf|PDF tamaño A4 (*.pdf)|*.pdf",
            Title = "Guardar hoja para imprimir",
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            PracticeSheetPdf.Save(dialog.FileName, _songName, _analysis, _lyrics, new PracticePdfOptions
            {
                Capo = SelectedCapo,
                EasyVersions = _showEasy.Checked,
                Paper = dialog.FilterIndex == 2 ? PaperSize.A4 : PaperSize.Letter,
            });
        }
        catch (IOException ex)
        {
            SetStatus("No se pudo guardar el PDF: " + ex.Message, error: true);
            return;
        }
        SetStatus($"Guardado: {dialog.FileName}");
        // Opened at once so it can be printed.
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(dialog.FileName) { UseShellExecute = true }); }
        catch (System.ComponentModel.Win32Exception) { }
    }

    private void SaveJson()
    {
        if (_document is null) return;
        using var dialog = new SaveFileDialog { FileName = $"{SafeName()}.json", Filter = "Análisis (*.json)|*.json" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        AnalysisJson.Save(dialog.FileName, _document);
        SetStatus($"Guardado: {dialog.FileName}");
    }

    private void SaveText(string text, string fileName, string filter)
    {
        using var dialog = new SaveFileDialog { FileName = fileName, Filter = filter };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        File.WriteAllText(dialog.FileName, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        SetStatus($"Guardado: {dialog.FileName}");
    }

    private string SafeName()
    {
        string name = _songName;
        int bracket = name.LastIndexOf(" [", StringComparison.Ordinal);
        if (bracket > 0) name = name[..bracket];
        name = Path.GetFileNameWithoutExtension(name);
        foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        return name.Length > 80 ? name[..80] : name;
    }

    private void SetBusy(bool busy)
    {
        _analyze.Enabled = _browse.Enabled = _source.Enabled = !busy;
        _withLyrics.Enabled = _lyricsFileButton.Enabled = !busy;
        _language.Enabled = !busy && _withLyrics.Checked && _lyricsFile is null;
        _cancel.Enabled = busy;
        UseWaitCursor = busy;
        if (!busy)
        {
            _progress.Style = ProgressBarStyle.Continuous;
            _progress.Value = 0;
            UpdateOptionState();
        }
    }

    private void SetStatus(string text, bool marquee = false, bool error = false, bool warning = false)
    {
        _status.Text = text;
        _status.ForeColor = error ? Color.Firebrick : warning ? Color.DarkOrange : SystemColors.ControlText;
        if (marquee) _progress.Style = ProgressBarStyle.Marquee;
    }

    private static void SetText(RichTextBox box, string text)
    {
        box.Text = text;
        box.SelectionStart = 0;
        box.ScrollToCaret();
    }

    /// <summary>Spanish wording for the key name and for the library's caption notes.</summary>
    private static string Spanish(string? text) => SpanishText.Translate(text);
}
