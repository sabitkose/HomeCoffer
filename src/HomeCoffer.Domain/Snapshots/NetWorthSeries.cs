using HomeCoffer.Domain.Assets;

namespace HomeCoffer.Domain.Snapshots;

/// <summary>One snapshot counted in a unit: the point the history chart draws.</summary>
public sealed record NetWorthPoint(SnapshotId Snapshot, DateOnly Date, decimal Gross, decimal Debt, decimal Net);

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
                points.Add(new NetWorthPoint(snapshot.Id, snapshot.Date, totals.TotalAssets, totals.TotalDebt, totals.NetWorth));
            }
        }

        return points;
    }

    /// <summary>True when the net worth rose or fell by more than ten times within the points; needs positive values.</summary>
    public static bool SuggestsLogScale(IReadOnlyList<NetWorthPoint> points)
    {
        ArgumentNullException.ThrowIfNull(points);
        var positive = points.Where(p => p.Net > 0).Select(p => p.Net).ToArray();
        return positive.Length > 1 && positive.Max() / positive.Min() > LogSuggestionFactor;
    }
}
