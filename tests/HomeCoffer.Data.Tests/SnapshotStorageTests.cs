using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Snapshots;
using static HomeCoffer.Data.Tests.StoreFixture;

namespace HomeCoffer.Data.Tests;

public sealed class SnapshotStorageTests : IDisposable
{
    private static readonly ValuationUnit Lira = ValuationUnit.Of(Try);
    private readonly BudgetDatabase _database = BudgetDatabase.OpenInMemory();
    private readonly BudgetStore _store;
    private readonly Asset _wallet = BalanceAccountStorageTests.Wallet();
    private readonly Asset _car = new(AssetId.New(), "Car", AssetKind.Car, null, Try, new StartPosition(1, 500000, D(2025, 1, 1)));
    private readonly Asset _gold = AssetStorageTests.Gold(); // 20 g from 1 June 2025

    public SnapshotStorageTests()
    {
        _store = NewStore(_database);
        _store.AddAsset(_wallet);
        _store.AddAsset(_car);
        _store.AddAsset(_gold);
    }

    public void Dispose()
    {
        ReplayAssert.Matches(_database);
        _database.Dispose();
    }

    /// <summary>1 USD = 40 TRY, 1 g gold = 3,000 TRY.</summary>
    private static RateTable Rates() => RateTable.FromShown(Lira, new Dictionary<ValuationUnit, decimal>
    {
        [ValuationUnit.Usd] = 40m, [ValuationUnit.GoldGram] = 3000m,
    });

    private Snapshot Snapshot(DateOnly date, decimal wallet = 2000) => new(SnapshotId.New(), date, Rates(),
        [new SnapshotAccountLine(_wallet.Id, wallet), new SnapshotAccountLine(_car.Id, 9000, Usd), new SnapshotAccountLine(_gold.Id, 20)],
        [
            new SnapshotDebtLine(Guid.NewGuid(), DebtSide.Debt, DebtSource.Loan, Guid.NewGuid(), "Home loan", TL(250000), Corrected: true),
            new SnapshotDebtLine(Guid.NewGuid(), DebtSide.Debt, DebtSource.Overdue, null, null, TL(900)),
            new SnapshotDebtLine(Guid.NewGuid(), DebtSide.Receivable, DebtSource.PersonalDebt, Guid.NewGuid(), "Friend", TL(8000)),
        ]);

    private static void AssertSame(Snapshot expected, Snapshot actual)
    {
        Assert.Equal(expected.Id, actual.Id);
        Assert.Equal(expected.Date, actual.Date);
        Assert.Equal(expected.Rates, actual.Rates);
        Assert.Equal(expected.Accounts, actual.Accounts);
        Assert.Equal(expected.Lines, actual.Lines);
    }

    [Fact]
    public void The_history_keeps_every_saved_version_oldest_first()
    {
        var first = Snapshot(D(2026, 6, 1));
        _store.AddSnapshot(first);
        _store.AddSnapshot(Snapshot(D(2026, 5, 15)));
        var second = first with { Date = D(2026, 6, 2), Accounts = [new SnapshotAccountLine(_wallet.Id, 2500)], Lines = [] };
        _store.UpdateSnapshot(second);

        var history = _store.LoadSnapshotHistory(first.Id);

        Assert.Equal(2, history.Count);
        AssertSame(first, history[0].Snapshot);
        AssertSame(second, history[1].Snapshot);
        Assert.True(history[0].At <= history[1].At);
    }

    [Fact]
    public void A_snapshot_round_trips()
    {
        var snapshot = Snapshot(D(2026, 6, 1));

        _store.AddSnapshot(snapshot);

        AssertSame(snapshot, Assert.Single(_store.LoadSnapshots()));
        Assert.Equal("SnapshotAdded", Log(_database)[^1].Kind);
        Assert.Equal([D(2026, 6, 1)], _store.CountDates(_wallet.Id));
        Assert.True(_store.IsCounted(_gold.Id));
    }

    [Fact]
    public void Snapshots_load_by_date()
    {
        var later = Snapshot(D(2026, 6, 1));
        var earlier = Snapshot(D(2026, 5, 1));
        _store.AddSnapshot(later);
        _store.AddSnapshot(earlier);

        Assert.Equal([earlier.Id, later.Id], _store.LoadSnapshots().Select(s => s.Id));
    }

    [Fact]
    public void Updating_replaces_every_row()
    {
        var snapshot = Snapshot(D(2026, 6, 1));
        _store.AddSnapshot(snapshot);
        var changed = snapshot with { Date = D(2026, 5, 31), Accounts = [new SnapshotAccountLine(_wallet.Id, 2500)], Lines = [] };

        _store.UpdateSnapshot(changed);

        AssertSame(changed, Assert.Single(_store.LoadSnapshots()));
        Assert.Equal("SnapshotChanged", Log(_database)[^1].Kind);
        Assert.Equal(0L, _database.Scalar("SELECT COUNT(*) FROM snapshot_lines;"));
        Assert.Throws<KeyNotFoundException>(() => _store.UpdateSnapshot(Snapshot(D(2026, 4, 1))));
    }

    [Fact]
    public void Deleting_removes_the_rows_with_it()
    {
        var snapshot = Snapshot(D(2026, 6, 1));
        _store.AddSnapshot(snapshot);

        _store.DeleteSnapshot(snapshot.Id);

        Assert.Empty(_store.LoadSnapshots());
        Assert.Equal("SnapshotDeleted", Log(_database)[^1].Kind);
        Assert.Equal(0L, _database.Scalar("SELECT (SELECT COUNT(*) FROM snapshot_rates) + (SELECT COUNT(*) FROM snapshot_accounts) + (SELECT COUNT(*) FROM snapshot_lines);"));
        Assert.Throws<KeyNotFoundException>(() => _store.DeleteSnapshot(snapshot.Id));
    }

