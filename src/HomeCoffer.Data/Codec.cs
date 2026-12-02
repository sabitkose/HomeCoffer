using System.Globalization;
using HomeCoffer.Domain.Periods;

namespace HomeCoffer.Data;

/// <summary>Text encodings used in the database and in change-log payloads. Culture-independent.</summary>
internal static class Codec
{
    public static string Id(Guid id) => id.ToString("D");

    public static string Month(BudgetMonth month) =>
        string.Create(CultureInfo.InvariantCulture, $"{month.Year:D4}-{month.Month:D2}");

    public static BudgetMonth ParseMonth(string text) =>
        text.Length == 7 && text[4] == '-'
            ? new BudgetMonth(int.Parse(text[..4], CultureInfo.InvariantCulture), int.Parse(text[5..], CultureInfo.InvariantCulture))
            : throw new InvalidDataException($"'{text}' is not a YYYY-MM month.");

    public static string Date(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static DateOnly ParseDate(string text) => DateOnly.ParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static string Amount(decimal amount) => amount.ToString(CultureInfo.InvariantCulture);

    public static decimal ParseAmount(string text) => decimal.Parse(text, NumberStyles.Number, CultureInfo.InvariantCulture);

    public static string Timestamp(DateTimeOffset time) => time.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture);

    /// <summary>Parses an enum by its exact name; numbers and unknown names are refused.</summary>
    public static T ParseEnum<T>(string text)
        where T : struct, Enum =>
        Enum.GetNames<T>().Contains(text, StringComparer.Ordinal)
            ? Enum.Parse<T>(text)
            : throw new InvalidDataException($"'{text}' is not a known {typeof(T).Name}.");
}
