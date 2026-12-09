using HomeCoffer.Domain.Monetary;

namespace HomeCoffer.Domain.Snapshots;

/// <summary>How rates are shown and typed. Stored rates are always USD per unit; only the display changes.</summary>
public enum RateDirection
{
    /// <summary>"1 USD = 34.50 TRY": one unit in the main currency.</summary>
    InMain,

    /// <summary>"1 GBP = 1.27 USD": one unit in US dollars.</summary>
    InUsd,
}

public static class RateDirections
{
    private static readonly HashSet<string> UsdQuoted = ["USD", "GBP", "EUR", "AUD", "NZD"];

    /// <summary>The usual direction for the main currency: in dollars where the currency itself is quoted in dollars, else in the main currency.</summary>
    public static RateDirection DefaultFor(Currency main) => UsdQuoted.Contains(main.Code) ? RateDirection.InUsd : RateDirection.InMain;

    /// <summary>The unit rates are shown against: USD or the main currency.</summary>
    public static ValuationUnit Base(this RateDirection direction, ValuationUnit main) =>
        direction == RateDirection.InUsd ? ValuationUnit.Usd : main;
}
