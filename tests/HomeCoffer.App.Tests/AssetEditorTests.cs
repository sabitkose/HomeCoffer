using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.App.ViewModels;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Monetary;

namespace HomeCoffer.App.Tests;

public sealed class AssetEditorTests : EditorFixture
{
    private readonly AssetsViewModel _screen;

    public AssetEditorTests() => _screen = new AssetsViewModel(Store, Time);

    private static DateOnly D(int y, int m, int d) => new(y, m, d);

    private static DateTime At(int y, int m, int d) => new(y, m, d);

    private static Money TL(decimal amount) => new(amount, Try);

    private Asset AddGold()
    {
        var gold = new Asset(AssetId.New(), "Gold", AssetKind.Metal, null, Try, new StartPosition(20, 60000, D(2025, 6, 1)));
        Store.AddAsset(gold);
        return gold;
    }

    private AssetEditorViewModel Open()
    {
        _screen.AddAssetCommand.Execute(null);
        return Assert.IsType<AssetEditorViewModel>(_screen.Dialog);
    }

    private AssetEditorViewModel Edit(Asset asset)
    {
        _screen.EditAsset(asset.Id);
        return Assert.IsType<AssetEditorViewModel>(_screen.Dialog);
    }

    private static AssetKindOption Kind(AssetEditorViewModel editor, AssetKind kind) => editor.KindOptions.Single(o => o.Kind == kind);

    [Fact]
    public void A_new_dialog_starts_quiet_with_the_main_currency()
    {
        var editor = Open();

        Assert.True(editor.IsNew);
        Assert.Equal(Strings.AssetEditor_TitleNew, editor.Title);
        Assert.Null(editor.NameError);
        Assert.False(editor.CanSave);
        Assert.Equal(AssetKind.Metal, editor.SelectedKind.Kind);
        Assert.True(editor.HasQuantity);
        Assert.False(editor.HasHeldCurrency);
        Assert.Equal(CurrencyCatalog.Find(CurrencyCatalog.Options([Try]), "TRY")!.Display, editor.CostCurrencyText);
        Assert.True(_screen.IsDialogOpen);
    }

    [Fact]
    public void Saving_a_named_asset_adds_it()
    {
        var editor = Open();
        editor.NameText = "Gold";

        editor.SaveCommand.Execute(null);

        var asset = Assert.Single(Store.LoadAssetStates()).Asset;
        Assert.Equal("Gold", asset.Name);
        Assert.Equal(Try, asset.CostCurrency);
        Assert.Null(asset.Start);
        Assert.Null(_screen.Dialog);
        Assert.Single(_screen.Groups);
    }

    [Fact]
    public void A_currency_asset_needs_the_currency_it_holds()
    {
        var editor = Open();
        editor.NameText = "Dollar account";
        editor.SelectedKind = Kind(editor, AssetKind.Currency);

        Assert.True(editor.HasHeldCurrency);
        Assert.Equal(Strings.CardEditor_Required, editor.HeldCurrencyError);
        editor.HeldCurrencyText = "XYZ";
        Assert.Equal(Strings.Editor_CurrencyUnknown, editor.HeldCurrencyError);
        editor.HeldCurrencyText = "USD";
        Assert.Null(editor.HeldCurrencyError);

        editor.SaveCommand.Execute(null);

        Assert.Equal(Usd, Assert.Single(Store.LoadAssetStates()).Asset.HeldCurrency);
    }

    [Fact]
    public void A_start_position_is_all_or_nothing()
    {
        var editor = Open();
        editor.NameText = "Gold";
        editor.StartValueText = "60000";

        Assert.Equal(Strings.CardEditor_Required, editor.StartQuantityError);
        Assert.Equal(Strings.CardEditor_Required, editor.StartDateError);
        Assert.False(editor.CanSave);

        editor.StartQuantityText = "abc";
        Assert.Equal(InputNumber.ErrorFor("abc", Strings.CardEditor_NotANumber), editor.StartQuantityError);
        editor.StartQuantityText = "0";
        Assert.Equal(Strings.Asset_QuantityPositive, editor.StartQuantityError);
        editor.StartQuantityText = "20";
        editor.StartDate = At(2026, 6, 11);
        Assert.Equal(Strings.Asset_InFuture, editor.StartDateError);
        editor.StartDate = At(2025, 6, 1);

        editor.SaveCommand.Execute(null);

        Assert.Equal(new StartPosition(20, 60000, D(2025, 6, 1)), Assert.Single(Store.LoadAssetStates()).Asset.Start);
    }

    [Fact]
    public void A_home_has_no_quantity()
    {
        var editor = Open();
        editor.NameText = "Flat";
        editor.SelectedKind = Kind(editor, AssetKind.Home);
        editor.StartValueText = "6500000";
        editor.StartDate = At(2025, 1, 1);

        Assert.False(editor.HasQuantity);
        editor.SaveCommand.Execute(null);

        Assert.Equal(new StartPosition(1, 6500000, D(2025, 1, 1)), Assert.Single(Store.LoadAssetStates()).Asset.Start);
    }

