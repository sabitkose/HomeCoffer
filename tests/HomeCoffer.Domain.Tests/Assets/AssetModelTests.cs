using HomeCoffer.Domain.Assets;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Assets;

public sealed class AssetModelTests
{
    [Fact]
    public void Metals_currencies_and_investments_count_a_quantity()
    {
        Assert.True(AssetKind.Metal.HasQuantity());
        Assert.True(AssetKind.Currency.HasQuantity());
        Assert.True(AssetKind.Investment.HasQuantity());
        Assert.False(AssetKind.Home.HasQuantity());
        Assert.False(AssetKind.Car.HasQuantity());
        Assert.False(AssetKind.Other.HasQuantity());
    }

    [Fact]
    public void Only_a_currency_asset_has_a_held_currency()
    {
        Assert.Throws<ArgumentException>(() => new Asset(AssetId.New(), "Dollar account", AssetKind.Currency, null, Try));
        Assert.Throws<ArgumentException>(() => new Asset(AssetId.New(), "Gold", AssetKind.Metal, Usd, Try));

        var dollars = new Asset(AssetId.New(), "Dollar account", AssetKind.Currency, Usd, Try);

        Assert.Equal(Usd, dollars.HeldCurrency);
        Assert.Equal(Try, dollars.CostCurrency);
        Assert.Null(dollars.Start);
    }

    [Fact]
    public void A_name_is_required()
    {
        Assert.Throws<ArgumentException>(() => new Asset(AssetId.New(), " ", AssetKind.Metal, null, Try));
    }

    [Fact]
    public void A_home_car_or_other_asset_starts_with_a_quantity_of_one()
    {
        Assert.Throws<ArgumentException>(() => new Asset(AssetId.New(), "Car", AssetKind.Car, null, Try, new StartPosition(2, 500000, D(2025, 1, 1))));

        var car = new Asset(AssetId.New(), "Car", AssetKind.Car, null, Try, new StartPosition(1, 500000, D(2025, 1, 1)));
        var gold = new Asset(AssetId.New(), "Gold", AssetKind.Metal, null, Try, new StartPosition(20.5m, 60000, D(2025, 6, 1)));

        Assert.Equal(new StartPosition(1, 500000, D(2025, 1, 1)), car.Start);
        Assert.Equal(20.5m, gold.Start!.Quantity);
    }

    [Fact]
    public void A_start_position_needs_a_positive_quantity_and_a_value_of_zero_or_more()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new StartPosition(0, 100, D(2025, 1, 1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new StartPosition(1, -1, D(2025, 1, 1)));
        Assert.Equal(0m, new StartPosition(1, 0, D(2025, 1, 1)).Value);
    }

    [Fact]
    public void Trades_need_a_positive_quantity_and_amount()
    {
        var gold = AssetId.New();

        Assert.Throws<ArgumentOutOfRangeException>(() => new AssetTrade(Guid.NewGuid(), gold, TradeKind.Buy, D(2026, 3, 5), 0, TL(100)));
        Assert.Throws<ArgumentException>(() => new AssetTrade(Guid.NewGuid(), gold, TradeKind.Buy, D(2026, 3, 5), 1, TL(0)));

        var trade = new AssetTrade(Guid.NewGuid(), gold, TradeKind.Sell, D(2026, 3, 5), 2.5m, TL(6000));

        Assert.Equal(TradeKind.Sell, trade.Kind);
        Assert.Equal(2.5m, trade.Quantity);
        Assert.Equal(TL(6000), trade.Amount);
    }

    [Fact]
    public void A_value_can_be_zero_but_not_negative()
    {
        var gold = AssetId.New();

        Assert.Throws<ArgumentException>(() => new AssetValue(Guid.NewGuid(), gold, D(2026, 5, 1), TL(-1)));
        Assert.Equal(Dollars(0), new AssetValue(Guid.NewGuid(), gold, D(2026, 5, 1), Dollars(0)).Amount);
    }
}