    [Fact]
    public void A_snapshot_breaking_a_rule_is_refused()
    {
        _store.AddSnapshot(Snapshot(D(2026, 6, 1)));

        SnapshotProblem Refused(Snapshot s) => Assert.Throws<SnapshotRefusedException>(() => _store.AddSnapshot(s)).Problem;

        Assert.Equal(SnapshotProblem.DateTaken, Refused(Snapshot(D(2026, 6, 1))));
        Assert.Equal(SnapshotProblem.InFuture, Refused(Snapshot(D(2026, 7, 1))));
        Assert.Equal(SnapshotProblem.RateMissing, Refused(Snapshot(D(2026, 5, 1)) with { Rates = RateTable.Empty }));
        Assert.Equal(SnapshotProblem.NotEligible, Refused(Snapshot(D(2025, 5, 1))));
        Assert.Single(_store.LoadSnapshots());
    }

    [Fact]
    public void A_counted_account_cannot_be_deleted_or_change_kind_or_currency()
    {
        _store.AddSnapshot(Snapshot(D(2026, 6, 1)));

        AssetProblem Refused(Action write) => Assert.Throws<AssetRefusedException>(write).Problem;

        Assert.Equal(AssetProblem.Counted, Refused(() => _store.DeleteAsset(_wallet.Id)));
        Assert.Equal(AssetProblem.Counted, Refused(() => _store.UpdateAsset(new Asset(_wallet.Id, "Wallet", AssetKind.Cash, Usd, Usd))));
        Assert.Equal(AssetProblem.Counted, Refused(() => _store.UpdateAsset(new Asset(_car.Id, "Car", AssetKind.Home, null, Try, _car.Start))));
        _store.UpdateAsset(new Asset(_wallet.Id, "Purse", AssetKind.Cash, Try, Try));
        Assert.Equal("Purse", _store.LoadAssetState(_wallet.Id).Asset.Name);
    }

    [Fact]
    public void A_change_that_leaves_a_snapshot_counting_an_account_outside_its_life_is_refused()
    {
        _store.AddSnapshot(Snapshot(D(2026, 6, 1)));

        AssetProblem Refused(Action write) => Assert.Throws<AssetRefusedException>(write).Problem;

        Assert.Equal(AssetProblem.Invalidates, Refused(() =>
            _store.AddTrade(new AssetTrade(Guid.NewGuid(), _gold.Id, TradeKind.Sell, D(2026, 5, 1), 20, TL(70000)))));
        Assert.Equal(AssetProblem.Invalidates, Refused(() =>
            _store.UpdateAsset(new Asset(_gold.Id, "Gold", AssetKind.Metal, null, Try, new StartPosition(20, 60000, D(2026, 6, 5))))));
        Assert.Equal(AssetProblem.CloseBeforeSnapshot, Refused(() => _store.CloseAsset(_wallet.Id, D(2026, 6, 1))));
        _store.CloseAsset(_wallet.Id, D(2026, 6, 2));
        Assert.Equal(D(2026, 6, 2), _store.LoadAssetState(_wallet.Id).Asset.CloseDate);
    }

    [Fact]
    public void A_trade_edit_that_leaves_a_snapshot_counting_an_account_outside_its_life_is_refused()
    {
        var silver = new Asset(AssetId.New(), "Silver", AssetKind.Metal, null, Try);
        var purchase = new AssetTrade(Guid.NewGuid(), silver.Id, TradeKind.Buy, D(2026, 3, 1), 10, TL(5000));
        _store.AddAsset(silver);
        _store.AddTrade(purchase);
        var snapshot = new Snapshot(SnapshotId.New(), D(2026, 6, 1), Rates(), [new SnapshotAccountLine(silver.Id, 10)], []);
        _store.AddSnapshot(snapshot);
        var logged = Log(_database).Count;

        AssetProblem Refused(Action write) => Assert.Throws<AssetRefusedException>(write).Problem;

        Assert.Equal(AssetProblem.Invalidates, Refused(() => _store.UpdateTrade(new AssetTrade(purchase.Id, silver.Id, TradeKind.Buy, D(2026, 6, 5), 10, TL(5000)))));
        Assert.Equal(AssetProblem.Invalidates, Refused(() => _store.DeleteTrade(purchase.Id)));
        Assert.Equal(logged, Log(_database).Count);
        Assert.Equal([purchase], _store.LoadAssetState(silver.Id).Trades);
    }

    [Fact]
    public void A_snapshot_alone_makes_the_database_not_empty()
    {
        using var database = BudgetDatabase.OpenInMemory();
        var store = NewStore(database);

        store.AddSnapshot(new Snapshot(SnapshotId.New(), D(2026, 6, 1), RateTable.Empty, [], []));

        Assert.False(store.IsEmpty);
    }

    [Fact]
    public void Rates_typed_by_hand_round_trip()
    {
        var snapshot = Snapshot(D(2026, 6, 1)) with
        {
            Rates = RateTable.FromShown(Lira, new Dictionary<ValuationUnit, decimal>
            {
                [ValuationUnit.Usd] = 40m, [ValuationUnit.GoldGram] = 3100m,
            }, [ValuationUnit.GoldGram]),
        };

        _store.AddSnapshot(snapshot);

        Assert.True(Assert.Single(_store.LoadSnapshots()).Rates.IsByHand(ValuationUnit.GoldGram));
        Assert.Contains("\"ratesByHand\":[\"XAU-g\"]", Log(_database)[^1].Payload, StringComparison.Ordinal);
    }
}
