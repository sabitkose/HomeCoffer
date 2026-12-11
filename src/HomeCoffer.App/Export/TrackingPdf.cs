using System.Text;
using Avalonia.Platform;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.App.ViewModels;
using HomeCoffer.Domain.Tracking;
using SkiaSharp;

namespace HomeCoffer.App.Export;

/// <summary>
/// One budget year on A4 landscape pages. The column header repeats on every page; a cell's status is a fill and the same
/// icon the screen uses, so a black-and-white print still reads.
/// </summary>
internal sealed class TrackingPdf : IDisposable
{
    private const float PageWidth = 842, PageHeight = 595, Margin = 24;
    private const float LabelWidth = 150, RowHeight = 15, TotalHeight = 20, FontSize = 7.5f;
    private const float ColumnWidth = (PageWidth - (2 * Margin) - LabelWidth) / 13;

    private const string IconPlanned = "M12,4 A8,8 0 1 1 11.99,4 Z";
    private const string IconRealized = "M5,12.5 L10,17 L19,7";
    private const string IconOverdue = "M12,3 A9,9 0 1 1 11.99,3 Z M12,7 L12,12 L15,14";
    private const string IconAdverse = "M12,3 L2,21 L22,21 Z M12,10 L12,15 M12,18 L12,18.01";

    private readonly SKDocument _document;
    private readonly SKTypeface _regular = Typeface("Inter-Regular");
    private readonly SKTypeface _bold = Typeface("Inter-Bold");
    private readonly TrackingTable _table;
    private SKCanvas? _canvas;
    private float _y;
    private int _page;

    private TrackingPdf(Stream output, TrackingTable table)
    {
        _document = SKDocument.CreatePdf(output);
        _table = table;
    }

    public static void Write(Stream output, TrackingTable table, string title)
    {
        using var pdf = new TrackingPdf(output, table);
        pdf.Draw(title);
    }

    public void Dispose()
    {
        _document.Dispose();
        _regular.Dispose();
        _bold.Dispose();
    }

    private static SKTypeface Typeface(string name)
    {
        // Not the static AssetLoader: that one needs a running Avalonia platform, which tests do not have.
        using var font = new StandardAssetLoader().Open(new Uri($"avares://Avalonia.Fonts.Inter/Assets/{name}.ttf"));
        return SKTypeface.FromStream(font) ?? SKTypeface.Default;
    }

    private void Draw(string title)
    {
        NewPage(title);
        foreach (var row in _table.Rows)
        {
            // A heading never ends a page: it needs room for the line under it too.
            Room(row is LineRowViewModel ? RowHeight : 2 * RowHeight, title);
            switch (row)
            {
                case SectionRowViewModel section:
                    Heading(section.Title);
                    break;
                case NoteSectionRowViewModel note:
                    Heading($"{note.Title}  ({note.Note})");
                    break;
                case SubheadingRowViewModel heading:
                    Heading(heading.Title);
                    break;
                case LineRowViewModel line:
                    Line(line);
                    break;
            }
        }

        Room((_table.Totals.Count * TotalHeight) + 6, title);
        _y += 6;
        foreach (var total in _table.Totals)
        {
            Total(total);
        }

        _document.EndPage();
        _document.Close();
    }

    private void Room(float height, string title)
    {
        if (_y + height > PageHeight - Margin - 12)
        {
            _document.EndPage();
            NewPage(title);
        }
    }

