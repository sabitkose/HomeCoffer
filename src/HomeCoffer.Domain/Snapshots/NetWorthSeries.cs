using HomeCoffer.Domain.Assets;

namespace HomeCoffer.Domain.Snapshots;

/// <summary>One snapshot counted in a unit: the point the history chart draws, with its subtotals and liquid net worth.</summary>
public sealed record NetWorthPoint(SnapshotId Snapshot, DateOnly Date, decimal Gross, decimal Debt, decimal Net,
    decimal MoneyAssets = 0, decimal Investments = 0, decimal Valuables = 0, decimal Receivables = 0, decimal LiquidNet = 0);

/// <summary>One point of a unit's line in the comparison view: the net worth's change since the first point of the range.</summary>
public sealed record ComparisonPoint(SnapshotId Snapshot, DateOnly Date, decimal Percent);

/// <summary>One unit's line in the comparison view.</summary>
public sealed record ComparisonLine(ValuationUnit Unit, IReadOnlyList<ComparisonPoint> Points);

/// <summary>The history chart's time range, counted back from the newest snapshot; <see cref="All"/> has no limit.</summary>
public enum ChartRange
{
    OneYear,
    ThreeYears,
    FiveYears,
    All,
}

/// <summary>The history chart's points for one valuation unit.</summary>
public static class NetWorthSeries
{
    /// <summary>The value must change by more than this factor within the range before the chart suggests a log scale.</summary>
    public const decimal LogSuggestionFactor = 10m;

    /// <summary>
    /// The snapshots inside <paramref name="range"/> (counted back from the newest one) in date order, each counted in
    /// <paramref name="unit"/>; a snapshot that cannot be counted in it (a missing rate) is left out.
    /// </summary>
    public static IReadOnlyList<NetWorthPoint> Of(IReadOnlyList<Snapshot> snapshots, ValuationUnit unit, ChartRange range,
        IReadOnlyDictionary<AssetId, Asset> assets)
    {
        ArgumentNullException.ThrowIfNull(snapshots);
        ArgumentNullException.ThrowIfNull(assets);
        if (snapshots.Count == 0)
        {
            return [];
        }

        var newest = snapshots.Max(s => s.Date);
        DateOnly? from = range switch
        {
            ChartRange.OneYear => newest.AddYears(-1),
            ChartRange.ThreeYears => newest.AddYears(-3),
            ChartRange.FiveYears => newest.AddYears(-5),
            _ => null,
        };
        var points = new List<NetWorthPoint>();
        foreach (var snapshot in snapshots.Where(s => from is null || s.Date >= from).OrderBy(s => s.Date))
        {
            if (SnapshotValuation.In(snapshot, unit, assets) is { } totals)
            {
                points.Add(new NetWorthPoint(snapshot.Id, snapshot.Date, totals.TotalAssets, totals.TotalDebt, totals.NetWorth, totals.MoneyAssets,
                    totals.Investments, totals.Valuables, totals.Receivables, totals.LiquidNet));
            }
        }

        return points;
    }

    /// <summary>
    /// Each unit's change in percent since its first point in the range, so units of different scale compare; the value counted
    /// is net worth, or gross when <paramref name="gross"/> (an owner filter hides debts). A unit whose first value is not
    /// positive has no percentage and is left out.
    /// </summary>
    public static IReadOnlyList<ComparisonLine> Compare(IReadOnlyList<Snapshot> snapshots, IEnumerable<ValuationUnit> units, ChartRange range,
        IReadOnlyDictionary<AssetId, Asset> assets, bool gross = false)
    {
        ArgumentNullException.ThrowIfNull(units);
        var lines = new List<ComparisonLine>();
        foreach (var unit in units)
        {
            var points = Of(snapshots, unit, range, assets);
            decimal Value(NetWorthPoint p) => gross ? p.Gross : p.Net;
            if (points.Count == 0 || Value(points[0]) <= 0)
            {
                continue;
            }

            var start = Value(points[0]);
            lines.Add(new ComparisonLine(unit, [.. points.Select(p => new ComparisonPoint(p.Snapshot, p.Date, (Value(p) - start) / start * 100m))]));
        }

        return lines;
    }

    /// <summary>True when the net worth rose or fell by more than ten times within the points; needs positive values.</summary>
    public static bool SuggestsLogScale(IReadOnlyList<NetWorthPoint> points)
    {
        ArgumentNullException.ThrowIfNull(points);
        var positive = points.Where(p => p.Net > 0).Select(p => p.Net).ToArray();
        return positive.Length > 1 && positive.Max() / positive.Min() > LogSuggestionFactor;
    }
}
