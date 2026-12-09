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

    [Fact]
    public void Liquid_net_counts_liquid_accounts_and_receivables_minus_every_debt_but_the_loans()
    {
        var house = new Asset(AssetId.New(), "House", AssetKind.Home, null, Try);
        var assets = new Dictionary<AssetId, Asset> { [Account.Id] = Account, [house.Id] = house };
        var snapshot = Snap(D(2026, 6, 1), new SnapshotAccountLine(Account.Id, 4000m), new SnapshotAccountLine(house.Id, 100000m)) with
        {
            Lines = [Debt("Mortgage", 50000m), Debt("Card", 1000m, DebtSource.Card), Receivable("Ali", 500m)],
        };

        var point = Assert.Single(NetWorthSeries.Of([snapshot], Lira, ChartRange.All, assets));

        Assert.Equal(3500m, point.LiquidNet); // 4,000 wallet + 500 receivable − 1,000 card
        Assert.Equal(104500m - 51000m, point.Net);
        Assert.Equal(4000m, point.MoneyAssets);
        Assert.Equal(500m, point.Receivables);
    }

    [Fact]
    public void Comparison_is_the_percent_change_since_the_first_point_in_each_unit()
    {
        var lines = NetWorthSeries.Compare([Count(D(2026, 1, 1), 4000), Count(D(2026, 6, 1), 5600)], [Lira, ValuationUnit.Usd], ChartRange.All, Assets);

        Assert.Equal([Lira, ValuationUnit.Usd], lines.Select(l => l.Unit));
        Assert.Equal([0m, 40m], lines[0].Points.Select(p => p.Percent));
        Assert.Equal([0m, 40m], lines[1].Points.Select(p => p.Percent));
    }

    [Fact]
    public void Comparison_skips_a_unit_that_starts_at_zero()
    {
        var lines = NetWorthSeries.Compare([Count(D(2026, 1, 1), 0), Count(D(2026, 6, 1), 5600)], [Lira], ChartRange.All, Assets);

        Assert.Empty(lines);
    }
}
