using System.Globalization;
using GuitarChords.Core;
using PdfSharp;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;

namespace GuitarChords.Pdf;

public enum PaperSize { Letter, A4 }

public sealed record PracticePdfOptions
{
    public PaperSize Paper { get; init; } = PaperSize.Letter;

    /// <summary>Capo fret: chords and diagrams are the shapes played with the capo (0 = none).</summary>
    public int Capo { get; init; }

    /// <summary>Also draw the four-string version of barre chords.</summary>
    public bool EasyVersions { get; init; } = true;

    /// <summary>Size of the lyrics in points (chords are a little smaller, in bold).</summary>
    public double LyricsFontSize { get; init; } = 13;
}

/// <summary>
/// A printable practice sheet (Spanish): song details, the diagrams of the chords used, then the lyrics
/// with each chord above its word (or the bars of the chord sheet when there are no lyrics).
/// </summary>
public static class PracticeSheetPdf
{
    private const string Family = "Arial";
    private static readonly XColor ChordColor = XColor.FromArgb(25, 85, 170);
    private static readonly XColor Gray = XColor.FromArgb(120, 120, 120);
    private static readonly XColor Ink = XColor.FromArgb(30, 30, 30);
    private static readonly XColor Green = XColor.FromArgb(25, 110, 60);
    private static readonly XColor Orange = XColor.FromArgb(200, 110, 20);
    private static readonly XColor NoteBack = XColor.FromArgb(255, 246, 214);

    static PracticeSheetPdf()
    {
        if (OperatingSystem.IsWindows()) GlobalFontSettings.UseWindowsFontsUnderWindows = true;
    }

    public static void Save(string path, string? title, SongAnalysis analysis, Lyrics? lyrics, PracticePdfOptions? options = null) =>
        File.WriteAllBytes(path, Create(title, analysis, lyrics, options));

    public static byte[] Create(string? title, SongAnalysis analysis, Lyrics? lyrics, PracticePdfOptions? options = null)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("PDF sheets use the Windows fonts and can only be made on Windows.");
        var o = options ?? new PracticePdfOptions();
        var chordOptions = new ChordSheetOptions { Capo = o.Capo, SuggestCapo = false };
        var chordSheet = ChordSheetBuilder.Build(analysis, chordOptions);
        var lyricsSheet = lyrics is null ? null
            : LyricsSheetBuilder.Build(analysis, lyrics, new LyricsSheetOptions { Chords = chordOptions });

        var (name, link) = SplitTitle(title);
        using var document = new PdfDocument();
        document.Info.Title = name;
        document.Info.Creator = "GuitarChords";
        var writer = new Writer(document, o.Paper);

        Header(writer, name, link, analysis, o.Capo, chordSheet);
        Diagrams(writer, chordSheet, o);

        if (lyricsSheet is { IsTimed: true }) LyricsRows(writer, lyricsSheet, o, withChords: true);
        else if (lyricsSheet is not null)
        {
            LyricsRows(writer, lyricsSheet, o, withChords: false);
            writer.Space(10);
            Bars(writer, chordSheet, "Acordes de la canción, en orden (sin colocar sobre la letra)");
        }
        else Bars(writer, chordSheet, "Acordes de la canción");

