using HomeCoffer.Domain.Assets;

namespace HomeCoffer.Domain.Snapshots;

/// <summary>A net worth change between two snapshots; <see cref="Percent"/> is null when the earlier net worth is zero.</summary>
public sealed record NetWorthChange(decimal Amount, decimal? Percent);

/// <summary>
/// A dashboard card: the newest snapshot counted in <see cref="Unit"/>, its net worth at today's rates, and the changes
/// since the previous snapshot and since the year's start. Each figure is null when it cannot be counted.
/// </summary>
public sealed record NetWorthCard(ValuationUnit Unit, SnapshotTotals? Latest, decimal? NetAtTodaysRates, NetWorthChange? SincePrevious,
    NetWorthChange? SinceYearStart);

/// <summary>The dashboard's net worth cards, counted from the snapshots.</summary>
public static class NetWorthCards
{
    /// <summary>One card per unit; empty without snapshots. <paramref name="todaysRates"/> null hides the today's-rate figure.</summary>
    public static IReadOnlyList<NetWorthCard> Of(IReadOnlyList<ValuationUnit> units, IReadOnlyList<Snapshot> snapshots,
        IReadOnlyDictionary<AssetId, Asset> assets, DateOnly yearStart, RateTable? todaysRates)
    {
        ArgumentNullException.ThrowIfNull(units);
        ArgumentNullException.ThrowIfNull(snapshots);
        ArgumentNullException.ThrowIfNull(assets);
        var byDate = snapshots.OrderBy(s => s.Date).ToArray();
        if (byDate.Length == 0)
        {
            return [];
        }

        var latest = byDate[^1];
        var previous = byDate.Length > 1 ? byDate[^2] : null;
        var yearBase = YearStartBase(byDate, yearStart);
        return units.Select(unit =>
        {
            var totals = SnapshotValuation.In(latest, unit, assets);
            var today = todaysRates is null ? null : SnapshotValuation.In(unit, todaysRates, latest.Accounts, latest.Lines, assets)?.NetWorth;
            return new NetWorthCard(unit, totals, today, Change(totals, previous, unit, assets),
                yearBase == latest ? null : Change(totals, yearBase, unit, assets));
        }).ToArray();
    }

    /// <summary>
    /// The snapshot the year's change is counted from: the last one on or before <paramref name="yearStart"/>, else the
    /// year's first one; null when there is neither.
    /// </summary>
    public static Snapshot? YearStartBase(IEnumerable<Snapshot> snapshots, DateOnly yearStart)
    {
        ArgumentNullException.ThrowIfNull(snapshots);
        var byDate = snapshots.OrderBy(s => s.Date).ToArray();
        return byDate.LastOrDefault(s => s.Date <= yearStart) ?? byDate.FirstOrDefault(s => s.Date > yearStart);
    }

    /// <summary>
    /// Today's rates: every rate the snapshots know (the newest wins), overlaid with the fetched quotes; null when nothing
    /// was fetched, so the card does not repeat the snapshot's own figure.
    /// </summary>
    public static RateTable? TodaysRates(IEnumerable<Snapshot> snapshots, IReadOnlyDictionary<ValuationUnit, RateQuote> fetched)
    {
        ArgumentNullException.ThrowIfNull(snapshots);
        ArgumentNullException.ThrowIfNull(fetched);
        if (fetched.Count == 0)
        {
            return null;
        }

        var rates = new Dictionary<ValuationUnit, decimal>(SnapshotPrefill.Rates(DateOnly.MaxValue, snapshots));
        foreach (var (unit, quote) in fetched)
        {
            rates[unit] = quote.UsdPerUnit;
        }

        return new RateTable(rates);
    }

    private static NetWorthChange? Change(SnapshotTotals? now, Snapshot? then, ValuationUnit unit, IReadOnlyDictionary<AssetId, Asset> assets)
    {
        if (now is null || then is null || SnapshotValuation.In(then, unit, assets) is not { } before)
        {
            return null;
        }

        var amount = now.NetWorth - before.NetWorth;
        return new NetWorthChange(amount, before.NetWorth == 0 ? null : amount / Math.Abs(before.NetWorth) * 100m);
    }
}
