using System.Globalization;
using System.Text;

namespace HomeCoffer.App.Export;

/// <summary>Builds CSV text the way other tools read it back: invariant numbers, ISO dates, quoted when needed.</summary>
internal sealed class CsvBuilder
{
    private readonly StringBuilder _text = new();

    public CsvBuilder Row(params string[] cells)
    {
        _text.Append(string.Join(',', cells.Select(Quote))).Append("\r\n");
        return this;
    }

    public override string ToString() => _text.ToString();

    public static string Number(decimal value) => value.ToString(CultureInfo.InvariantCulture);

    public static string Date(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>A text cell: a leading = + - @ would run as a formula in a spreadsheet, so it gets a quote in front.</summary>
    public static string Text(string text) => text.Length > 0 && text[0] is '=' or '+' or '-' or '@' ? "'" + text : text;

    private static string Quote(string cell) =>
        cell.AsSpan().IndexOfAny(",\"\r\n") >= 0 ? "\"" + cell.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"" : cell;
}
