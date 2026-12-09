using HomeCoffer.Domain.Assets;
using static HomeCoffer.Data.Tests.StoreFixture;

namespace HomeCoffer.Data.Tests;

public sealed class AssetTradeStorageTests : IDisposable
{
    private readonly BudgetDatabase _database = BudgetDatabase.OpenInMemory();
    private readonly BudgetStore _store;
    private readonly Asset _gold = AssetStorageTests.Gold();

    public AssetTradeStorageTests()
    {
        _store = NewStore(_database);
        _store.AddAsset(_gold);
    }

    public void Dispose()
    {
        ReplayAssert.Matches(_database);
        _database.Dispose();
    }

    private AssetTrade Trade(TradeKind kind, DateOnly date, decimal quantity, decimal amount) =>
        new(Guid.NewGuid(), _gold.Id, kind, date, quantity, TL(amount));

    private AssetValue Value(DateOnly date, decimal amount) => new(Guid.NewGuid(), _gold.Id, date, TL(amount));

    private AssetRefusedException Refused(Action write)
    {
        var count = Log(_database).Count;
        var refusal = Assert.Throws<AssetRefusedException>(write);
        Assert.Equal(count, Log(_database).Count);
        return refusal;
    }

    [Fact]
    public void Trades_round_trip_in_date_order()
    {
        var sale = Trade(TradeKind.Sell, D(2026, 3, 1), 5, 16000);
        var purchase = Trade(TradeKind.Buy, D(2026, 1, 5), 2.5m, 8000);

        _store.AddTrade(sale);
        _store.AddTrade(purchase);

        Assert.Equal([purchase, sale], _store.LoadAssetState(_gold.Id).Trades);
        Assert.Equal(["AssetAdded", "TradeAdded", "TradeAdded"], Log(_database).Select(r => r.Kind));
        Assert.Contains("\"quantity\":\"2.5\"", Log(_database)[^1].Payload, StringComparison.Ordinal);
    }

    [Fact]
    public void A_sale_above_the_holdings_is_refused()
    {
        Assert.Equal(AssetProblem.Oversold, Refused(() => _store.AddTrade(Trade(TradeKind.Sell, D(2026, 3, 1), 21, 70000))).Problem);
        Assert.Empty(_store.LoadAssetState(_gold.Id).Trades);
    }

    [Fact]
    public void A_trade_before_the_start_or_after_today_is_refused()
    {
        Assert.Equal(AssetProblem.BeforeStart, Refused(() => _store.AddTrade(Trade(TradeKind.Buy, D(2025, 5, 31), 1, 3000))).Problem);
        Assert.Equal(AssetProblem.InFuture, Refused(() => _store.AddTrade(Trade(TradeKind.Buy, D(2026, 6, 11), 1, 3000))).Problem);
    }

    [Fact]
    public void A_trade_in_another_currency_is_a_programming_error()
    {
        Assert.Throws<ArgumentException>(() =>
            _store.AddTrade(new AssetTrade(Guid.NewGuid(), _gold.Id, TradeKind.Buy, D(2026, 1, 5), 1, Dollars(100))));
    }

    [Fact]
    public void A_trade_can_be_edited_while_the_history_stays_valid()
    {
        var sale = Trade(TradeKind.Sell, D(2026, 3, 1), 5, 16000);
        _store.AddTrade(sale);
        var changed = new AssetTrade(sale.Id, _gold.Id, TradeKind.Sell, D(2026, 3, 2), 20, TL(64000));

        _store.UpdateTrade(changed);

        Assert.Equal(changed, Assert.Single(_store.LoadAssetState(_gold.Id).Trades));
        Assert.Equal("TradeChanged", Log(_database)[^1].Kind);
        Assert.Equal(AssetProblem.Oversold,
            Refused(() => _store.UpdateTrade(new AssetTrade(sale.Id, _gold.Id, TradeKind.Sell, D(2026, 3, 2), 21, TL(64000)))).Problem);
        Assert.Throws<KeyNotFoundException>(() => _store.UpdateTrade(Trade(TradeKind.Buy, D(2026, 1, 5), 1, 100)));
    }

    [Fact]
    public void A_trade_cannot_move_to_another_account()
    {
        var other = AssetStorageTests.Gold("Other gold");
        _store.AddAsset(other);
        var purchase = Trade(TradeKind.Buy, D(2026, 1, 5), 1, 3000);
        _store.AddTrade(purchase);

        Assert.Throws<ArgumentException>(() =>
            _store.UpdateTrade(new AssetTrade(purchase.Id, other.Id, TradeKind.Buy, D(2026, 1, 5), 1, TL(3000))));
    }

    [Fact]
    public void Deleting_a_purchase_that_a_sale_needs_is_refused_and_deleting_the_sale_reopens()
    {
        var purchase = Trade(TradeKind.Buy, D(2026, 1, 5), 5, 17500);
        var sale = Trade(TradeKind.Sell, D(2026, 3, 1), 25, 90000);
        _store.AddTrade(purchase);
        _store.AddTrade(sale);
        Assert.True(AssetLedger.Position(_store.LoadAssetState(_gold.Id)).IsClosed);

        Assert.Equal(AssetProblem.Oversold, Refused(() => _store.DeleteTrade(purchase.Id)).Problem);

        _store.DeleteTrade(sale.Id);

        Assert.False(AssetLedger.Position(_store.LoadAssetState(_gold.Id)).IsClosed);
        Assert.Equal("TradeDeleted", Log(_database)[^1].Kind);
        Assert.Throws<KeyNotFoundException>(() => _store.DeleteTrade(sale.Id));
    }

