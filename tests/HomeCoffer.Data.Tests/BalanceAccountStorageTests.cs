using HomeCoffer.Domain.Assets;
using static HomeCoffer.Data.Tests.StoreFixture;

namespace HomeCoffer.Data.Tests;

public sealed class BalanceAccountStorageTests : IDisposable
{
    private readonly BudgetDatabase _database = BudgetDatabase.OpenInMemory();
    private readonly BudgetStore _store;

    public BalanceAccountStorageTests() => _store = NewStore(_database);

    public void Dispose()
    {
        ReplayAssert.Matches(_database);
        _database.Dispose();
    }

    internal static Asset Wallet() => new(AssetId.New(), "Wallet", AssetKind.Cash, Try, Try);

    [Fact]
    public void A_cash_account_round_trips()
    {
        var wallet = Wallet();

        _store.AddAsset(wallet);

        Assert.Equal(wallet, Assert.Single(_store.LoadAssetStates()).Asset);
    }

    [Fact]
    public void A_cash_account_closes_and_reopens()
    {
        var wallet = Wallet();
        _store.AddAsset(wallet);

        _store.CloseAsset(wallet.Id, D(2026, 5, 31));

        Assert.Equal(D(2026, 5, 31), _store.LoadAssetState(wallet.Id).Asset.CloseDate);
        Assert.Equal("AssetClosed", Log(_database)[^1].Kind);
        Assert.Throws<InvalidOperationException>(() => _store.CloseAsset(wallet.Id, D(2026, 6, 1)));

        _store.ReopenAsset(wallet.Id);

        Assert.Null(_store.LoadAssetState(wallet.Id).Asset.CloseDate);
        Assert.Equal("AssetReopened", Log(_database)[^1].Kind);
        var rows = Log(_database).Count;
        _store.ReopenAsset(wallet.Id);
        Assert.Equal(rows, Log(_database).Count);
    }

    [Fact]
    public void Editing_a_closed_cash_account_keeps_its_close_date()
    {
        var wallet = Wallet();
        _store.AddAsset(wallet);
        _store.CloseAsset(wallet.Id, D(2026, 5, 31));

        _store.UpdateAsset(new Asset(wallet.Id, "Old wallet", AssetKind.Cash, Try, Try));

        var stored = _store.LoadAssetState(wallet.Id).Asset;
        Assert.Equal("Old wallet", stored.Name);
        Assert.Equal(D(2026, 5, 31), stored.CloseDate);
    }

    [Fact]
    public void Closing_is_refused_in_the_future_and_for_traded_kinds()
    {
        var wallet = Wallet();
        var gold = AssetStorageTests.Gold();
        _store.AddAsset(wallet);
        _store.AddAsset(gold);

        Assert.Equal(AssetProblem.InFuture, Assert.Throws<AssetRefusedException>(() => _store.CloseAsset(wallet.Id, D(2026, 7, 1))).Problem);
        Assert.Throws<InvalidOperationException>(() => _store.CloseAsset(gold.Id, D(2026, 5, 31)));
        Assert.Null(_store.LoadAssetState(wallet.Id).Asset.CloseDate);
    }

    [Fact]
    public void A_cash_account_takes_no_trades_or_values()
    {
        var wallet = Wallet();
        _store.AddAsset(wallet);

        var trade = Assert.Throws<AssetRefusedException>(() =>
            _store.AddTrade(new AssetTrade(Guid.NewGuid(), wallet.Id, TradeKind.Buy, D(2026, 1, 5), 1, TL(100))));
        var value = Assert.Throws<AssetRefusedException>(() =>
            _store.AddAssetValue(new AssetValue(Guid.NewGuid(), wallet.Id, D(2026, 1, 5), TL(100))));

        Assert.Equal(AssetProblem.NotTraded, trade.Problem);
        Assert.Equal(AssetProblem.NotTraded, value.Problem);
    }
}
