using System.Text.Json;
using HomeCoffer.Domain.Snapshots;

namespace HomeCoffer.ExchangeRates;

/// <summary>
/// European Central Bank reference rates through the free, keyless Frankfurter API (frankfurter.dev): about 30
/// currencies, no metals or crypto. A day without rates (weekend, holiday) answers with the last working day.
/// </summary>
public sealed class FrankfurterSource : IRateSource
{
    private readonly HttpClient _http;

    public FrankfurterSource(HttpClient http)
    {
        ArgumentNullException.ThrowIfNull(http);
        _http = http;
    }

    internal static Uri Address(DateOnly date) => new($"https://api.frankfurter.dev/v1/{RateJson.Text(date)}?base=USD");

    public async Task<IReadOnlyDictionary<ValuationUnit, RateQuote>> FetchAsync(DateOnly day, CancellationToken cancellationToken) =>
        await Fetch.Json(_http, Address(day), root => Parse(root, day), cancellationToken).ConfigureAwait(false)
        ?? new Dictionary<ValuationUnit, RateQuote>();

    internal static Dictionary<ValuationUnit, RateQuote>? Parse(JsonElement root, DateOnly asked) =>
        RateJson.Date(root) is { } date && date <= asked && root.TryGetProperty("rates", out var perUsd)
            ? RateJson.Quotes(perUsd, date)
            : null;
}
