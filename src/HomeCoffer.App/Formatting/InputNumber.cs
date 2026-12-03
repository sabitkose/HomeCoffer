using System.Globalization;

namespace HomeCoffer.App.Formatting;

/// <summary>Parses numbers typed in dialogs with the current culture (Turkish "4,25"). Blank is null, not invalid.</summary>
public static class InputNumber
{
    public static decimal? ParseDecimal(string? text, out bool invalid)
    {
        invalid = false;
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        if (decimal.TryParse(text, NumberStyles.Number, CultureInfo.CurrentCulture, out var value))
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
}