    private void NewPage(string title)
    {
        _canvas = _document.BeginPage(PageWidth, PageHeight);
        _page++;
        Text(title, Margin, Margin + 12, 220, _bold, 13);
        var x = Margin + 230;
        x = Legend(x, IconPlanned, Fill(CellStatus.Planned), Strings.Legend_Planned);
        x = Legend(x, IconRealized, Fill(CellStatus.Realized), Strings.Legend_Realized);
        x = Legend(x, IconOverdue, Fill(CellStatus.Overdue), Strings.Legend_Overdue);
        Legend(x, IconAdverse, SKColors.White, Strings.Legend_Adverse);
        TextRight(_page.ToString(System.Globalization.CultureInfo.CurrentCulture), PageWidth - Margin, PageHeight - Margin + 8, 40, _regular);

        _y = Margin + 24;
        Box(Margin, _y, PageWidth - (2 * Margin), RowHeight, new SKColor(0xE5, 0xE7, 0xEB));
        Text(Strings.Column_Item, Margin + 4, _y + 10.5f, LabelWidth - 8, _bold, FontSize);
        for (var i = 0; i < _table.MonthHeaders.Count; i++)
        {
            TextRight(_table.MonthHeaders[i], ColumnRight(i) - 3, _y + 10.5f, ColumnWidth - 4, _bold);
        }

        TextRight(Strings.Column_Annual, ColumnRight(12) - 3, _y + 10.5f, ColumnWidth - 4, _bold);
        _y += RowHeight;
    }

    private float Legend(float x, string icon, SKColor fill, string label)
    {
        Box(x, Margin + 3, 11, 11, fill);
        Icon(icon, x + 1.5f, Margin + 4.5f);
        Text(label, x + 15, Margin + 11.5f, 110, _regular, FontSize);
        using var font = new SKFont(_regular, FontSize);
        return x + 15 + font.MeasureText(label) + 14;
    }

    private void Heading(string title)
    {
        Text(title, Margin + 4, _y + 11, PageWidth - (2 * Margin) - 8, _bold, FontSize);
        _y += RowHeight;
        Rule();
    }

    private void Line(LineRowViewModel line)
    {
        var face = line.IsGroup ? _bold : _regular;
        var indent = 4 + (line.Depth * 9);
        Text(line.Label, Margin + indent, _y + 10.5f, LabelWidth - indent - 4, face, FontSize);
        for (var i = 0; i < line.Cells.Count; i++)
        {
            var cell = line.Cells[i];
            var left = ColumnRight(i) - ColumnWidth;
            if (cell.Status != CellStatus.Empty)
            {
                Box(left + 0.5f, _y + 0.5f, ColumnWidth - 1, RowHeight - 1, Fill(cell.Status));
                Icon(cell.IsAdverse ? IconAdverse : cell.Status switch
                {
                    CellStatus.Planned => IconPlanned,
                    CellStatus.Overdue => IconOverdue,
                    _ => IconRealized,
                }, left + 1.5f, _y + 4);
            }

            TextRight(cell.Text, ColumnRight(i) - 3, _y + 10.5f, ColumnWidth - 13, face);
        }

        TextRight(line.AnnualText, ColumnRight(12) - 3, _y + 10.5f, ColumnWidth - 4, _bold);
        _y += RowHeight;
        Rule();
    }

    private void Total(TotalRowViewModel total)
    {
        Text(total.Label, Margin + 4, _y + 9, LabelWidth - 8, _bold, FontSize);
        for (var i = 0; i < total.Cells.Count; i++)
        {
            var cell = total.Cells[i];
            TextRight(cell.Text, ColumnRight(i) - 3, _y + 9, ColumnWidth - 4, _bold);
            if (cell.HasPotential)
            {
                // As on screen: the main figure includes potential amounts, today's figure sits under it.
                TextRight(cell.NowText, ColumnRight(i) - 3, _y + 17, ColumnWidth - 4, _regular, 6);
            }
        }

        TextRight(total.AnnualText, ColumnRight(12) - 3, _y + 9, ColumnWidth - 4, _bold);
        _y += TotalHeight;
        Rule();
    }

    private static float ColumnRight(int index) => Margin + LabelWidth + ((index + 1) * ColumnWidth);

    private static SKColor Fill(CellStatus status) => status switch
    {
        CellStatus.Planned => new SKColor(0xFE, 0xF3, 0xC7),
        CellStatus.Realized => new SKColor(0xDC, 0xFC, 0xE7),
        CellStatus.Overdue => new SKColor(0xFE, 0xE2, 0xE2),
        _ => SKColors.White,
    };

