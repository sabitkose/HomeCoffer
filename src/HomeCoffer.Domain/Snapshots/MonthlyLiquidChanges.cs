using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Periods;

namespace HomeCoffer.Domain.Snapshots;

/// <summary>One snapshot's change since the snapshot before it; null when either cannot be counted in the unit.</summary>
public sealed record LiquidStep(DateOnly Date, decimal? Change);

/// <summary>A month's change; <see cref="Steps"/> is empty when the month has a single snapshot.</summary>
public sealed record MonthLiquidChange(BudgetMonth Month, decimal? Total, IReadOnlyList<LiquidStep> Steps);

/// <summary>How the liquid gross (accounts and receivables, no debts) moved month by month, each snapshot counted at its own rates.</summary>
public static class MonthlyLiquidChanges
{
    /// <summary>
    /// Newest month first. A month is counted from the last snapshot before it; the very first month from its own first
    /// snapshot, and is left out when that is its only one. Months without a snapshot are left out.
    /// </summary>
    public static IReadOnlyList<MonthLiquidChange> Of(ValuationUnit unit, IReadOnlyList<Snapshot> snapshots,
        IReadOnlyDictionary<AssetId, Asset> assets, PeriodCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(snapshots);
        ArgumentNullException.ThrowIfNull(assets);
        ArgumentNullException.ThrowIfNull(calendar);
        var months = new List<MonthLiquidChange>();
        Snapshot? before = null;
        foreach (var month in snapshots.OrderBy(s => s.Date).GroupBy(s => calendar.MonthOf(s.Date)))
        {
            var inMonth = month.ToArray();
            var chain = before is null ? inMonth : [before, .. inMonth];
            before = inMonth[^1];
            if (chain.Length < 2)
            {
                continue;
            }

            var totals = chain.Select(s => SnapshotValuation.In(s, unit, assets)).ToArray();
            LiquidStep[] steps = inMonth.Length < 2
                ? []
                : [.. Enumerable.Range(1, chain.Length - 1).Select(i => new LiquidStep(chain[i].Date, Change(totals[i - 1], totals[i])))];
            months.Add(new MonthLiquidChange(month.Key, Change(totals[0], totals[^1]), steps));
        }

        months.Reverse();
        return months;
    }

    private static decimal? Change(SnapshotTotals? from, SnapshotTotals? to) => to?.LiquidAssets - from?.LiquidAssets;
}
