using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Snapshots;
using static HomeCoffer.Domain.Tests.Assets.AssetFixture;
using static HomeCoffer.Domain.Tests.Snapshots.SnapshotFixture;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Snapshots;

public sealed class MetalValuationTests
{
    private static readonly ValuationUnit SilverGram = ValuationUnit.MetalGram(Metal.Silver);

    private static Asset Quarters() => Gold() with { Metal = new MetalSpec(Metal.Gold, MetalForm.Quarter, null) };

    private static Asset Silver() => Gold() with { Metal = new MetalSpec(Metal.Silver, MetalForm.Custom, WeightUnit.Gram, 0.925m) };

    [Fact]
    public void Metal_units_parse_and_name_their_metal()
    {
        Assert.Equal(SilverGram, ValuationUnit.Parse("XAG-g"));
        Assert.Equal(Metal.Silver, SilverGram.Metal);
        Assert.True(ValuationUnit.GoldGram.IsMetal);
        Assert.Null(Lira.Metal);
        Assert.Throws<InvalidOperationException>(() => SilverGram.AsCurrency);
    }

    [Fact]
    public void A_metal_figure_is_counted_as_pure_grams_of_its_metal()
    {
        var quarters = Quarters();
        var silver = Silver();
        var line = new SnapshotAccountLine(quarters.Id, 10);

        Assert.Equal(ValuationUnit.GoldGram, SnapshotRules.UnitOf(quarters, line));
        Assert.Equal(16.0417m, Math.Round(SnapshotRules.Worth(quarters, line), 4));
        Assert.Equal(SilverGram, SnapshotRules.UnitOf(silver, new SnapshotAccountLine(silver.Id, 1000)));
        Assert.Equal(925m, SnapshotRules.Worth(silver, new SnapshotAccountLine(silver.Id, 1000)));
    }

    [Fact]
    public void Valuation_and_the_metal_totals_use_pure_grams()
    {
        var quarters = Quarters();
        var silver = Silver();
        var rates = RateTable.FromShown(Lira, new Dictionary<ValuationUnit, decimal>
        {
            [ValuationUnit.Usd] = 40m, [ValuationUnit.GoldGram] = 3000m, [SilverGram] = 40m,
        });
        var snapshot = new Snapshot(SnapshotId.New(), D(2026, 6, 1), rates,
            [new SnapshotAccountLine(quarters.Id, 6), new SnapshotAccountLine(silver.Id, 1000)], []);
        var assets = new[] { quarters, silver }.ToDictionary(a => a.Id);

        var totals = SnapshotValuation.In(snapshot, Lira, assets)!;
        Assert.Equal(6 * 1.75m * 22 / 24 * 3000 + 925 * 40, Math.Round(totals.MoneyAssets, 8));

        var columns = SnapshotTable.Columns([snapshot], assets, Lira).Where(c => c.Group == SnapshotColumnGroup.CurrencyTotals).ToArray();
        Assert.Equal([ValuationUnit.GoldGram, SilverGram], columns.Select(c => c.Unit!.Value));
        Assert.Equal(925m, SnapshotTable.CurrencyTotal(snapshot, columns[1], assets));
    }

    [Fact]
    public void Rates_remember_which_were_typed_by_hand()
    {
        var rates = RateTable.FromShown(Lira, new Dictionary<ValuationUnit, decimal>
        {
            [ValuationUnit.Usd] = 40m, [ValuationUnit.GoldGram] = 3000m,
        }, [ValuationUnit.GoldGram]);

        Assert.True(rates.IsByHand(ValuationUnit.GoldGram));
        Assert.False(rates.IsByHand(Lira));
        Assert.NotEqual(Rates(), rates);
        Assert.True(RateTable.FromShown(Lira, new Dictionary<ValuationUnit, decimal> { [ValuationUnit.Usd] = 40m }, [ValuationUnit.Usd])
            .IsByHand(Lira));
        Assert.Empty(new RateTable(new Dictionary<ValuationUnit, decimal>(), [SilverGram]).ByHand);
    }
}
