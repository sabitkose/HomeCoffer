using System.Globalization;
using HomeCoffer.Domain.Monetary;

namespace HomeCoffer.App.Setup;

/// <summary>A country in the setup wizard's list: its ISO 3166 code, name and currency.</summary>
public sealed record CountryOption(string Code, string Name, Currency? Currency)
{
    public string Display => $"{Name} ({Code})";

    public override string ToString() => Display;
}

/// <summary>Countries from .NET's region data, by name in the UI language.</summary>
public static class CountryCatalog
{
    /// <summary>Every known country, ordered by name; built again on each call so names follow the UI language.</summary>
    public static IReadOnlyList<CountryOption> All() =>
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
            .Where(region => region.TwoLetterISORegionName.Length == 2 && region.TwoLetterISORegionName.All(char.IsAsciiLetterUpper))
            .GroupBy(region => region.TwoLetterISORegionName, StringComparer.Ordinal)
            .Select(g => ByCode(g.Key) ?? g.First()) // by code: the name in the UI language, not the culture's own
            .Select(region => new CountryOption(region.TwoLetterISORegionName, region.DisplayName, CurrencyOf(region)))
            .OrderBy(o => o.Name, StringComparer.CurrentCulture)
            .ToArray();

    /// <summary>The OS region's country, else the United States.</summary>
    public static string DefaultCode(CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(culture);
        try
        {
            return new RegionInfo(culture.Name).TwoLetterISORegionName;
        }
        catch (ArgumentException)
        {
            return "US";
        }
    }

    private static RegionInfo? ByCode(string code)
    {
        try
        {
            return new RegionInfo(code);
        }
        catch (ArgumentException)
        {
            return null; // some regions (e.g. EH) are known only through a culture name
        }
    }

    private static Currency? CurrencyOf(RegionInfo region) =>
        region.ISOCurrencySymbol.Length == 3 && region.ISOCurrencySymbol.All(char.IsAsciiLetterUpper)
            ? Currency.Parse(region.ISOCurrencySymbol) : null;
}
