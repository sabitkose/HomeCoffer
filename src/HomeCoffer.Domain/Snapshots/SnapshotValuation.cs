using HomeCoffer.Domain.Assets;

namespace HomeCoffer.Domain.Snapshots;

/// <summary>A snapshot counted in one unit.</summary>
public sealed record SnapshotTotals(ValuationUnit Unit, decimal MoneyAssets, decimal Investments, decimal Valuables, decimal Receivables,
    decimal TotalDebt, decimal LiquidAssets = 0, decimal LoanDebt = 0)
{
    /// <summary>Money assets, investments, valuables and receivables.</summary>
    public decimal TotalAssets => MoneyAssets + Investments + Valuables + Receivables;

    public decimal NetWorth => TotalAssets - TotalDebt;

    /// <summary>Liquid accounts and receivables minus the short-term debts (every debt except the loans' remaining principal).</summary>
    public decimal LiquidNet => LiquidAssets - (TotalDebt - LoanDebt);
}

/// <summary>Converts every figure and line with the snapshot's rates (through USD) and adds them up.</summary>
public static class SnapshotValuation
{
    public static SnapshotTotals? In(Snapshot snapshot, ValuationUnit unit, IReadOnlyDictionary<AssetId, Asset> assets)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return In(unit, snapshot.Rates, snapshot.Accounts, snapshot.Lines, assets);
    }

    /// <summary>The totals in <paramref name="unit"/>; null when the unit or a figure's unit has no rate.</summary>
    public static SnapshotTotals? In(ValuationUnit unit, RateTable rates, IReadOnlyList<SnapshotAccountLine> accounts,
        IReadOnlyList<SnapshotDebtLine> lines, IReadOnlyDictionary<AssetId, Asset> assets)
    {
        ArgumentNullException.ThrowIfNull(rates);
        ArgumentNullException.ThrowIfNull(accounts);
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(assets);
        if (!rates.Has(unit) || SnapshotRules.FigureUnits(assets, accounts, lines).Any(u => !rates.Has(u)))
        {
            return null;
        }

        var sums = new decimal[4];
        var liquid = 0m;
        var loans = 0m;
        foreach (var line in accounts)
        {
            var asset = assets[line.Account];
            var worth = rates.Convert(SnapshotRules.Worth(asset, line), SnapshotRules.UnitOf(asset, line), unit);
            sums[(int)SnapshotRules.SubtotalOf(asset.Kind)] += worth;
            if (asset.IsLiquid)
            {
                liquid += worth;
            }
        }

        var debt = 0m;
        foreach (var line in lines)
        {
            var amount = rates.Convert(line.Amount.Amount, ValuationUnit.Of(line.Amount.Currency), unit);
            if (line.Side == DebtSide.Receivable)
            {
                sums[(int)Subtotal.Receivables] += amount;
                liquid += amount;
            }
            else
            {
                debt += amount;
                if (line.Source == DebtSource.Loan)
                {
                    loans += amount;
                }
            }
        }

        return new SnapshotTotals(unit, sums[(int)Subtotal.MoneyAssets], sums[(int)Subtotal.Investments], sums[(int)Subtotal.Valuables],
            sums[(int)Subtotal.Receivables], debt, liquid, loans);
    }
}
