using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Snapshots;
using static HomeCoffer.Domain.Tests.Assets.AssetFixture;
using static HomeCoffer.Domain.Tests.Snapshots.SnapshotFixture;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Snapshots;

/// <summary>A wallet counted at 1 USD = 40 TRY.</summary>
public sealed class NetWorthSeriesTests
{
    private static readonly Asset Account = Wallet();
    private static readonly Dictionary<AssetId, Asset> Assets = new() { [Account.Id] = Account };

    private static Snapshot Count(DateOnly date, decimal lira) => Snap(date, new SnapshotAccountLine(Account.Id, lira));

    [Fact]
    public void Without_snapshots_there_are_no_points() =>
        Assert.Empty(NetWorthSeries.Of([], Lira, ChartRange.All, Assets));

    [Fact]
    public void Points_come_in_date_order_counted_in_the_unit()
    {
        var points = NetWorthSeries.Of([Count(D(2026, 6, 1), 4000), Count(D(2026, 3, 1), 2000)], ValuationUnit.Usd, ChartRange.All, Assets);

        Assert.Equal([D(2026, 3, 1), D(2026, 6, 1)], points.Select(p => p.Date));
        Assert.Equal([50m, 100m], points.Select(p => p.Gross));
        Assert.Equal([50m, 100m], points.Select(p => p.Net));
        Assert.All(points, p => Assert.Equal(0m, p.Debt));
    }

    [Fact]
    public void The_range_counts_back_from_the_newest_snapshot()
    {
        var snapshots = new[] { Count(D(2021, 1, 1), 1), Count(D(2023, 6, 1), 2), Count(D(2025, 7, 1), 3), Count(D(2026, 6, 1), 4) };

        Assert.Equal([3m, 4m], NetWorthSeries.Of(snapshots, Lira, ChartRange.OneYear, Assets).Select(p => p.Net));
        Assert.Equal([2m, 3m, 4m], NetWorthSeries.Of(snapshots, Lira, ChartRange.ThreeYears, Assets).Select(p => p.Net));
        Assert.Equal([2m, 3m, 4m], NetWorthSeries.Of(snapshots, Lira, ChartRange.FiveYears, Assets).Select(p => p.Net));
        Assert.Equal(4, NetWorthSeries.Of(snapshots, Lira, ChartRange.All, Assets).Count);
    }

    [Fact]
    public void A_tenfold_change_suggests_the_log_scale()
    {
        Assert.True(NetWorthSeries.SuggestsLogScale(NetWorthSeries.Of([Count(D(2024, 1, 1), 100), Count(D(2026, 1, 1), 1500)], Lira, ChartRange.All, Assets)));
        Assert.False(NetWorthSeries.SuggestsLogScale(NetWorthSeries.Of([Count(D(2024, 1, 1), 100), Count(D(2026, 1, 1), 1000)], Lira, ChartRange.All, Assets)));
        Assert.False(NetWorthSeries.SuggestsLogScale(NetWorthSeries.Of([Count(D(2026, 1, 1), 100)], Lira, ChartRange.All, Assets)));
    }
}
