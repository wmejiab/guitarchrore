using System.Drawing.Drawing2D;
using GuitarChords.Core;

namespace GuitarChords.WinForms;

/// <summary>Draws one chord diagram: strings, frets, finger dots with finger numbers, barre, x / o markers.</summary>
public sealed class ChordDiagramView : Control
{
    private const int StringGap = 20;
    private const int FretGap = 26;
    private const int GridLeft = 36;
    private const int GridTop = 72;

    private static readonly Color Ink = Color.FromArgb(40, 44, 52);
    private static readonly Color Dot = Color.FromArgb(31, 94, 168);
    private static readonly Color Soft = Color.FromArgb(120, 124, 132);
    private static readonly string[] StringNames = ["E", "A", "D", "G", "B", "E"];

    private readonly ChordShape _shape;
    private readonly string _name;
    private readonly string? _sounding;

    /// <param name="sounding">With a capo: the chord this shape sounds as (shown under the name).</param>
    public ChordDiagramView(string name, ChordShape shape, string? sounding = null)
    {
        _name = name;
        _sounding = sounding;
        _shape = shape;
        DoubleBuffered = true;
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
        BackColor = Color.White;
        Size = new Size(GridLeft + StringGap * 5 + 30, GridTop + FretGap * shape.FretRows + 34);
        Margin = new Padding(8);
        AccessibleName = $"{name}{(shape.IsEasyVersion ? " (versión fácil)" : "")}{(sounding is null ? "" : $" (suena {sounding})")}";
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        using var border = new Pen(Color.FromArgb(222, 225, 230));
        g.DrawRectangle(border, 0, 0, Width - 1, Height - 1);

        int gridWidth = StringGap * 5;
        int rows = _shape.FretRows;
        int baseFret = _shape.BaseFret;

        // Title and subtitle.
        using var titleFont = new Font("Segoe UI", 14f, FontStyle.Bold);
        using var smallFont = new Font("Segoe UI", 8.5f);
        using var ink = new SolidBrush(Ink);
        using var soft = new SolidBrush(Soft);
        var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString(_name, titleFont, ink, new RectangleF(0, 4, Width, 28), center);
        string subtitle = _shape.IsEasyVersion ? "versión fácil" : _shape.IsHard ? "con cejilla" : "";
        if (_sounding is not null) subtitle = subtitle.Length == 0 ? $"suena {_sounding}" : $"{subtitle} · suena {_sounding}";
        if (subtitle.Length > 0)
        {
            using var subBrush = new SolidBrush(_shape.IsEasyVersion ? Color.SeaGreen : _shape.IsHard ? Color.DarkOrange : Color.DimGray);
            g.DrawString(subtitle, smallFont, subBrush, new RectangleF(0, 30, Width, 16), center);
        }

        // x / o above each string.
        using var markFont = new Font("Segoe UI", 10f, FontStyle.Bold);
        for (int s = 0; s < 6; s++)
        {
            string mark = _shape.Frets[s] switch { -1 => "×", 0 => "○", _ => "" };
            if (mark.Length > 0)
                g.DrawString(mark, markFont, _shape.Frets[s] < 0 ? soft : ink,
                    new RectangleF(GridLeft + s * StringGap - 10, GridTop - 22, 20, 18), center);
        }

        // Grid: nut (or a thin top line with the fret number), frets and strings.
        using var line = new Pen(Ink, 1.2f);
        for (int r = 0; r <= rows; r++)
            g.DrawLine(line, GridLeft, GridTop + r * FretGap, GridLeft + gridWidth, GridTop + r * FretGap);
        for (int s = 0; s < 6; s++)
            g.DrawLine(line, GridLeft + s * StringGap, GridTop, GridLeft + s * StringGap, GridTop + rows * FretGap);
        if (baseFret == 1)
        {
            using var nut = new SolidBrush(Ink);
            g.FillRectangle(nut, GridLeft - 1, GridTop - 4, gridWidth + 2, 5);
        }
        else
        {
            g.DrawString($"{baseFret}fr", smallFont, ink, new RectangleF(0, GridTop, GridLeft - 4, FretGap),
                new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center });
        }

        // Barre, then the finger dots.
        using var dot = new SolidBrush(Dot);
        using var fingerFont = new Font("Segoe UI", 8.5f, FontStyle.Bold);
        const int d = 16;
        if (_shape.Barre is { } barre)
        {
            float y = GridTop + (barre.Fret - baseFret + 0.5f) * FretGap - d / 2f;
            float x1 = GridLeft + barre.From * StringGap - d / 2f;
            float x2 = GridLeft + barre.To * StringGap + d / 2f;
            using var path = Rounded(new RectangleF(x1, y, x2 - x1, d), d / 2f);
            g.FillPath(dot, path);
            g.DrawString("1", fingerFont, Brushes.White, new RectangleF(x1, y, x2 - x1, d), center);
        }
        for (int s = 0; s < 6; s++)
        {
            int fret = _shape.Frets[s];
            if (fret <= 0) continue;
            if (_shape.Barre is { } b && b.Fret == fret && s >= b.From && s <= b.To && _shape.Fingers[s] == 1) continue;
            var rect = new RectangleF(GridLeft + s * StringGap - d / 2f, GridTop + (fret - baseFret + 0.5f) * FretGap - d / 2f, d, d);
            g.FillEllipse(dot, rect);
            g.DrawString(_shape.Fingers[s].ToString(), fingerFont, Brushes.White, rect, center);
        }

        // String names under the grid.
        for (int s = 0; s < 6; s++)
            g.DrawString(StringNames[s], smallFont, soft,
                new RectangleF(GridLeft + s * StringGap - 10, GridTop + rows * FretGap + 4, 20, 16), center);
    }

    private static GraphicsPath Rounded(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        float dia = radius * 2;
        path.AddArc(r.X, r.Y, dia, dia, 90, 180);
        path.AddArc(r.Right - dia, r.Y, dia, dia, 270, 180);
        path.CloseFigure();
        return path;
    }
}
