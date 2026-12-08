using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Snapshots;
using static HomeCoffer.Domain.Tests.Assets.AssetFixture;
using static HomeCoffer.Domain.Tests.Snapshots.SnapshotFixture;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Snapshots;

/// <summary>A wallet counted at 1 USD = 40 TRY; the year starts on 1 January 2026.</summary>
public sealed class NetWorthCardsTests
{
    private static readonly Asset Account = Wallet();
    private static readonly Dictionary<AssetId, Asset> Assets = new() { [Account.Id] = Account };
    private static readonly DateOnly YearStart = D(2026, 1, 1);

    private static Snapshot Count(DateOnly date, decimal lira) => Snap(date, new SnapshotAccountLine(Account.Id, lira));

    private static NetWorthCard Card(ValuationUnit unit, RateTable? today, params Snapshot[] snapshots) =>
        NetWorthCards.Of([unit], snapshots, Assets, YearStart, today).Single();

    [Fact]
    public void No_snapshot_makes_no_card() =>
        Assert.Empty(NetWorthCards.Of([Lira], [], Assets, YearStart, null));

    [Fact]
    public void The_card_counts_the_newest_snapshot_and_its_changes()
    {
        var card = Card(Lira, null, Count(D(2025, 12, 1), 8000), Count(D(2026, 3, 1), 10000), Count(D(2026, 6, 1), 12000));

        Assert.Equal(12000m, card.Latest!.NetWorth);
        Assert.Null(card.NetAtTodaysRates);
        Assert.Equal(new NetWorthChange(2000m, 20m), card.SincePrevious);
        Assert.Equal(new NetWorthChange(4000m, 50m), card.SinceYearStart);
    }

    [Fact]
    public void Each_unit_is_counted_in_itself()
    {
        var card = Card(ValuationUnit.Usd, null, Count(D(2026, 5, 1), 4000), Count(D(2026, 6, 1), 2000));

        Assert.Equal(50m, card.Latest!.NetWorth);
        Assert.Equal(new NetWorthChange(-50m, -50m), card.SincePrevious);
    }

    [Fact]
    public void Without_a_count_before_the_year_its_first_count_is_the_base()
    {
        var march = Count(D(2026, 3, 1), 10000);

        Assert.Same(march, NetWorthCards.YearStartBase([Count(D(2026, 6, 1), 1), march], YearStart));
        Assert.Equal(new NetWorthChange(2000m, 20m), Card(Lira, null, march, Count(D(2026, 6, 1), 12000)).SinceYearStart);
    }

    [Fact]
    public void A_single_snapshot_has_no_changes()
    {
        var card = Card(Lira, null, Count(D(2026, 6, 1), 12000));

        Assert.Null(card.SincePrevious);
        Assert.Null(card.SinceYearStart);
    }

    [Fact]
    public void A_zero_base_has_no_percent() =>
        Assert.Equal(new NetWorthChange(500m, null), Card(Lira, null, Count(D(2026, 5, 1), 0), Count(D(2026, 6, 1), 500)).SincePrevious);

    [Fact]
    public void A_unit_without_a_rate_has_no_figures()
    {
        var euro = ValuationUnit.Of(Domain.Monetary.Currency.Parse("EUR"));

        var card = Card(euro, null, Count(D(2026, 5, 1), 1), Count(D(2026, 6, 1), 2));

        Assert.Null(card.Latest);
        Assert.Null(card.SincePrevious);
    }

    [Fact]
    public void Todays_rates_overlay_the_known_ones_and_count_the_same_balances()
    {
        var june = Count(D(2026, 6, 1), 12000);
        var today = NetWorthCards.TodaysRates([june], new Dictionary<ValuationUnit, RateQuote> { [Lira] = new(1m / 48m, D(2026, 6, 10)) })!;

        Assert.Equal(250m, Math.Round(Card(ValuationUnit.Usd, today, june).NetAtTodaysRates!.Value, 8));
        Assert.Equal(Rates().RateOf(GoldGram), today.RateOf(GoldGram));
    }

    [Fact]
    public void Nothing_fetched_means_no_todays_rates() =>
        Assert.Null(NetWorthCards.TodaysRates([Count(D(2026, 6, 1), 1)], new Dictionary<ValuationUnit, RateQuote>()));
}
