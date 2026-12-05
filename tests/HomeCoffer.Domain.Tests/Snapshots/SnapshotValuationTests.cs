using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Snapshots;
using static HomeCoffer.Domain.Tests.Assets.AssetFixture;
using static HomeCoffer.Domain.Tests.Snapshots.SnapshotFixture;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Snapshots;

public sealed class SnapshotValuationTests
{
    /// <summary>
    /// Wallet 2,000 TRY, bank 10,000 TRY, 100 USD, 10 g gold, funds 1,000 USD, car 500,000 TRY,
    /// a receivable of 8,000 TRY and a loan of 200,000 TRY.
    /// </summary>
    private static (Snapshot Snapshot, Dictionary<AssetId, Asset> Assets) Household()
    {
        Asset[] accounts = [Wallet(), Bank(), DollarAccount(), Gold(), Funds(), Car()];
        var lines = new SnapshotAccountLine[]
        {
            new(accounts[0].Id, 2000), new(accounts[1].Id, 10000), new(accounts[2].Id, 100), new(accounts[3].Id, 10),
            new(accounts[4].Id, 1000, Usd), new(accounts[5].Id, 500000, Try),
        };
        var snapshot = new Snapshot(SnapshotId.New(), D(2026, 6, 1), Rates(), lines, [Receivable("Friend", 8000), Debt("Home loan", 200000)]);
        return (snapshot, accounts.ToDictionary(a => a.Id));
    }

    [Fact]
    public void The_totals_add_up_by_subtotal_in_the_main_currency()
    {
        var (snapshot, assets) = Household();

        var totals = SnapshotValuation.In(snapshot, Lira, assets)!;

        Assert.Equal(46000m, Math.Round(totals.MoneyAssets, 8));
        Assert.Equal(40000m, Math.Round(totals.Investments, 8));
        Assert.Equal(500000m, Math.Round(totals.Valuables, 8));
        Assert.Equal(8000m, Math.Round(totals.Receivables, 8));
        Assert.Equal(594000m, Math.Round(totals.TotalAssets, 8));
        Assert.Equal(200000m, Math.Round(totals.TotalDebt, 8));
        Assert.Equal(394000m, Math.Round(totals.NetWorth, 8));
    }

    [Fact]
    public void The_same_snapshot_is_counted_in_dollars_and_in_gold()
    {
        var (snapshot, assets) = Household();

        Assert.Equal(9850m, Math.Round(SnapshotValuation.In(snapshot, ValuationUnit.Usd, assets)!.NetWorth, 8));
        Assert.Equal(131.33m, Math.Round(SnapshotValuation.In(snapshot, GoldGram, assets)!.NetWorth, 2));
    }

    [Fact]
    public void A_missing_rate_gives_no_totals()
    {
        var (snapshot, assets) = Household();

        Assert.Null(SnapshotValuation.In(snapshot, ValuationUnit.Parse("EUR"), assets));
        Assert.Null(SnapshotValuation.In(snapshot with { Rates = RateTable.Empty }, ValuationUnit.Usd, assets));
    }
}
