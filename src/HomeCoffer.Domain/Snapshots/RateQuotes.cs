namespace HomeCoffer.Domain.Snapshots;

public static class RateQuotes
{
    private const int SignificantDigits = 6;

    /// <summary>
    /// "1 <paramref name="unit"/> = x <paramref name="main"/>" from fetched quotes, rounded to six significant digits,
    /// with the day it was quoted for (the earlier of the two quotes); null when either quote is missing.
    /// </summary>
    public static (decimal Rate, DateOnly Date)? Shown(IReadOnlyDictionary<ValuationUnit, RateQuote> quotes, ValuationUnit unit, ValuationUnit main)
    {
        ArgumentNullException.ThrowIfNull(quotes);
        if (Quote(quotes, unit) is not { } of || Quote(quotes, main) is not { } inMain)
        {
            return null;
        }

        var date = new[] { of.Date, inMain.Date }.Min();
        return (Round(of.UsdPerUnit / inMain.UsdPerUnit), date);
    }

    /// <summary>Rounds to six significant digits and drops trailing zeros.</summary>
    public static decimal Round(decimal value)
    {
        if (value <= 0)
        {
            return value;
        }

        var magnitude = (int)Math.Floor(Math.Log10((double)value));
        var decimals = Math.Clamp(SignificantDigits - 1 - magnitude, 0, 20);
        return Math.Round(value, decimals) / 1.000000000000000000000000000m;
    }

    private static RateQuote? Quote(IReadOnlyDictionary<ValuationUnit, RateQuote> quotes, ValuationUnit unit) =>
        unit == ValuationUnit.Usd ? new RateQuote(1m, DateOnly.MaxValue)
        : quotes.TryGetValue(unit, out var quote) ? quote
        : null;
}
