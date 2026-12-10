using System.Globalization;

namespace HomeCoffer.App.Setup;

/// <summary>Date, number and week formats of a chosen region, independent of the UI language.</summary>
public static class RegionFormats
{
    /// <summary>Countries whose usual formats do not belong to a language with the country's own code.</summary>
    private static readonly Dictionary<string, string> Primary = new(StringComparer.Ordinal)
    {
        ["AR"] = "es-AR", ["AT"] = "de-AT", ["BE"] = "nl-BE", ["BR"] = "pt-BR", ["CH"] = "de-CH", ["CL"] = "es-CL",
        ["CN"] = "zh-CN", ["CO"] = "es-CO", ["CZ"] = "cs-CZ", ["DK"] = "da-DK", ["EG"] = "ar-EG", ["GR"] = "el-GR",
        ["IL"] = "he-IL", ["IR"] = "fa-IR", ["JP"] = "ja-JP", ["KR"] = "ko-KR", ["MX"] = "es-MX", ["PE"] = "es-PE",
        ["RS"] = "sr-Latn-RS", ["SA"] = "ar-SA", ["SE"] = "sv-SE", ["SI"] = "sl-SI", ["UA"] = "uk-UA", ["VN"] = "vi-VN",
    };

    /// <summary>
    /// The formatting culture: <paramref name="system"/> when no region is chosen; else the UI language's culture (so
    /// month and day names stay in that language) with the region's number format, date patterns and first week day.
    /// </summary>
    public static CultureInfo Culture(string? region, string language, CultureInfo system)
    {
        ArgumentNullException.ThrowIfNull(system);
        if (region is null || Of(region) is not { } source)
        {
            return system;
        }

        var result = (CultureInfo)CultureInfo.GetCultureInfo(language == "tr" ? "tr-TR" : "en-US").Clone();
        result.NumberFormat = (NumberFormatInfo)source.NumberFormat.Clone();
        var from = source.DateTimeFormat;
        var to = result.DateTimeFormat;
        to.ShortDatePattern = from.ShortDatePattern;
        to.LongDatePattern = from.LongDatePattern;
        to.ShortTimePattern = from.ShortTimePattern;
        to.LongTimePattern = from.LongTimePattern;
        to.DateSeparator = from.DateSeparator;
        to.FirstDayOfWeek = from.FirstDayOfWeek;
        return result;
    }

    private static CultureInfo? Of(string region)
    {
        var all = CultureInfo.GetCultures(CultureTypes.SpecificCultures)
            .Where(c => c.Name.EndsWith("-" + region, StringComparison.Ordinal))
            .ToArray();
        return all.FirstOrDefault(c => c.Name == Primary.GetValueOrDefault(region))
            ?? all.FirstOrDefault(c => c.Name == region.ToLowerInvariant() + "-" + region)
            ?? all.FirstOrDefault(c => c.TwoLetterISOLanguageName == "en")
            ?? all.OrderBy(c => c.Name, StringComparer.Ordinal).FirstOrDefault();
    }
}
