using System.Globalization;
using System.Text.Json;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Snapshots;

namespace HomeCoffer.ExchangeRates;

/// <summary>Turns "units per one USD" tables into USD-per-unit quotes.</summary>
internal static class RateJson
{
    /// <summary>Grams in a troy ounce, the unit gold is quoted in.</summary>
    internal const decimal GramsPerTroyOunce = 31.1034768m;

    /// <summary>
    /// The quotes in <paramref name="perUsd"/> (code → units per one USD). Metals (XAU, XAG, XPT, XPD, quoted per troy
    /// ounce) become grams of the metal; codes that are not
    /// three letters, and non-positive or unreadable values, are skipped.
    /// </summary>
    internal static Dictionary<ValuationUnit, RateQuote> Quotes(JsonElement perUsd, DateOnly date)
    {
        var quotes = new Dictionary<ValuationUnit, RateQuote>();
        if (perUsd.ValueKind != JsonValueKind.Object)
        {
            return quotes;
        }

        foreach (var property in perUsd.EnumerateObject())
        {
            if (property.Value.ValueKind != JsonValueKind.Number || !property.Value.TryGetDecimal(out var perOne) || perOne <= 0)
            {
                continue;
            }

            var code = property.Name.ToUpperInvariant();
            if (ValuationUnit.MetalGrams.FirstOrDefault(u => u.Code == code + "-g") is { Code: not null } metal)
            {
                quotes[metal] = new RateQuote(UsdPer(perOne * GramsPerTroyOunce), date);
            }
            else if (code.Length == 3 && code.All(char.IsAsciiLetterUpper) && code != "USD")
            {
                quotes[ValuationUnit.Of(Currency.Parse(code))] = new RateQuote(UsdPer(perOne), date);
            }
        }

        return quotes;
    }

    internal static DateOnly? Date(JsonElement root) =>
        root.TryGetProperty("date", out var date) && date.ValueKind == JsonValueKind.String
        && DateOnly.TryParseExact(date.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
            ? parsed
            : null;

    internal static string Text(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static decimal UsdPer(decimal perUsd) => Math.Round(1m / perUsd, 12);
}
