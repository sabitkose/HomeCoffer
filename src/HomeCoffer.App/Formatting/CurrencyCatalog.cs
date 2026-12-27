using System.Globalization;
using HomeCoffer.Domain.Monetary;

namespace HomeCoffer.App.Formatting;

/// <summary>A currency in the item dialog's list.</summary>
public sealed record CurrencyOption(Currency Currency, string Name)
{
    public string Display => $"{Currency.Code} — {Name}";

    public override string ToString() => Display;
}

/// <summary>ISO 4217 currencies from .NET's region data, ordered for the item dialog.</summary>
public static class CurrencyCatalog
{
    private static readonly Lazy<IReadOnlyList<CurrencyOption>> English = new(Load);
    private static readonly Lazy<IReadOnlyList<CurrencyOption>> Turkish = new(() => English.Value
        .Select(o => new CurrencyOption(o.Currency, TurkishCurrencyNames.ByCode.GetValueOrDefault(o.Currency.Code, o.Name)))
        .ToArray());

    /// <summary>Every currency of a known region, by code, named in the interface language.</summary>
    public static IReadOnlyList<CurrencyOption> All =>
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "tr" ? Turkish.Value : English.Value;

    /// <summary>Currencies already used by items first (most used first), then the rest of the catalog by code.</summary>
    public static IReadOnlyList<CurrencyOption> Options(IEnumerable<Currency> used)
    {
        var first = ByUsage(used);
        var known = All.ToDictionary(o => o.Currency);
        return first
            .Select(c => known.GetValueOrDefault(c) ?? new CurrencyOption(c, c.Code))
            .Concat(All.Where(o => !first.Contains(o.Currency)))
            .ToArray();
    }

    /// <summary>The currency for a new item: the most used one, else <paramref name="main"/>, else the current region's, else USD.</summary>
    public static Currency DefaultFor(IEnumerable<Currency> used, Currency? main = null)
    {
        var first = ByUsage(used);
        if (first.Count > 0)
        {
            return first[0];
        }

        if (main is { } household)
        {
            return household;
        }

        try
        {
            return Currency.Parse(new RegionInfo(CultureInfo.CurrentCulture.Name).ISOCurrencySymbol);
        }
        catch (ArgumentException)
        {
            return Currency.Parse("USD");
        }
    }

    /// <summary>The option whose display text is <paramref name="text"/>, or whose code it is (ignoring case and surrounding spaces).</summary>
    public static CurrencyOption? Find(IEnumerable<CurrencyOption> options, string? text)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var trimmed = text.Trim();
        return options.FirstOrDefault(o => string.Equals(o.Display, trimmed, StringComparison.Ordinal)
            || string.Equals(o.Currency.Code, trimmed, StringComparison.OrdinalIgnoreCase));
    }

    private static List<Currency> ByUsage(IEnumerable<Currency> used)
    {
        ArgumentNullException.ThrowIfNull(used);
        return used.GroupBy(c => c)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key.Code, StringComparer.Ordinal)
            .Select(g => g.Key)
            .ToList();
    }

    private static CurrencyOption[] Load() =>
        CultureInfo.GetCultures(CultureTypes.SpecificCultures)
            .Select(culture =>
            {
                try
                {
                    return new RegionInfo(culture.Name);
                }
                catch (ArgumentException)
                {
                    return null;
                }
            })
            .OfType<RegionInfo>()
            .Where(region => region.ISOCurrencySymbol.Length == 3 && region.ISOCurrencySymbol.All(char.IsAsciiLetterUpper))
            .GroupBy(region => region.ISOCurrencySymbol, StringComparer.Ordinal)
            .Select(g => new CurrencyOption(Currency.Parse(g.Key), g.First().CurrencyEnglishName))
            .OrderBy(o => o.Currency.Code, StringComparer.Ordinal)
            .ToArray();
}
