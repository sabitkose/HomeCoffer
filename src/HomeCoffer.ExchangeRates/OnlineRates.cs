using HomeCoffer.Domain.Snapshots;

namespace HomeCoffer.ExchangeRates;

/// <summary>Asks <paramref name="primary"/> first and <paramref name="fallback"/> only when it finds nothing.</summary>
public sealed class FallbackRateSource(IRateSource primary, IRateSource fallback) : IRateSource
{
    public async Task<IReadOnlyDictionary<ValuationUnit, RateQuote>> FetchAsync(DateOnly day, CancellationToken cancellationToken)
    {
        var quotes = await primary.FetchAsync(day, cancellationToken).ConfigureAwait(false);
        return quotes.Count > 0 ? quotes : await fallback.FetchAsync(day, cancellationToken).ConfigureAwait(false);
    }
}

public static class OnlineRates
{
    /// <summary>currency-api, then the European Central Bank. Requests carry only the date.</summary>
    public static IRateSource Create(HttpClient http) => new FallbackRateSource(new CurrencyApiSource(http), new FrankfurterSource(http));
}