    [Fact]
    public void An_asset_with_a_trade_is_locked_and_lists_its_history()
    {
        var gold = AddGold();
        var purchase = new AssetTrade(Guid.NewGuid(), gold.Id, TradeKind.Buy, D(2026, 1, 5), 5, TL(17500));
        var value = new AssetValue(Guid.NewGuid(), gold.Id, D(2026, 5, 1), TL(90000));
        Store.AddTrade(purchase);
        Store.AddAssetValue(value);

        var editor = Edit(gold);

        Assert.Equal(Strings.AssetEditor_TitleEdit, editor.Title);
        Assert.True(editor.HasHistory);
        Assert.True(editor.IsLocked);
        Assert.False(editor.CanDelete);
        Assert.True(editor.ShowsDeleteBlocked);
        Assert.False(editor.ShowsDeleteButton);
        Assert.Equal(AssetText.Trade(gold, purchase), Assert.Single(editor.Trades).Text);
        Assert.Equal(AssetText.Value(value), Assert.Single(editor.Values).Text);
        Assert.Equal("Gold", editor.NameText);
        Assert.Equal(20m.ToString(System.Globalization.CultureInfo.CurrentCulture), editor.StartQuantityText);
    }

    [Fact]
    public void A_start_that_breaks_the_history_is_shown_under_the_start()
    {
        var gold = AddGold();
        Store.AddTrade(new AssetTrade(Guid.NewGuid(), gold.Id, TradeKind.Sell, D(2026, 3, 1), 15, TL(50000)));
        var editor = Edit(gold);

        editor.StartDate = At(2026, 4, 1);
        Assert.Equal(Strings.Asset_BeforeStart, editor.StartDateError);
        Assert.False(editor.CanSave);

        editor.StartDate = At(2025, 6, 1);
        editor.StartQuantityText = "10";
        Assert.Equal(Strings.Asset_Oversold, editor.StartQuantityError);
        Assert.False(editor.CanSave);

        editor.StartQuantityText = "15";
        editor.NameText = "Gold coins";
        editor.SaveCommand.Execute(null);

        Assert.Equal("Gold coins", Store.LoadAssetState(gold.Id).Asset.Name);
    }

    [Fact]
    public void An_asset_without_trades_is_deleted_after_confirming()
    {
        var gold = AddGold();
        Store.AddAssetValue(new AssetValue(Guid.NewGuid(), gold.Id, D(2026, 5, 1), TL(90000)));
        var editor = Edit(gold);
        Assert.True(editor.CanDelete);
        Assert.True(editor.ShowsDeleteButton);

        editor.DeleteCommand.Execute(null);
        Assert.True(editor.ConfirmingDelete);
        Assert.False(editor.ShowsDeleteButton);
        editor.CancelDeleteCommand.Execute(null);
        Assert.True(editor.ShowsDeleteButton);
        editor.DeleteCommand.Execute(null);
        editor.ConfirmDeleteCommand.Execute(null);

        Assert.Empty(Store.LoadAssetStates());
        Assert.Null(_screen.Dialog);
        Assert.True(_screen.HasNoAssets);
    }

    [Fact]
    public void Deleting_the_last_trade_unlocks_the_asset()
    {
        var gold = AddGold();
        Store.AddTrade(new AssetTrade(Guid.NewGuid(), gold.Id, TradeKind.Buy, D(2026, 1, 5), 5, TL(17500)));
        var editor = Edit(gold);

        editor.Trades[0].Deletion.AskCommand.Execute(null);
        editor.Trades[0].Deletion.ConfirmCommand.Execute(null);

        Assert.Empty(editor.Trades);
        Assert.False(editor.IsLocked);
        Assert.True(editor.CanDelete);
        Assert.True(editor.ShowsDeleteButton);
        Assert.Empty(Store.LoadAssetState(gold.Id).Trades);
    }

    [Fact]
    public void Deleting_a_trade_that_a_sale_needs_shows_the_reason()
    {
        var gold = AddGold();
        Store.AddTrade(new AssetTrade(Guid.NewGuid(), gold.Id, TradeKind.Buy, D(2026, 1, 5), 5, TL(17500)));
        Store.AddTrade(new AssetTrade(Guid.NewGuid(), gold.Id, TradeKind.Sell, D(2026, 3, 1), 25, TL(90000)));
        var editor = Edit(gold);

        editor.Trades[0].Deletion.AskCommand.Execute(null);
        editor.Trades[0].Deletion.ConfirmCommand.Execute(null);

        Assert.Equal(Strings.Asset_Oversold, editor.SaveError);
        Assert.Equal(2, editor.Trades.Count);
    }

    [Fact]
    public void Boxes_and_closed_rows_open_the_dialog()
    {
        AddGold();
        var car = new Asset(AssetId.New(), "Car", AssetKind.Car, null, Try, new StartPosition(1, 500000, D(2025, 1, 1)));
        Store.AddAsset(car);
        Store.AddTrade(new AssetTrade(Guid.NewGuid(), car.Id, TradeKind.Sell, D(2026, 4, 1), 1, TL(450000)));
        _screen.Refresh();

        var box = Assert.Single(Assert.Single(_screen.Groups).Boxes);
        Assert.Equal(DisplayText.Format(Strings.Asset_EditLabel, "Gold"), box.EditLabel);
        box.EditCommand.Execute(null);
        Assert.Equal("Gold", Assert.IsType<AssetEditorViewModel>(_screen.Dialog).NameText);
        Assert.IsType<AssetEditorViewModel>(_screen.Dialog).CancelCommand.Execute(null);
        Assert.Null(_screen.Dialog);

        Assert.Single(_screen.ClosedAssets).EditCommand.Execute(null);
        Assert.Equal("Car", Assert.IsType<AssetEditorViewModel>(_screen.Dialog).NameText);
    }
}
