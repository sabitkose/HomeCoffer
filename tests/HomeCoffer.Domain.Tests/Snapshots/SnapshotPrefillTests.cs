using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Snapshots;
using static HomeCoffer.Domain.Tests.Assets.AssetFixture;
using static HomeCoffer.Domain.Tests.Snapshots.SnapshotFixture;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Snapshots;

public sealed class SnapshotPrefillTests
{
    [Fact]
    public void An_account_starts_with_its_figure_in_the_latest_earlier_snapshot()
    {
        var wallet = Wallet();
        Snapshot[] snapshots =
        [
            Snap(D(2026, 4, 1), new SnapshotAccountLine(wallet.Id, 1500)),
            Snap(D(2026, 5, 1), new SnapshotAccountLine(wallet.Id, 2000)),
            Snap(D(2026, 7, 1), new SnapshotAccountLine(wallet.Id, 9999)),
        ];

        Assert.Equal(new SnapshotAccountLine(wallet.Id, 2000), SnapshotPrefill.Account(State(wallet), D(2026, 6, 10), snapshots));
        Assert.Equal(new SnapshotAccountLine(wallet.Id, 1500), SnapshotPrefill.Account(State(wallet), D(2026, 5, 1), snapshots));
    }

    [Fact]
    public void An_account_counted_for_the_first_time_starts_from_its_trades_and_values()
    {
        var gold = Gold(new StartPosition(20, 60000, D(2025, 6, 1)));
        var car = Car(new StartPosition(1, 500000, D(2025, 1, 1)));
        var funds = Funds();
        var date = D(2026, 6, 10);

        Assert.Equal(new SnapshotAccountLine(gold.Id, 25), SnapshotPrefill.Account(State(gold, Buy(gold, D(2026, 1, 5), 5, 17500)), date, []));
        Assert.Equal(new SnapshotAccountLine(car.Id, 500000, Try), SnapshotPrefill.Account(State(car), date, []));
        Assert.Equal(new SnapshotAccountLine(car.Id, 480000, Try),
            SnapshotPrefill.Account(State(car, [], [Value(car, D(2026, 5, 1), 480000), Value(car, D(2026, 7, 1), 1)]), date, []));
        Assert.Equal(new SnapshotAccountLine(funds.Id, 900, Usd),
            SnapshotPrefill.Account(State(funds, [Buy(funds, D(2026, 1, 5), 10, 30000)], [Value(funds, D(2026, 5, 1), 900, Usd)]), date, []));
        Assert.Null(SnapshotPrefill.Account(State(Wallet()), date, []));
    }

    [Fact]
    public void Rates_come_from_the_latest_earlier_snapshot_that_has_them()
    {
        var euro = ValuationUnit.Parse("EUR");
        var older = Snap(D(2026, 4, 1)) with { Rates = new RateTable(new Dictionary<ValuationUnit, decimal> { [Lira] = 0.03m, [euro] = 1.1m }) };
        var newer = Snap(D(2026, 5, 1)) with { Rates = new RateTable(new Dictionary<ValuationUnit, decimal> { [Lira] = 0.025m }) };
        var later = Snap(D(2026, 7, 1)) with { Rates = new RateTable(new Dictionary<ValuationUnit, decimal> { [Lira] = 0.02m }) };

        var rates = SnapshotPrefill.Rates(D(2026, 6, 10), [later, newer, older]);

        Assert.Equal(0.025m, rates[Lira]);
        Assert.Equal(1.1m, rates[euro]);
        Assert.Equal(2, rates.Count);
    }
}
