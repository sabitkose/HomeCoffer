using System.Globalization;
using HomeCoffer.App.Resources;

namespace HomeCoffer.App.Formatting;

/// <summary>
/// Parses numbers typed in dialogs with the current culture (Turkish "4,25"). Blank is null, not invalid.
/// A group separator counts only in groups of three ("12.000", "1.234,50"); a misplaced one ("4.25" in Turkish) is
/// refused rather than read as a number 100 times bigger.
/// </summary>
public static class InputNumber
{
    public static decimal? ParseDecimal(string? text, out bool invalid)
    {
        invalid = false;
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var format = CultureInfo.CurrentCulture.NumberFormat;
        if (decimal.TryParse(text, NumberStyles.Number, format, out var value) && GroupsAreValid(text.Trim(), format))
        {
            return value;
        }

        invalid = true;
        return null;
    }

    public static int? ParseInt(string? text, out bool invalid)
    {
        invalid = false;
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        if (int.TryParse(text, NumberStyles.Integer, CultureInfo.CurrentCulture, out var value))
        {
            return value;
        }

        invalid = true;
        return null;
    }

    /// <summary>
    /// The message for text that did not parse: a hint to use the decimal separator when the text holds a group
    /// separator (the usual cause, such as "4.25" under Turkish settings), else <paramref name="fallback"/>.
    /// </summary>
    public static string ErrorFor(string? text, string fallback)
    {
        var format = CultureInfo.CurrentCulture.NumberFormat;
        return text is not null && text.Contains(format.NumberGroupSeparator, StringComparison.Ordinal)
            ? DisplayText.Format(Strings.Input_UseDecimalSeparator, format.NumberDecimalSeparator)
            : fallback;
    }

    private static bool GroupsAreValid(string text, NumberFormatInfo format)
    {
        var group = format.NumberGroupSeparator;
        if (group.Length == 0 || !text.Contains(group, StringComparison.Ordinal))
        {
            return true;
        }

        var point = text.IndexOf(format.NumberDecimalSeparator, StringComparison.Ordinal);
        if (point >= 0 && text.IndexOf(group, point, StringComparison.Ordinal) >= 0)
        {
            return false; // a group separator after the decimal separator
        }

        var whole = (point >= 0 ? text[..point] : text).Trim();
        foreach (var sign in new[] { format.NegativeSign, format.PositiveSign })
        {
            whole = whole.StartsWith(sign, StringComparison.Ordinal) ? whole[sign.Length..]
                : whole.EndsWith(sign, StringComparison.Ordinal) ? whole[..^sign.Length]
                : whole;
        }

        var groups = whole.Split(group);
        return groups[0].Length is >= 1 and <= 3
            && groups.Skip(1).All(g => g.Length == 3)
            && groups.All(g => g.All(char.IsAsciiDigit));
    }
}
