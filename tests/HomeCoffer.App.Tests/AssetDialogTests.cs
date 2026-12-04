using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.App.ViewModels;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Monetary;

namespace HomeCoffer.App.Tests;

public sealed class AssetDialogTests : EditorFixture
{
    private readonly AssetsViewModel _screen;

    public AssetDialogTests() => _screen = new AssetsViewModel(Store, Time);

    private static DateOnly D(int y, int m, int d) => new(y, m, d);

    private static DateTime At(int y, int m, int d) => new(y, m, d);

    private static Money TL(decimal amount) => new(amount, Try);

    private Asset Add(Asset asset)
    {
        Store.AddAsset(asset);
        _screen.Refresh();
        return asset;
    }

    private Asset Gold() => Add(new Asset(AssetId.New(), "Gold", AssetKind.Metal, null, Try, new StartPosition(20, 60000, D(2025, 6, 1))));

    private Asset Car() => Add(new Asset(AssetId.New(), "Car", AssetKind.Car, null, Try, new StartPosition(1, 500000, D(2025, 1, 1))));

    private AssetBoxViewModel Box(string name) => _screen.Groups.SelectMany(g => g.Boxes).Single(b => b.Name == name);

    [Fact]
    public void A_purchase_suggests_today_and_adds_to_the_holdings()
    {
        var gold = Gold();
        Box("Gold").AddPurchaseCommand.Execute(null);
        var dialog = Assert.IsType<TradeEditorViewModel>(_screen.Dialog);

        Assert.Equal(DisplayText.Format(Strings.TradeEditor_TitleBuy, "Gold"), dialog.Title);
        Assert.Equal(At(2026, 6, 10), dialog.Date);
        Assert.Equal(DisplayText.Format(Strings.TradeEditor_Held, AssetText.Quantity(gold, 20)), dialog.HeldText);
        Assert.Equal(DisplayText.Format(Strings.TradeEditor_Amount, "TRY"), dialog.AmountLabel);
        Assert.True(dialog.HasQuantity);
        Assert.Null(dialog.QuantityError);
        Assert.Null(dialog.AmountError);
        Assert.False(dialog.CanSave);

        dialog.QuantityText = "5";
        dialog.AmountText = "17500";
        dialog.SaveCommand.Execute(null);

        var trade = Assert.Single(Store.LoadAssetState(gold.Id).Trades);
        Assert.Equal((TradeKind.Buy, 5m, TL(17500), D(2026, 6, 10)), (trade.Kind, trade.Quantity, trade.Amount, trade.Date));
        Assert.Null(_screen.Dialog);
        Assert.Equal(AssetText.Quantity(gold, 25), Box("Gold").QuantityText);
    }

    [Fact]
    public void A_sale_above_the_holdings_or_before_the_start_is_refused_in_the_dialog()
    {
        Gold();
        Box("Gold").AddSaleCommand.Execute(null);
        var dialog = Assert.IsType<TradeEditorViewModel>(_screen.Dialog);
        Assert.Equal(DisplayText.Format(Strings.TradeEditor_TitleSell, "Gold"), dialog.Title);

        dialog.QuantityText = "21";
        dialog.AmountText = "70000";
        Assert.Equal(Strings.Asset_Oversold, dialog.QuantityError);
        Assert.False(dialog.CanSave);

        dialog.QuantityText = "1";
        dialog.Date = At(2025, 5, 1);
        Assert.Equal(Strings.Asset_BeforeStart, dialog.DateError);
        Assert.False(dialog.CanSave);

        dialog.QuantityText = "0";
        Assert.Equal(Strings.Asset_QuantityPositive, dialog.QuantityError);
    }

    [Fact]
    public void Selling_a_car_needs_no_quantity_and_closes_it()
    {
        var car = Car();
        Box("Car").AddSaleCommand.Execute(null);
        var dialog = Assert.IsType<TradeEditorViewModel>(_screen.Dialog);

        Assert.False(dialog.HasQuantity);
        Assert.True(dialog.ShowsSellsAll);
        Assert.Null(dialog.HeldText);
        dialog.AmountText = "450000";
        dialog.SaveCommand.Execute(null);

        Assert.Equal(1m, Assert.Single(Store.LoadAssetState(car.Id).Trades).Quantity);
        Assert.Equal("Car", Assert.Single(_screen.ClosedAssets).Name);
    }

    [Fact]
    public void A_held_car_cannot_be_bought_again()
    {
        Car();
        Box("Car").AddPurchaseCommand.Execute(null);
        var dialog = Assert.IsType<TradeEditorViewModel>(_screen.Dialog);

        dialog.AmountText = "400000";

        Assert.Equal(Strings.Asset_AlreadyHeld, dialog.DateError);
        Assert.False(dialog.CanSave);
    }

