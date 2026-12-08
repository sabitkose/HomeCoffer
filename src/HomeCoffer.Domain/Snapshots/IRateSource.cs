namespace HomeCoffer.Domain.Snapshots;

/// <summary>A rate found online: USD per one unit, and the day the source quoted it for.</summary>
public readonly record struct RateQuote(decimal UsdPerUnit, DateOnly Date);

/// <summary>Looks up the rates of a day online. Implementations live outside the domain.</summary>
public interface IRateSource
{
    /// <summary>
    /// Every rate the source has for <paramref name="day"/> (or the nearest earlier day it quotes), USD excluded;
    /// empty when nothing could be fetched. Never throws for network or format problems.
    /// </summary>
    Task<IReadOnlyDictionary<ValuationUnit, RateQuote>> FetchAsync(DateOnly day, CancellationToken cancellationToken);
}

/// <summary>A source that never finds anything: the app runs offline with it.</summary>
public sealed class NoRateSource : IRateSource
{
    public static NoRateSource Instance { get; } = new();

    private NoRateSource()
    {
    }

    public Task<IReadOnlyDictionary<ValuationUnit, RateQuote>> FetchAsync(DateOnly day, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<ValuationUnit, RateQuote>>(new Dictionary<ValuationUnit, RateQuote>());
}