    private void Rule() => Box(Margin, _y - 0.25f, PageWidth - (2 * Margin), 0.5f, new SKColor(0xD1, 0xD5, 0xDB));

    private void Box(float x, float y, float width, float height, SKColor color)
    {
        using var paint = new SKPaint { Color = color };
        _canvas!.DrawRect(x, y, width, height, paint);
    }

    /// <summary>A screen icon (24×24 stroke geometry) drawn 7 points wide.</summary>
    private void Icon(string geometry, float x, float y)
    {
        using var path = SKPath.ParseSvgPathData(geometry);
        using var paint = new SKPaint
        {
            Color = SKColors.Black,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 2.2f,
            StrokeCap = SKStrokeCap.Round,
            IsAntialias = true,
        };
        _canvas!.Save();
        _canvas.Translate(x, y);
        _canvas.Scale(7f / 24);
        _canvas.DrawPath(path, paint);
        _canvas.Restore();
    }

    private void TextRight(string text, float right, float baseline, float width, SKTypeface face, float size = FontSize) =>
        Draw(text, right, baseline, width, face, size, isAmount: true);

    private void Text(string text, float x, float baseline, float width, SKTypeface face, float size) =>
        Draw(text, x, baseline, width, face, size, isAmount: false);

    /// <summary>
    /// A text kept inside <paramref name="width"/>. A right-aligned figure or header shrinks as far as it must: an amount is
    /// never cut. A left-aligned name shrinks a little, then is cut with an ellipsis.
    /// </summary>
    private void Draw(string text, float x, float baseline, float width, SKTypeface face, float size, bool isAmount)
    {
        if (text.Length == 0)
        {
            return;
        }

        var fallbacks = new List<SKTypeface>();
        var measured = Runs(text, face, size, fallbacks).Sum(r => r.Width);
        if (measured > width)
        {
            size = isAmount ? size * width / measured : Math.Max(size * width / measured, size * 0.75f);
            if (!isAmount && Runs(text, face, size, fallbacks).Sum(r => r.Width) > width)
            {
                var length = text.Length;
                while (length > 1 && Runs(text[..length] + "…", face, size, fallbacks).Sum(r => r.Width) > width)
                {
                    length--;
                }

                text = text[..length] + "…";
            }
        }

        var runs = Runs(text, face, size, fallbacks);
        var left = isAmount ? x - runs.Sum(r => r.Width) : x;
        using var paint = new SKPaint { Color = SKColors.Black, IsAntialias = true };
        foreach (var run in runs)
        {
            using var font = new SKFont(run.Face, size);
            _canvas!.DrawText(run.Text, left, baseline, SKTextAlign.Left, font, paint);
            left += run.Width;
        }

        foreach (var fallback in fallbacks)
        {
            fallback.Dispose();
        }
    }

    /// <summary>The text split where the font changes: a script Inter lacks is drawn with a system font that has it.</summary>
    private static List<(string Text, SKTypeface Face, float Width)> Runs(string text, SKTypeface face, float size, List<SKTypeface> fallbacks)
    {
        var parts = new List<(StringBuilder Text, SKTypeface Face)>();
        foreach (var rune in text.EnumerateRunes())
        {
            var chosen = face;
            if (!face.ContainsGlyph(rune.Value))
            {
                chosen = fallbacks.Find(f => f.ContainsGlyph(rune.Value));
                if (chosen is null && SKFontManager.Default.MatchCharacter(rune.Value) is { } match)
                {
                    fallbacks.Add(chosen = match);
                }

                chosen ??= face;
            }

            if (parts.Count == 0 || parts[^1].Face != chosen)
            {
                parts.Add((new StringBuilder(), chosen));
            }

            parts[^1].Text.Append(rune.ToString());
        }

        return parts.ConvertAll(p =>
        {
            using var font = new SKFont(p.Face, size);
            var run = p.Text.ToString();
            return (run, p.Face, font.MeasureText(run));
        });
    }
}
