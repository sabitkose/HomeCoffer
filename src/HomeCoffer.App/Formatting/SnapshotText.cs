using System.Globalization;
using HomeCoffer.App.Resources;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Snapshots;

namespace HomeCoffer.App.Formatting;

/// <summary>Display text for snapshots: units, amounts in a unit, rates, figures, lines and refusal reasons.</summary>
public static class SnapshotText
{
    /// <summary>"TRY", "USD", "g gold" or "oz silver": a metal in the household weight unit <paramref name="weight"/>.</summary>
    public static string Unit(ValuationUnit unit, WeightUnit weight = WeightUnit.Gram) => unit.Metal is { } metal
        ? DisplayText.Format(Strings.Unit_Metal, AssetText.Weight(weight), AssetText.MetalName(metal))
        : unit.Code;

    /// <summary>"40,000 TRY", "13.33 g gold" or "0.4286 oz gold": metal amounts are grams, shown in <paramref name="weight"/>.</summary>
    public static string Amount(decimal amount, ValuationUnit unit, WeightUnit weight = WeightUnit.Gram) => unit.Metal is { } metal
        ? DisplayText.Format(Strings.Unit_MetalAmount, DisplayText.Hideable(amount,
            AssetText.Number(Math.Round(amount / weight.Grams(), weight == WeightUnit.Gram ? 2 : 4))),
            AssetText.Weight(weight), AssetText.MetalName(metal))
        : unit.IsCrypto ? $"{DisplayText.Hideable(amount, CryptoNumber(amount))} {unit.Code}"
        : DisplayText.AmountWithCurrency(new Money(amount, unit.AsCurrency));

    /// <summary>A coin amount with enough decimals for small values: "1.8423", "0.00012345".</summary>
    public static string CryptoNumber(decimal amount) => Math.Abs(amount) >= 1m
        ? Math.Round(amount, 4).ToString("#,0.####", CultureInfo.CurrentCulture)
        : Math.Round(amount, 8).ToString("#,0.########", CultureInfo.CurrentCulture);

    /// <summary>
    /// "1 USD = 40 TRY", "1 oz gold = 2,650 USD"; in USD when the snapshot has no rate for the main currency; "✎ typed by
    /// hand" after a rate typed by hand.
    /// </summary>
    public static string Rate(ValuationUnit unit, ValuationUnit main, RateTable rates, WeightUnit weight = WeightUnit.Gram)
    {
        ArgumentNullException.ThrowIfNull(rates);
        var (value, shownIn) = rates.ShownIn(unit, main) is { } shown ? (shown, main) : (rates.RateOf(unit) ?? 0m, ValuationUnit.Usd);
        var perUnit = unit.IsMetal ? Math.Round(value * weight.Grams(), 8) / 1.000000000000000000000000000m : value;
        var text = DisplayText.Format(Strings.Snapshot_Rate, Unit(unit, weight), AssetText.Number(perUnit), Unit(shownIn));
        return rates.IsByHand(unit) ? $"{text} {Strings.Snapshot_ByHand}" : text;
    }

    /// <summary>"25 g", "5 × Quarter" for metal and currency accounts (their quantity), else the amount in its unit.</summary>
    public static string Figure(Asset asset, SnapshotAccountLine line)
    {
        ArgumentNullException.ThrowIfNull(asset);
        ArgumentNullException.ThrowIfNull(line);
        return asset.Kind is AssetKind.Metal or AssetKind.Currency
            ? AssetText.Quantity(asset, line.Amount)
            : Amount(line.Amount, SnapshotRules.UnitOf(asset, line));
    }

    /// <summary>The account's name, the line's name ("Overdue payments (TRY)" for overdue lines) or "TRY total".</summary>
    public static string Header(SnapshotColumn column, IReadOnlyDictionary<AssetId, Asset> assets, WeightUnit weight = WeightUnit.Gram)
    {
        ArgumentNullException.ThrowIfNull(column);
        ArgumentNullException.ThrowIfNull(assets);
        return column switch
        {
            { Account: { } account } => assets[account].Name,
            { Line: { Source: DebtSource.Overdue } line } => DisplayText.Format(Strings.Snapshots_OverdueColumn, Strings.Snapshot_Overdue,
                line.Amount.Currency.Code),
            { Line: { } line } => LineName(line),
            _ => DisplayText.Format(Strings.Snapshots_UnitTotal, Unit(column.Unit!.Value, weight)),
        };
    }

    /// <summary>The snapshot's figure in the column in its own unit, "✎" after a corrected line; "—" when it has none.</summary>
    public static string Cell(Snapshot snapshot, SnapshotColumn column, IReadOnlyDictionary<AssetId, Asset> assets,
        WeightUnit weight = WeightUnit.Gram)
    {
        ArgumentNullException.ThrowIfNull(column);
        ArgumentNullException.ThrowIfNull(assets);
        switch (column.Group)
        {
            case SnapshotColumnGroup.Accounts:
                return SnapshotTable.AccountLine(snapshot, column) is { } account
                    ? Figure(assets[account.Account], account)
                    : Strings.Snapshots_Missing;
            case SnapshotColumnGroup.CurrencyTotals:
                return SnapshotTable.CurrencyTotal(snapshot, column, assets) is { } total
                    ? Amount(total, column.Unit!.Value, weight)
                    : Strings.Snapshots_Missing;
            default:
                if (SnapshotTable.DebtLine(snapshot, column) is not { } line)
                {
                    return Strings.Snapshots_Missing;
                }

                var text = LineAmount(line);
                return line.Corrected ? text + " ✎" : text;
        }
    }

    /// <summary>A debt line's amount in its own currency.</summary>
    public static string LineAmount(SnapshotDebtLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return Amount(line.Amount.Amount, ValuationUnit.Of(line.Amount.Currency));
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
    public static string Totals(IEnumerable<SnapshotTotals?> totals, Func<SnapshotTotals, decimal> figure, WeightUnit weight = WeightUnit.Gram)
    {
        ArgumentNullException.ThrowIfNull(totals);
        ArgumentNullException.ThrowIfNull(figure);
        return string.Join(" · ", totals.Select(t => t is null ? Strings.Snapshots_Missing : Amount(figure(t), t.Unit, weight)));
    }
}