    [Fact]
    public void Nothing_is_added_after_a_full_sale()
    {
        _store.AddTrade(Trade(TradeKind.Sell, D(2026, 3, 1), 20, 80000));

        Assert.Equal(AssetProblem.AfterClose, Refused(() => _store.AddTrade(Trade(TradeKind.Buy, D(2026, 4, 1), 1, 4000))).Problem);
        Assert.Equal(AssetProblem.AfterClose, Refused(() => _store.AddAssetValue(Value(D(2026, 4, 1), 0))).Problem);
    }

    [Fact]
    public void Kind_and_currencies_lock_after_a_trade_but_the_name_and_start_can_change()
    {
        _store.AddTrade(Trade(TradeKind.Buy, D(2026, 1, 5), 5, 17500));

        Assert.Equal(AssetProblem.Locked,
            Refused(() => _store.UpdateAsset(new Asset(_gold.Id, "Gold", AssetKind.Investment, null, Try, _gold.Start))).Problem);
        Assert.Equal(AssetProblem.Locked,
            Refused(() => _store.UpdateAsset(new Asset(_gold.Id, "Gold", AssetKind.Metal, null, Usd, _gold.Start))).Problem);
        Assert.Equal(AssetProblem.BeforeStart,
            Refused(() => _store.UpdateAsset(new Asset(_gold.Id, "Gold", AssetKind.Metal, null, Try, new StartPosition(20, 60000, D(2026, 2, 1))))).Problem);

        var renamed = new Asset(_gold.Id, "Gold coins", AssetKind.Metal, null, Try, new StartPosition(10, 30000, D(2025, 1, 1)));
        _store.UpdateAsset(renamed);

        Assert.Equal(renamed, _store.LoadAssetState(_gold.Id).Asset);
    }

    [Fact]
    public void An_asset_with_a_trade_cannot_be_deleted()
    {
        _store.AddTrade(Trade(TradeKind.Buy, D(2026, 1, 5), 5, 17500));

        Assert.Equal(AssetProblem.HasTrades, Refused(() => _store.DeleteAsset(_gold.Id)).Problem);
    }

    [Fact]
    public void Values_round_trip_and_go_with_their_account()
    {
        var older = new AssetValue(Guid.NewGuid(), _gold.Id, D(2026, 2, 1), Dollars(2000));
        var latest = Value(D(2026, 5, 1), 90000);

        _store.AddAssetValue(latest);
        _store.AddAssetValue(older);

        Assert.Equal([older, latest], _store.LoadAssetState(_gold.Id).Values);
        Assert.Equal("AssetValueAdded", Log(_database)[^1].Kind);

        _store.DeleteAsset(_gold.Id);

        Assert.Equal(0L, _database.Scalar("SELECT COUNT(*) FROM asset_values;"));
    }

    [Fact]
    public void Same_date_values_keep_their_entry_order()
    {
        var first = Value(D(2026, 5, 1), 90000);
        var second = Value(D(2026, 5, 1), 91000);
        _store.AddAssetValue(first);
        _store.AddAssetValue(second);

        _store.UpdateAssetValue(new AssetValue(first.Id, _gold.Id, D(2026, 5, 1), TL(89000)));

        var values = _store.LoadAssetState(_gold.Id).Values;
        Assert.Equal([first.Id, second.Id], values.Select(v => v.Id));
        Assert.Equal(TL(89000), values[0].Amount);
        Assert.Equal("AssetValueChanged", Log(_database)[^1].Kind);
    }

    [Fact]
    public void A_value_needs_holdings_and_valid_dates()
    {
        var empty = new Asset(AssetId.New(), "Empty", AssetKind.Metal, null, Try);
        _store.AddAsset(empty);

        Assert.Equal(AssetProblem.NoHoldings,
            Refused(() => _store.AddAssetValue(new AssetValue(Guid.NewGuid(), empty.Id, D(2026, 5, 1), TL(1)))).Problem);
        Assert.Equal(AssetProblem.BeforeStart, Refused(() => _store.AddAssetValue(Value(D(2025, 5, 1), 1))).Problem);
        Assert.Equal(AssetProblem.InFuture, Refused(() => _store.AddAssetValue(Value(D(2026, 6, 11), 1))).Problem);
    }

    [Fact]
    public void A_value_can_be_deleted()
    {
        var value = Value(D(2026, 5, 1), 90000);
        _store.AddAssetValue(value);

        _store.DeleteAssetValue(value.Id);

        Assert.Empty(_store.LoadAssetState(_gold.Id).Values);
        Assert.Equal("AssetValueDeleted", Log(_database)[^1].Kind);
        Assert.Throws<KeyNotFoundException>(() => _store.DeleteAssetValue(value.Id));
        Assert.Throws<KeyNotFoundException>(() => _store.UpdateAssetValue(value));
    }
}
