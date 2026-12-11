using System.Globalization;
using System.IO.Compression;
using System.Security;
using System.Text;

namespace HomeCoffer.App.Export;

/// <summary>A sheet's rows: a cell is a string, a number (<see cref="decimal"/>), a <see cref="DateOnly"/> or null (empty). The first row is the header.</summary>
public sealed record XlsxSheet(IReadOnlyList<IReadOnlyList<object?>> Rows)
{
    /// <summary>Width of the first column in characters; null keeps the default.</summary>
    public int? FirstColumnWidth { get; init; }
}

/// <summary>The extra looks a cell can ask for; planned is also italic and overdue bold, so they do not rest on colour.</summary>
public enum XlsxStyle
{
    Default,
    Bold,
    Planned,
    Realized,
    Overdue,
}

/// <summary>A cell value with a look of its own.</summary>
public sealed record XlsxCell(object? Value, XlsxStyle Style);

/// <summary>Writes one sheet as a minimal .xlsx (a zip of XML parts); no third-party library.</summary>
public static class XlsxWriter
{
    private static readonly DateTime Epoch = new(1899, 12, 30);

    public static void Write(Stream output, XlsxSheet sheet, string sheetName)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(sheet);
        using var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true);
        Add(zip, "[Content_Types].xml",
            """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/><Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/></Types>
            """);
        Add(zip, "_rels/.rels",
            """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>
            """);
        Add(zip, "xl/workbook.xml",
            $"""
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets><sheet name="{Escape(SafeName(sheetName))}" sheetId="1" r:id="rId1"/></sheets></workbook>
            """);
        Add(zip, "xl/_rels/workbook.xml.rels",
            """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/><Relationship Id="rId2" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/></Relationships>
            """);

        // Style 0 general, 1 date, 2 bold, 3 number with thousands separators and 2 decimals, then numbers 4 planned,
        // 5 realized, 6 overdue and texts 7 planned, 8 realized, 9 overdue.
        Add(zip, "xl/styles.xml",
            """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?><styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><fonts count="3"><font><sz val="11"/><name val="Calibri"/></font><font><b/><sz val="11"/><name val="Calibri"/></font><font><i/><sz val="11"/><name val="Calibri"/></font></fonts><fills count="5"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill><fill><patternFill patternType="solid"><fgColor rgb="FFFEF3C7"/><bgColor indexed="64"/></patternFill></fill><fill><patternFill patternType="solid"><fgColor rgb="FFDCFCE7"/><bgColor indexed="64"/></patternFill></fill><fill><patternFill patternType="solid"><fgColor rgb="FFFEE2E2"/><bgColor indexed="64"/></patternFill></fill></fills><borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders><cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs><cellXfs count="10"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1"/><xf numFmtId="14" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1"/><xf numFmtId="0" fontId="1" fillId="0" borderId="0" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1"/><xf numFmtId="4" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1"/><xf numFmtId="4" fontId="2" fillId="2" borderId="0" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1"/><xf numFmtId="4" fontId="0" fillId="3" borderId="0" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1"/><xf numFmtId="4" fontId="1" fillId="4" borderId="0" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1"/><xf numFmtId="0" fontId="2" fillId="2" borderId="0" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1"/><xf numFmtId="0" fontId="0" fillId="3" borderId="0" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1"/><xf numFmtId="0" fontId="1" fillId="4" borderId="0" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1"/></cellXfs></styleSheet>
            """);

        var xml = new StringBuilder("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetViews><sheetView workbookViewId="0"><pane xSplit="1" ySplit="1" topLeftCell="B2" activePane="bottomRight" state="frozen"/></sheetView></sheetViews>""");
        if (sheet.FirstColumnWidth is { } width)
        {
            xml.Append(CultureInfo.InvariantCulture, $"<cols><col min=\"1\" max=\"1\" width=\"{width}\" customWidth=\"1\"/></cols>");
        }

        xml.Append("<sheetData>");
        for (var r = 0; r < sheet.Rows.Count; r++)
        {
            xml.Append(CultureInfo.InvariantCulture, $"<row r=\"{r + 1}\">");
            for (var c = 0; c < sheet.Rows[r].Count; c++)
            {
                Cell(xml, sheet.Rows[r][c], Reference(c, r), r == 0);
            }

            xml.Append("</row>");
        }

        xml.Append("</sheetData></worksheet>");
        Add(zip, "xl/worksheets/sheet1.xml", xml.ToString());
    }

    private static void Cell(StringBuilder xml, object? value, string reference, bool header)
    {
        var style = header ? XlsxStyle.Bold : XlsxStyle.Default;
        if (value is XlsxCell styled)
        {
            (value, style) = (styled.Value, styled.Style);
        }

        switch (value)
        {
            case null:
                break;
            case decimal number:
                var numberStyle = style switch { XlsxStyle.Planned => 4, XlsxStyle.Realized => 5, XlsxStyle.Overdue => 6, _ => 3 };
                xml.Append(CultureInfo.InvariantCulture, $"<c r=\"{reference}\" s=\"{numberStyle}\"><v>{number.ToString(CultureInfo.InvariantCulture)}</v></c>");
                break;
            case DateOnly date:
                xml.Append(CultureInfo.InvariantCulture, $"<c r=\"{reference}\" s=\"1\"><v>{(date.ToDateTime(TimeOnly.MinValue) - Epoch).Days}</v></c>");
                break;
            default:
                var textStyle = style switch { XlsxStyle.Bold => 2, XlsxStyle.Planned => 7, XlsxStyle.Realized => 8, XlsxStyle.Overdue => 9, _ => 0 };
                xml.Append(CultureInfo.InvariantCulture,
                    $"<c r=\"{reference}\" t=\"inlineStr\" s=\"{textStyle}\"><is><t xml:space=\"preserve\">{Escape(value.ToString() ?? "")}</t></is></c>");
                break;
        }
    }

    /// <summary>"A1", "B3", "AA10": the column letters then the 1-based row.</summary>
    internal static string Reference(int column, int row)
    {
        var letters = new StringBuilder();
        for (var n = column + 1; n > 0; n = (n - 1) / 26)
        {
            letters.Insert(0, (char)('A' + ((n - 1) % 26)));
        }

        return letters.ToString() + (row + 1).ToString(CultureInfo.InvariantCulture);
    }

    private static void Add(ZipArchive zip, string path, string content)
    {
        var entry = zip.CreateEntry(path, CompressionLevel.Optimal);
        using var stream = entry.Open();
        stream.Write(new UTF8Encoding(false).GetBytes(content));
    }

    private static string Escape(string text) => SecurityElement.Escape(new string(text.Where(ch => ch >= ' ' || ch is '\t' or '\n' or '\r').ToArray())) ?? "";

    /// <summary>A sheet name has at most 31 characters and none of \ / ? * [ ] :.</summary>
    private static string SafeName(string name)
    {
        var clean = new string(name.Where(ch => !"\\/?*[]:".Contains(ch, StringComparison.Ordinal)).ToArray()).Trim();
        return clean.Length == 0 ? "Sheet1" : clean[..Math.Min(31, clean.Length)];
    }
}
