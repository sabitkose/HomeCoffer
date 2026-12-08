using System.Text.Json;
using HomeCoffer.Domain.Snapshots;

namespace HomeCoffer.ExchangeRates;

/// <summary>
/// The free, keyless currency-api (github.com/fawazahmed0/exchange-api): currencies, metals and crypto per day, from
/// early 2024. Served from jsDelivr with a Cloudflare mirror. A day not published yet falls back to the latest file,
/// which is used only if it is not newer than the asked day.
/// </summary>
public sealed class CurrencyApiSource : IRateSource
{
    private readonly HttpClient _http;

    public CurrencyApiSource(HttpClient http)
    {
        ArgumentNullException.ThrowIfNull(http);
        _http = http;
    }

    internal static IEnumerable<Uri> Addresses(string tag) =>
    [
        new($"https://cdn.jsdelivr.net/npm/@fawazahmed0/currency-api@{tag}/v1/currencies/usd.min.json"),
        new($"https://{tag}.currency-api.pages.dev/v1/currencies/usd.min.json"),
    ];

    public async Task<IReadOnlyDictionary<ValuationUnit, RateQuote>> FetchAsync(DateOnly day, CancellationToken cancellationToken)
    {
        foreach (var tag in new[] { RateJson.Text(day), "latest" })
        {
            foreach (var address in Addresses(tag))
            {
                var quotes = await Fetch.Json(_http, address, root => Parse(root, day), cancellationToken).ConfigureAwait(false);
                if (quotes is { Count: > 0 })
                {
                    return quotes;
                }
            }
        }

        return new Dictionary<ValuationUnit, RateQuote>();
    }

    /// <summary>The quotes of a usd.json file; null when it is for a later day than <paramref name="asked"/>.</summary>
    internal static Dictionary<ValuationUnit, RateQuote>? Parse(JsonElement root, DateOnly asked) =>
        RateJson.Date(root) is { } date && date <= asked && root.TryGetProperty("usd", out var perUsd)
            ? RateJson.Quotes(perUsd, date)
            : null;
}
