using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.App.ViewModels;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Monetary;

namespace HomeCoffer.App.Tests;

public sealed class AssetsScreenTests : EditorFixture
{
    private static DateOnly D(int y, int m, int d) => new(y, m, d);

    private static Money TL(decimal amount) => new(amount, Try);

    /// <summary>Gold: 20 g for 60,000 TRY on 1 June 2025, 5 g bought for 17,500 TRY, worth 90,000 TRY on 1 May 2026.</summary>
    private Asset AddGold()
    {
        var gold = new Asset(AssetId.New(), "Gold", AssetKind.Metal, null, Try, new StartPosition(20, 60000, D(2025, 6, 1)));
        Store.AddAsset(gold);
        Store.AddTrade(new AssetTrade(Guid.NewGuid(), gold.Id, TradeKind.Buy, D(2026, 1, 5), 5, TL(17500)));
        Store.AddAssetValue(new AssetValue(Guid.NewGuid(), gold.Id, D(2026, 5, 1), TL(90000)));
        return gold;
    }

    private Asset AddCar()
    {
        var car = new Asset(AssetId.New(), "Car", AssetKind.Car, null, Try, new StartPosition(1, 500000, D(2025, 1, 1)));
        Store.AddAsset(car);
        return car;
    }

    private Asset AddDollars()
    {
        var dollars = new Asset(AssetId.New(), "Dollar account", AssetKind.Currency, Usd, Try);
        Store.AddAsset(dollars);
        Store.AddTrade(new AssetTrade(Guid.NewGuid(), dollars.Id, TradeKind.Buy, D(2026, 2, 1), 1200, TL(41400)));
        Store.AddAssetValue(new AssetValue(Guid.NewGuid(), dollars.Id, D(2026, 5, 1), new Money(1200, Usd)));
        return dollars;
    }

    [Fact]
    public void Without_assets_the_screen_says_so()
    {
        var screen = new AssetsViewModel(Store, Time);

        Assert.True(screen.HasNoAssets);
        Assert.Empty(screen.Groups);
        Assert.Null(screen.TotalText);
        Assert.False(screen.HasClosedAssets);
        Assert.False(screen.IsDialogOpen);
    }

    [Fact]
    public void A_box_shows_holdings_cost_value_and_results()
    {
        var gold = AddGold();

        var box = Assert.Single(Assert.Single(new AssetsViewModel(Store, Time).Groups).Boxes);

        Assert.Equal(gold.Id, box.Id);
        Assert.Equal("Gold", box.Name);
        Assert.Equal(AssetText.Quantity(gold, 25), box.QuantityText);
        Assert.Equal(DisplayText.Format(Strings.Asset_Value, DisplayText.AmountWithCurrency(TL(90000)), DisplayText.Date(D(2026, 5, 1))), box.ValueText);
        Assert.Equal(DisplayText.Format(Strings.Asset_AverageCost, DisplayText.AmountWithCurrency(TL(3100))), box.AverageCostText);
        Assert.Equal(DisplayText.Format(Strings.Asset_Cost, DisplayText.AmountWithCurrency(TL(77500))), box.CostText);
        Assert.Equal(DisplayText.Format(Strings.Asset_Unrealized, AssetText.WithSign(TL(12500))), box.UnrealizedText);
        Assert.Null(box.RealizedText);
        Assert.Equal(DisplayText.Format(Strings.Asset_StartCost, DisplayText.AmountWithCurrency(TL(60000)), DisplayText.Date(D(2025, 6, 1))),
            box.StartText);
    }

    [Fact]
    public void A_car_without_a_value_shows_its_cost_and_no_quantity()
    {
        AddCar();

        var box = Assert.Single(Assert.Single(new AssetsViewModel(Store, Time).Groups).Boxes);

        Assert.Null(box.QuantityText);
        Assert.Null(box.AverageCostText);
        Assert.Equal(Strings.Asset_NoValue, box.ValueText);
        Assert.Null(box.UnrealizedText);
    }

    [Fact]
    public void A_partial_sale_shows_the_realized_result()
    {
        var gold = AddGold();
        Store.AddTrade(new AssetTrade(Guid.NewGuid(), gold.Id, TradeKind.Sell, D(2026, 5, 10), 5, TL(18000)));

        var box = Assert.Single(Assert.Single(new AssetsViewModel(Store, Time).Groups).Boxes);

        Assert.Equal(DisplayText.Format(Strings.Asset_Realized, AssetText.WithSign(TL(2500))), box.RealizedText);
        Assert.Equal(AssetText.Quantity(gold, 20), box.QuantityText);
    }

    [Fact]
    public void Boxes_are_grouped_by_kind_and_totalled_per_currency()
    {
        AddCar();
        AddGold();
        AddDollars();

        var screen = new AssetsViewModel(Store, Time);

        Assert.Equal([Strings.AssetGroup_Metals, Strings.AssetGroup_Currency, Strings.AssetGroup_HomeAndCar], screen.Groups.Select(g => g.Title));
        Assert.False(screen.HasNoAssets);
        Assert.Equal(
            DisplayText.Format(Strings.Assets_Total,
                $"{DisplayText.AmountWithCurrency(TL(590000))} · {DisplayText.AmountWithCurrency(new Money(1200, Usd))}"),
            screen.TotalText);
    }

    [Fact]
    public void A_sold_off_asset_moves_to_the_closed_list()
    {
        var gold = AddGold();
        AddCar();
        Store.AddTrade(new AssetTrade(Guid.NewGuid(), gold.Id, TradeKind.Sell, D(2026, 5, 10), 25, TL(95000)));

        var screen = new AssetsViewModel(Store, Time);

        Assert.Equal("Car", Assert.Single(Assert.Single(screen.Groups).Boxes).Name);
        var closed = Assert.Single(screen.ClosedAssets);
        Assert.Equal("Gold", closed.Name);
        Assert.Equal(DisplayText.Format(Strings.Asset_Closed, DisplayText.Date(D(2026, 5, 10)), AssetText.WithSign(TL(17500))), closed.Text);
        Assert.True(screen.HasClosedAssets);
        Assert.Equal(DisplayText.Format(Strings.Assets_Closed, 1), screen.ClosedAssetsText);
        Assert.Equal(DisplayText.Format(Strings.Assets_Total, DisplayText.AmountWithCurrency(TL(500000))), screen.TotalText);
        Assert.False(screen.ShowsClosedAssets);

        screen.ToggleClosedAssetsCommand.Execute(null);

        Assert.True(screen.ShowsClosedAssets);
    }
}