    [Fact]
    public void A_held_car_cannot_be_offered_a_purchase_but_a_held_metal_can()
    {
        Car();
        Gold();

        Assert.False(Box("Car").CanBuy);
        Assert.True(Box("Gold").CanBuy);
    }

    [Fact]
    public void An_empty_asset_can_be_bought_but_not_sold_or_valued()
    {
        Add(new Asset(AssetId.New(), "Fund", AssetKind.Investment, null, Try));

        var box = Box("Fund");

        Assert.True(box.CanBuy);
        Assert.False(box.CanSell);
        Assert.False(box.CanUpdateValue);
        Assert.Equal(DisplayText.Format(Strings.Loan_ActionLabel, Strings.Asset_AddPurchase, "Fund"), box.AddPurchaseLabel);
    }

    [Fact]
    public void A_trade_edited_from_the_asset_dialog_returns_to_it()
    {
        var gold = Gold();
        Store.AddTrade(new AssetTrade(Guid.NewGuid(), gold.Id, TradeKind.Buy, D(2026, 1, 5), 5, TL(17500)));
        _screen.EditAsset(gold.Id);
        var editor = Assert.IsType<AssetEditorViewModel>(_screen.Dialog);
        Assert.True(editor.Trades[0].CanEdit);

        editor.Trades[0].EditCommand!.Execute(null);
        var dialog = Assert.IsType<TradeEditorViewModel>(_screen.Dialog);
        Assert.Equal(DisplayText.Format(Strings.TradeEditor_TitleEditBuy, "Gold"), dialog.Title);
        Assert.Equal(5m.ToString(System.Globalization.CultureInfo.CurrentCulture), dialog.QuantityText);
        Assert.Equal(At(2026, 1, 5), dialog.Date);
        dialog.AmountText = "18000";
        dialog.SaveCommand.Execute(null);

        Assert.Equal(TL(18000), Assert.Single(Store.LoadAssetState(gold.Id).Trades).Amount);
        var back = Assert.IsType<AssetEditorViewModel>(_screen.Dialog);
        back.Trades[0].EditCommand!.Execute(null);
        Assert.IsType<TradeEditorViewModel>(_screen.Dialog).CancelCommand.Execute(null);
        Assert.IsType<AssetEditorViewModel>(_screen.Dialog);
    }

    [Fact]
    public void A_value_defaults_to_the_cost_currency_and_today()
    {
        var gold = Gold();
        Box("Gold").UpdateValueCommand.Execute(null);
        var dialog = Assert.IsType<ValueEditorViewModel>(_screen.Dialog);

        Assert.Equal(DisplayText.Format(Strings.ValueEditor_Title, "Gold"), dialog.Title);
        Assert.Equal(CurrencyCatalog.Find(CurrencyCatalog.Options([Try]), "TRY")!.Display, dialog.CurrencyText);
        Assert.Equal(At(2026, 6, 10), dialog.Date);
        Assert.Null(dialog.AmountError);
        Assert.False(dialog.CanSave);

        dialog.AmountText = "-1";
        Assert.Equal(Strings.CardEditor_NotNegative, dialog.AmountError);
        dialog.AmountText = "2000";
        dialog.CurrencyText = "USD";
        dialog.SaveCommand.Execute(null);

        var value = Assert.Single(Store.LoadAssetState(gold.Id).Values);
        Assert.Equal(new Money(2000, Usd), value.Amount);
        Assert.Equal(D(2026, 6, 10), value.Date);
        Assert.Null(_screen.Dialog);
    }

    [Fact]
    public void A_value_before_the_start_is_refused_and_an_edited_value_returns_to_the_asset_dialog()
    {
        var gold = Gold();
        Store.AddAssetValue(new AssetValue(Guid.NewGuid(), gold.Id, D(2026, 5, 1), TL(90000)));
        _screen.EditAsset(gold.Id);

        Assert.IsType<AssetEditorViewModel>(_screen.Dialog).Values[0].EditCommand!.Execute(null);
        var dialog = Assert.IsType<ValueEditorViewModel>(_screen.Dialog);
        Assert.Equal(DisplayText.Format(Strings.ValueEditor_TitleEdit, "Gold"), dialog.Title);
        dialog.Date = At(2025, 5, 1);
        Assert.Equal(Strings.Asset_BeforeStart, dialog.DateError);
        dialog.Date = At(2026, 5, 2);
        dialog.AmountText = "91000";
        dialog.SaveCommand.Execute(null);

        var value = Assert.Single(Store.LoadAssetState(gold.Id).Values);
        Assert.Equal((TL(91000), D(2026, 5, 2)), (value.Amount, value.Date));
        Assert.IsType<AssetEditorViewModel>(_screen.Dialog);
    }
}
