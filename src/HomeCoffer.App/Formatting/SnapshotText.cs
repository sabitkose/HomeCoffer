using HomeCoffer.App.Resources;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Snapshots;

namespace HomeCoffer.App.Formatting;

/// <summary>Display text for snapshots: units, amounts in a unit, rates, figures, lines and refusal reasons.</summary>
public static class SnapshotText
{
    /// <summary>"TRY", "USD" or "g gold".</summary>
    public static string Unit(ValuationUnit unit) => unit.IsGoldGram ? Strings.Unit_GoldGrams : unit.Code;

    /// <summary>"40,000 TRY" or "13.33 g gold".</summary>
    public static string Amount(decimal amount, ValuationUnit unit) => unit.IsGoldGram
        ? DisplayText.Format(Strings.Unit_GoldAmount, AssetText.Number(Math.Round(amount, 2)))
        : DisplayText.AmountWithCurrency(new Money(amount, unit.AsCurrency));

    /// <summary>"1 USD = 40 TRY"; in USD when the snapshot has no rate for the main currency.</summary>
    public static string Rate(ValuationUnit unit, ValuationUnit main, RateTable rates)
    {
        ArgumentNullException.ThrowIfNull(rates);
        var (value, shownIn) = rates.ShownIn(unit, main) is { } shown ? (shown, main) : (rates.RateOf(unit) ?? 0m, ValuationUnit.Usd);
        return DisplayText.Format(Strings.Snapshot_Rate, Unit(unit), AssetText.Number(value), Unit(shownIn));
    }

    /// <summary>"25 g" for metal and currency accounts (their quantity), else the amount in its unit.</summary>
    public static string Figure(Asset asset, SnapshotAccountLine line)
    {
        ArgumentNullException.ThrowIfNull(asset);
        ArgumentNullException.ThrowIfNull(line);
        return asset.Kind is AssetKind.Metal or AssetKind.Currency
            ? AssetText.Quantity(asset, line.Amount)
            : Amount(line.Amount, SnapshotRules.UnitOf(asset, line));
    }

    public static string LineName(SnapshotDebtLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return line.Source == DebtSource.Overdue ? Strings.Snapshot_Overdue : line.Name ?? "";
    }

    public static string SubtotalName(Subtotal subtotal) => subtotal switch
    {
        Subtotal.MoneyAssets => Strings.Subtotal_MoneyAssets,
        Subtotal.Investments => Strings.Subtotal_Investments,
        Subtotal.Valuables => Strings.Subtotal_Valuables,
        _ => Strings.Subtotal_Receivables,
    };

    public static string Problem(SnapshotProblem problem) => problem switch
    {
        SnapshotProblem.InFuture => Strings.Asset_InFuture,
        SnapshotProblem.DateTaken => Strings.Snapshot_DateTaken,
        SnapshotProblem.NotEligible => Strings.Snapshot_NotEligible,
        SnapshotProblem.Negative => Strings.Snapshot_Negative,
        SnapshotProblem.RateMissing => Strings.Snapshot_RateRequired,
        _ => Strings.Snapshot_Changed,
    };

    /// <summary>One figure of the totals in every unit: "56,000 TRY · 1,400 USD · 18.67 g gold"; "—" for a unit without a rate.</summary>
    public static string Totals(IEnumerable<SnapshotTotals?> totals, Func<SnapshotTotals, decimal> figure)
    {
        ArgumentNullException.ThrowIfNull(totals);
        ArgumentNullException.ThrowIfNull(figure);
        return string.Join(" · ", totals.Select(t => t is null ? Strings.Snapshots_Missing : Amount(figure(t), t.Unit)));
    }
}
