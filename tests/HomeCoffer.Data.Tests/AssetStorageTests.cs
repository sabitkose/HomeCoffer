using HomeCoffer.Domain.Assets;
using static HomeCoffer.Data.Tests.StoreFixture;

namespace HomeCoffer.Data.Tests;

public sealed class AssetStorageTests : IDisposable
{
    private readonly BudgetDatabase _database = BudgetDatabase.OpenInMemory();
    private readonly BudgetStore _store;

    public AssetStorageTests() => _store = NewStore(_database);

    public void Dispose()
    {
        ReplayAssert.Matches(_database);
        _database.Dispose();
    }

    /// <summary>A gold account costing in TRY: 20 g worth 60,000 TRY from 1 June 2025.</summary>
    internal static Asset Gold(string name = "Gold") =>
        new(AssetId.New(), name, AssetKind.Metal, null, Try, new StartPosition(20, 60000, D(2025, 6, 1)));

    [Fact]
    public void An_asset_round_trips()
    {
        var gold = Gold();
        var dollars = new Asset(AssetId.New(), "Dollar account", AssetKind.Currency, Usd, Try);

        _store.AddAsset(gold);
        _store.AddAsset(dollars);

        var states = _store.LoadAssetStates();
        Assert.Equal([gold, dollars], states.Select(s => s.Asset));
        Assert.Empty(states[0].Trades);
        Assert.Empty(states[0].Values);
        Assert.Equal(dollars, _store.LoadAssetState(dollars.Id).Asset);
        Assert.Equal("AssetAdded", Log(_database)[^1].Kind);
        Assert.Contains("\"name\":\"Gold\"", Log(_database)[0].Payload, StringComparison.Ordinal);
    }

    [Fact]
    public void An_unknown_asset_is_not_found()
    {
        Assert.Throws<KeyNotFoundException>(() => _store.LoadAssetState(AssetId.New()));
    }

    [Fact]
    public void An_asset_makes_the_database_non_empty()
    {
        Assert.True(_store.IsEmpty);

        _store.AddAsset(Gold());

        Assert.False(_store.IsEmpty);
    }

    [Fact]
    public void A_start_after_today_is_refused()
    {
        var gold = new Asset(AssetId.New(), "Gold", AssetKind.Metal, null, Try, new StartPosition(1, 3000, D(2026, 6, 11)));

        var refusal = Assert.Throws<AssetRefusedException>(() => _store.AddAsset(gold));

        Assert.Equal(AssetProblem.InFuture, refusal.Problem);
        Assert.Empty(_store.LoadAssetStates());
        Assert.Empty(Log(_database));
    }

    [Fact]
    public void An_asset_without_trades_can_change_everything()
    {
        var gold = Gold();
        _store.AddAsset(gold);
        var changed = new Asset(gold.Id, "Dollar account", AssetKind.Currency, Usd, Usd);

        _store.UpdateAsset(changed);

        Assert.Equal(changed, _store.LoadAssetState(gold.Id).Asset);
        Assert.Equal(["AssetAdded", "AssetChanged"], Log(_database).Select(r => r.Kind));
    }

    [Fact]
    public void An_unchanged_asset_writes_nothing()
    {
        var gold = Gold();
        _store.AddAsset(gold);

        _store.UpdateAsset(gold);

        Assert.Single(Log(_database));
    }

    [Fact]
    public void An_asset_without_trades_can_be_deleted()
    {
        var gold = Gold();
        _store.AddAsset(gold);

        _store.DeleteAsset(gold.Id);

        Assert.Empty(_store.LoadAssetStates());
        Assert.Equal("AssetDeleted", Log(_database)[^1].Kind);
        Assert.True(_store.IsEmpty);
    }

    [Fact]
    public void A_metal_spec_round_trips_and_locks_once_counted_or_traded()
    {
        var silver = Gold("Silver") with { Metal = new MetalSpec(Metal.Silver, MetalForm.Custom, WeightUnit.TroyOunce, 0.925m) };
        var quarters = Gold("Quarters") with { Metal = new MetalSpec(Metal.Gold, MetalForm.Quarter, null) };

        _store.AddAsset(silver);
        _store.AddAsset(quarters);

        Assert.Equal([silver, quarters], _store.LoadAssetStates().Select(s => s.Asset));
        Assert.Contains("\"form\":\"Custom\"", Log(_database)[0].Payload, StringComparison.Ordinal);

        _store.AddTrade(new AssetTrade(Guid.NewGuid(), quarters.Id, TradeKind.Buy, D(2025, 7, 1), 2, TL(10000)));
        var refusal = Assert.Throws<AssetRefusedException>(() =>
            _store.UpdateAsset(quarters with { Metal = new MetalSpec(Metal.Gold, MetalForm.Half, null) }));
        Assert.Equal(AssetProblem.Locked, refusal.Problem);
        _store.UpdateAsset(silver with { Metal = MetalSpec.GoldGram });
        Assert.Equal(MetalSpec.GoldGram, _store.LoadAssetState(silver.Id).Asset.Metal);
    }
}