        writer.Finish(name);
        using var stream = new MemoryStream();
        document.Save(stream, closeStream: false);
        return stream.ToArray();
    }

    /// <summary>"Song [https://…]" → ("Song", "https://…").</summary>
    internal static (string Name, string? Link) SplitTitle(string? title)
    {
        if (string.IsNullOrWhiteSpace(title)) return ("Canción", null);
        int bracket = title.LastIndexOf(" [", StringComparison.Ordinal);
        if (bracket > 0 && title.EndsWith(']')) return (title[..bracket], title[(bracket + 2)..^1]);
        return (title, null);
    }

    // ---- header ----------------------------------------------------------------------------------

    private static void Header(Writer w, string name, string? link, SongAnalysis analysis, int capo, ChordSheet sheet)
    {
        w.Paragraph(name, w.Font(20, XFontStyleEx.Bold), Ink);
        if (link is not null) w.Paragraph(link, w.Font(8), Gray);
        w.Space(4);

        var parts = new List<string> { $"Tonalidad: {SpanishText.Translate(analysis.Key)}" };
        if (analysis.Bpm is { } bpm) parts.Add(string.Create(CultureInfo.InvariantCulture, $"Tempo: {bpm:0} BPM"));
        if (Math.Abs(analysis.TuningOffsetCents) >= 5)
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"Afinación: {analysis.TuningOffsetCents:+0;-0} cents respecto de La=440"));
        w.Paragraph(string.Join("  ·  ", parts), w.Font(11), Ink);

        if (capo > 0)
        {
            w.Paragraph($"Cejuela (capo) en el traste {capo}: los acordes y los diagramas son las posiciones que tocas; " +
                        $"la canción suena en {SpanishText.Translate(analysis.Key)}.", w.Font(11, XFontStyleEx.Bold), Green);
        }
        else if (CapoAdvisor.Suggest(analysis) is { } s)
        {
            bool shapeFlats = CapoAdvisor.PrefersFlats(CapoAdvisor.WithCapo(analysis, s.Fret).Key);
            w.Paragraph($"Consejo: con la cejuela (capo) en el traste {s.Fret} puedes tocar {s.ShapeNames(shapeFlats)} " +
                        $"en lugar de {s.SoundingNames(sheet.UsesFlats)} (menos cejillas).", w.Font(10.5), Green);
        }
        w.Space(8);
    }

    // ---- chord diagrams --------------------------------------------------------------------------

    private const double CardWidth = 64, StringGap = 8.5, FretGap = 11;

    private static void Diagrams(Writer w, ChordSheet sheet, PracticePdfOptions o)
    {
        var cards = new List<(string Name, ChordShape Shape, string? Sounding)>();
        bool soundingFlats = CapoAdvisor.PrefersFlats(sheet.SoundingKey);
        foreach (var chord in ChordDiagrams.UsedChords(sheet))
        {
            string name = chord.ToName(sheet.UsesFlats);
            string? sounding = o.Capo > 0 ? CapoAdvisor.Transpose(chord, o.Capo).ToName(soundingFlats) : null;
            if (ChordShapes.For(chord) is { } shape) cards.Add((name, shape, sounding));
            if (o.EasyVersions && ChordShapes.EasyFor(chord) is { } easy) cards.Add((name, easy, sounding));
        }
        if (cards.Count == 0) return;

        w.Paragraph("Posiciones de los acordes  (números = dedos: 1 índice, 2 medio, 3 anular, 4 meñique;  " +
                    "○ cuerda al aire, × no se toca; la barra es la cejilla)", w.Font(8.5), Gray);
        w.Space(3);

        int perRow = Math.Max(1, (int)(w.Width / CardWidth));
        for (int start = 0; start < cards.Count; start += perRow)
        {
            var row = cards.Skip(start).Take(perRow).ToList();
            double height = row.Max(c => CardHeight(c.Shape));
            w.EnsureSpace(height);
            for (int i = 0; i < row.Count; i++)
                DrawDiagram(w.Graphics, w.Left + i * CardWidth, w.Y, row[i].Name, row[i].Shape, row[i].Sounding, w);
            w.Y += height;
        }
        w.Space(10);
    }

    private static double CardHeight(ChordShape shape) => 44 + FretGap * shape.FretRows + 8;

    private static void DrawDiagram(XGraphics g, double x, double y, string name, ChordShape shape, string? sounding, Writer w)
    {
        var ink = new XSolidBrush(Ink);
        var pen = new XPen(Ink, 0.7);
        double gridLeft = x + (CardWidth - StringGap * 5) / 2 + 2;
        double gridTop = y + 40;

        g.DrawString(name, w.Font(12, XFontStyleEx.Bold), ink, new XRect(x, y, CardWidth, 14), XStringFormats.TopCenter);
        string subtitle = shape.IsEasyVersion ? "fácil" : shape.IsHard ? "con cejilla" : "";
        if (sounding is not null) subtitle = subtitle.Length == 0 ? $"suena {sounding}" : $"{subtitle} · suena {sounding}";
        if (subtitle.Length > 0)
        {
            var color = shape.IsEasyVersion ? Green : shape.IsHard ? Orange : Gray;
            g.DrawString(subtitle, w.Font(6.5), new XSolidBrush(color), new XRect(x, y + 15, CardWidth, 9), XStringFormats.TopCenter);
        }

        // × / ○ above the strings.
        for (int s = 0; s < ChordShape.Strings; s++)
        {
            double sx = gridLeft + s * StringGap;
            if (shape.Frets[s] < 0)
            {
                g.DrawLine(pen, sx - 2.2, gridTop - 8.5, sx + 2.2, gridTop - 4.1);
                g.DrawLine(pen, sx - 2.2, gridTop - 4.1, sx + 2.2, gridTop - 8.5);
            }
            else if (shape.Frets[s] == 0) g.DrawEllipse(pen, sx - 2.4, gridTop - 8.7, 4.8, 4.8);
        }

        int rows = shape.FretRows, baseFret = shape.BaseFret;
        double gridWidth = StringGap * 5, gridHeight = FretGap * rows;
        for (int s = 0; s < ChordShape.Strings; s++)
            g.DrawLine(pen, gridLeft + s * StringGap, gridTop, gridLeft + s * StringGap, gridTop + gridHeight);
        for (int f = 0; f <= rows; f++)
            g.DrawLine(pen, gridLeft, gridTop + f * FretGap, gridLeft + gridWidth, gridTop + f * FretGap);
        if (baseFret == 1) g.DrawRectangle(ink, gridLeft - 0.4, gridTop - 2.2, gridWidth + 0.8, 2.6);
        else
            g.DrawString($"{baseFret}fr", w.Font(6.5), ink, new XRect(gridLeft - 17, gridTop + 2, 14, 9), XStringFormats.TopRight);

        var dot = new XSolidBrush(ChordColor);
        var white = XBrushes.White;
        var fingerFont = w.Font(6, XFontStyleEx.Bold);
        if (shape.Barre is { } barre)
        {
            double by = gridTop + (barre.Fret - baseFret + 0.5) * FretGap;
            g.DrawRoundedRectangle(dot, gridLeft + barre.From * StringGap - 3.3, by - 3.3,
                (barre.To - barre.From) * StringGap + 6.6, 6.6, 6.6, 6.6);
        }
        for (int s = 0; s < ChordShape.Strings; s++)
        {
            int fret = shape.Frets[s];
            if (fret <= 0) continue;
            double cx = gridLeft + s * StringGap, cy = gridTop + (fret - baseFret + 0.5) * FretGap;
            bool onBarre = shape.Barre is { } b && fret == b.Fret && s >= b.From && s <= b.To && shape.Fingers[s] == 1;
            if (!onBarre) g.DrawEllipse(dot, cx - 3.3, cy - 3.3, 6.6, 6.6);
            if (shape.Fingers[s] > 0 && (!onBarre || s == shape.Barre!.From))
                g.DrawString(shape.Fingers[s].ToString(CultureInfo.InvariantCulture), fingerFont, white,
                    new XRect(cx - 3.3, cy - 3.3, 6.6, 6.6), XStringFormats.Center);
        }
    }

    // ---- lyrics ----------------------------------------------------------------------------------

    private const double Gutter = 30;

    private static void LyricsRows(Writer w, LyricsSheet sheet, PracticePdfOptions o, bool withChords)
    {
        if (sheet.Note is { } note)
        {
            w.NoteBox("Aviso: " + SpanishText.Translate(note), w.Font(9.5));
            w.Space(8);
        }

        var lyricFont = w.Font(o.LyricsFontSize);
        var chordFont = w.Font(o.LyricsFontSize - 1, XFontStyleEx.Bold);
        var labelFont = w.Font(o.LyricsFontSize - 1.5, XFontStyleEx.Italic);
        var stampFont = w.Font(7);
        double lyricHeight = o.LyricsFontSize * 1.25, chordHeight = (o.LyricsFontSize - 1) * 1.2;
        double stanzaGap = o.LyricsFontSize * 0.7;

        // Group rows into stanzas so a stanza is not split across pages when it fits on one.
        var stanzas = new List<List<LyricsSheetRow>>();
        foreach (var row in sheet.Rows)
        {
            if (stanzas.Count == 0 || row.StartsStanza) stanzas.Add([]);
            stanzas[^1].Add(row);
        }

        double RowHeight(LyricsSheetRow r) =>
            r.Label is not null ? chordHeight + 3 : (withChords && r.Chords.Count > 0 ? chordHeight : 0) + lyricHeight;

        bool first = true;
        foreach (var stanza in stanzas)
        {
            double height = stanza.Sum(RowHeight) + (first ? 0 : stanzaGap);
            if (height <= w.BodyHeight) w.EnsureSpace(height);
            if (!first) w.Y += stanzaGap;
            first = false;

            foreach (var row in stanza)
            {
                w.EnsureSpace(RowHeight(row));
                double x = w.Left + (withChords ? Gutter : 0);
                if (withChords)
                    w.Graphics.DrawString($"{(int)row.Start.TotalMinutes}:{row.Start.Seconds:00}", stampFont,
                        new XSolidBrush(Gray), w.Left, w.Y + (row.Label is null && row.Chords.Count > 0 ? 2 : 3), XStringFormats.TopLeft);

                if (row.Label is not null)
                {
                    string label = SpanishText.Label(row.Label) + ":";
                    w.Graphics.DrawString(label, labelFont, new XSolidBrush(Gray), x, w.Y, XStringFormats.TopLeft);
                    double cx = x + w.Graphics.MeasureString(label, labelFont).Width + 10;
                    foreach (var chord in row.Chords)
                    {
                        if (cx > w.Left + w.Width - 20) break;
                        w.Graphics.DrawString(chord.Name, chordFont, new XSolidBrush(ChordColor), cx, w.Y, XStringFormats.TopLeft);
                        cx += w.Graphics.MeasureString(chord.Name, chordFont).Width + 12;
                    }
                    w.Y += chordHeight + 3;
                    continue;
                }

                // Lines too wide for the page get a smaller font.
                double available = w.Left + w.Width - x;
                var font = lyricFont;
                var cFont = chordFont;
                double textWidth = w.Graphics.MeasureString(row.Text, font).Width;
                if (textWidth > available)
                {
                    double size = Math.Max(8, o.LyricsFontSize * available / textWidth);
                    font = w.Font(size);
                    cFont = w.Font(size - 1, XFontStyleEx.Bold);
                }

                if (withChords && row.Chords.Count > 0)
                {
                    double minX = x;
                    foreach (var chord in row.Chords.OrderBy(c => c.Column))
                    {
                        double cx = x + ColumnX(w.Graphics, row.Text, chord.Column, font);
                        cx = Math.Max(cx, minX);
                        w.Graphics.DrawString(chord.Name, cFont, new XSolidBrush(ChordColor), cx, w.Y, XStringFormats.TopLeft);
                        minX = cx + w.Graphics.MeasureString(chord.Name, cFont).Width + 5;
                    }
                    w.Y += chordHeight;
                }
                w.Graphics.DrawString(row.Text, font, new XSolidBrush(Ink), x, w.Y, XStringFormats.TopLeft);
                w.Y += lyricHeight;
            }
        }
    }

    /// <summary>Horizontal position of a character column of <paramref name="text"/> (past the end: by spaces).</summary>
    private static double ColumnX(XGraphics g, string text, int column, XFont font)
    {
        if (column <= 0) return 0;
        if (column <= text.Length) return g.MeasureString(text[..column], font).Width;
        double space = g.MeasureString("n n", font).Width - g.MeasureString("nn", font).Width;
        return g.MeasureString(text, font).Width + (column - text.Length) * space;
    }

    // ---- chord sheet bars ------------------------------------------------------------------------

    private static void Bars(Writer w, ChordSheet sheet, string heading)
    {
        w.Paragraph(heading, w.Font(11, XFontStyleEx.Bold), Ink);
        w.Paragraph($"{sheet.BeatsPerBar} tiempos por compás; «.» = sigue el acorde anterior; N.C. = sin acorde", w.Font(8.5), Gray);
        w.Space(4);
        if (sheet.Lines.Count == 0)
        {
            w.Paragraph("(no se detectaron acordes)", w.Font(11), Gray);
            return;
        }

        var chordFont = w.Font(12, XFontStyleEx.Bold);
        var stampFont = w.Font(7);
        var pen = new XPen(Gray, 0.6);
        double rowHeight = 20;
        int barsPerLine = Math.Max(1, sheet.Lines.Max(l => l.Bars.Count));
        double cell = (w.Width - Gutter) / barsPerLine;
        foreach (var line in sheet.Lines)
        {
            w.EnsureSpace(rowHeight);
            w.Graphics.DrawString($"{(int)line.Start.TotalMinutes}:{line.Start.Seconds:00}", stampFont, new XSolidBrush(Gray),
                w.Left, w.Y + 5, XStringFormats.TopLeft);
            for (int i = 0; i < line.Bars.Count; i++)
            {
                double x = w.Left + Gutter + i * cell;
                w.Graphics.DrawLine(pen, x, w.Y + 1, x, w.Y + rowHeight - 3);
                w.Graphics.DrawString(BarText(line.Bars[i], sheet.UsesFlats), chordFont, new XSolidBrush(ChordColor),
                    x + 6, w.Y + 2, XStringFormats.TopLeft);
            }
            double end = w.Left + Gutter + line.Bars.Count * cell;
            w.Graphics.DrawLine(pen, end, w.Y + 1, end, w.Y + rowHeight - 3);
            w.Y += rowHeight;
        }
    }

    private static string BarText(SheetBar bar, bool flats)
    {
        string Name(Chord c) => c.IsNoChord ? "N.C." : c.ToName(flats);
        if (bar.Beats.Distinct().Count() == 1) return Name(bar.Beats[0]);
        return string.Join(" ", bar.Beats.Select((c, i) => i > 0 && c == bar.Beats[i - 1] ? "." : Name(c)));
    }

    // ---- page writer -----------------------------------------------------------------------------

    /// <summary>Keeps the current page, the vertical position and page breaks.</summary>
    private sealed class Writer(PdfDocument document, PaperSize paper)
    {
        private const double Margin = 40, FooterSpace = 22;
        private readonly Dictionary<(double, XFontStyleEx), XFont> _fonts = new();
        private PdfPage? _page;
        private XGraphics? _graphics;

        public double Y { get; set; }
        public double Left => Margin;
        public double Width => PageWidth - 2 * Margin;
        public double BodyHeight => PageHeight - 2 * Margin - FooterSpace;
        private double PageWidth => paper == PaperSize.A4 ? 595.28 : 612;
        private double PageHeight => paper == PaperSize.A4 ? 841.89 : 792;
        private double Bottom => PageHeight - Margin - FooterSpace;

        public XGraphics Graphics
        {
            get
            {
                if (_graphics is null) NewPage();
                return _graphics!;
            }
        }

        public XFont Font(double size, XFontStyleEx style = XFontStyleEx.Regular)
        {
            if (!_fonts.TryGetValue((size, style), out var font))
                _fonts[(size, style)] = font = new XFont(Family, size, style, new XPdfFontOptions(PdfFontEncoding.Unicode));
            return font;
        }

        public void NewPage()
        {
            _graphics?.Dispose();
            _page = document.AddPage();
            _page.Size = paper == PaperSize.A4 ? PageSize.A4 : PageSize.Letter;
            _graphics = XGraphics.FromPdfPage(_page);
            Y = Margin;
        }

        public void EnsureSpace(double height)
        {
            if (_graphics is null || Y + height > Bottom) NewPage();
        }

        public void Space(double height) => Y += height;

        /// <summary>Text wrapped to the page width.</summary>
        public void Paragraph(string text, XFont font, XColor color)
        {
            var brush = new XSolidBrush(color);
            double lineHeight = font.Size * 1.3;
            foreach (var line in Wrap(text, font, Width))
            {
                EnsureSpace(lineHeight);
                Graphics.DrawString(line, font, brush, Left, Y, XStringFormats.TopLeft);
                Y += lineHeight;
            }
        }

        /// <summary>Text in a light yellow box (for notes the reader must see).</summary>
        public void NoteBox(string text, XFont font)
        {
            double lineHeight = font.Size * 1.3, pad = 6;
            var lines = Wrap(text, font, Width - 2 * pad);
            double height = lines.Count * lineHeight + 2 * pad;
            EnsureSpace(height);
            Graphics.DrawRectangle(new XPen(Orange, 0.8), new XSolidBrush(NoteBack), Left, Y, Width, height);
            double y = Y + pad;
            foreach (var line in lines)
            {
                Graphics.DrawString(line, font, new XSolidBrush(Ink), Left + pad, y, XStringFormats.TopLeft);
                y += lineHeight;
            }
            Y += height;
        }

        private List<string> Wrap(string text, XFont font, double width)
        {
            var lines = new List<string>();
            string current = "";
            foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                string candidate = current.Length == 0 ? word : current + " " + word;
                if (current.Length > 0 && Graphics.MeasureString(candidate, font).Width > width)
                {
                    lines.Add(current);
                    current = word;
                }
                else current = candidate;
            }
            if (current.Length > 0) lines.Add(current);
            return lines;
        }

        /// <summary>Closes the last page and writes the footer ("Página 1 de 2") on every page.</summary>
        public void Finish(string title)
        {
            if (_graphics is null) NewPage();
            _graphics!.Dispose();
            _graphics = null;
            var font = Font(7);
            var brush = new XSolidBrush(Gray);
            for (int i = 0; i < document.PageCount; i++)
            {
                using var g = XGraphics.FromPdfPage(document.Pages[i], XGraphicsPdfPageOptions.Append);
                double y = PageHeight - Margin;
                string left = $"{title}  ·  GuitarChords: acordes detectados automáticamente, compruébalos de oído. Uso personal.";
                if (g.MeasureString(left, font).Width > Width - 70) left = left[..Math.Min(left.Length, 90)] + "…";
                g.DrawString(left, font, brush, Left, y, XStringFormats.BottomLeft);
                g.DrawString($"Página {i + 1} de {document.PageCount}", font, brush, Left + Width, y, XStringFormats.BottomRight);
            }
        }
    }
}
