using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.App.ViewModels;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Snapshots;
using static HomeCoffer.App.Tests.SnapshotSeed;

namespace HomeCoffer.App.Tests;

public sealed class BalanceAccountEditorTests : EditorFixture
{
    private readonly AssetsViewModel _screen;

    public BalanceAccountEditorTests() => _screen = new AssetsViewModel(Store, Time);

    private static DateOnly D(int y, int m, int d) => new(y, m, d);

    private AssetEditorViewModel Edit(Asset asset)
    {
        _screen.EditAsset(asset.Id);
        return Assert.IsType<AssetEditorViewModel>(_screen.Dialog);
    }

    [Fact]
    public void Cash_and_bank_come_first_and_ask_only_name_and_currency()
    {
        _screen.AddAssetCommand.Execute(null);
        var editor = Assert.IsType<AssetEditorViewModel>(_screen.Dialog);

        Assert.Equal([AssetKind.Cash, AssetKind.BankAccount, AssetKind.Metal], editor.KindOptions.Take(3).Select(o => o.Kind));
        editor.SelectedKind = editor.KindOptions[0];
        Assert.True(editor.IsBalanceKind);
        Assert.False(editor.IsTradedKind);
        Assert.True(editor.HasHeldCurrency);
        Assert.False(editor.HasQuantity);

        editor.NameText = "Wallet";
        editor.HeldCurrencyText = CurrencyCatalog.Find(CurrencyCatalog.Options([Try]), "TRY")!.Display;
        Assert.True(editor.CanSave);
        editor.SaveCommand.Execute(null);

        var stored = Assert.Single(Store.LoadAssetStates()).Asset;
        Assert.Equal(new Asset(stored.Id, "Wallet", AssetKind.Cash, Try, Try), stored);
    }

    [Fact]
    public void An_uncounted_cash_account_can_be_deleted_and_changed()
    {
        var wallet = AddWallet(Store);

        var editor = Edit(wallet);

        Assert.False(editor.IsCounted);
        Assert.False(editor.IsLocked);
        Assert.True(editor.ShowsDeleteButton);
        Assert.False(editor.ShowsClose);
        Assert.False(editor.ShowsReopen);
    }

    [Fact]
    public void A_counted_cash_account_locks_its_currency_and_offers_close_instead_of_delete()
    {
        var wallet = AddWallet(Store);
        Count(Store, D(2026, 6, 1), new SnapshotAccountLine(wallet.Id, 2000));

        var editor = Edit(wallet);

        Assert.True(editor.IsCounted);
        Assert.True(editor.IsLocked);
        Assert.Equal(Strings.AssetEditor_CountedLocked, editor.LockedText);
        Assert.False(editor.CanDelete);
        Assert.False(editor.ShowsDeleteButton);
        Assert.False(editor.ShowsDeleteBlocked);
        Assert.True(editor.ShowsClose);

        editor.CloseCommand.Execute(null);

        Assert.IsType<CloseAssetViewModel>(_screen.Dialog);
    }

    [Fact]
    public void A_counted_traded_account_cannot_be_deleted_and_says_why()
    {
        var car = new Asset(AssetId.New(), "Car", AssetKind.Car, null, Try, new StartPosition(1, 500000, D(2025, 1, 1)));
        Store.AddAsset(car);
        Count(Store, D(2026, 6, 1), new SnapshotAccountLine(car.Id, 470000, Try));

        var editor = Edit(car);

        Assert.True(editor.IsLocked);
        Assert.True(editor.ShowsDeleteBlocked);
        Assert.Equal(Strings.AssetEditor_CountedDeleteBlocked, editor.DeleteBlockedText);
        Assert.False(editor.ShowsClose);
    }

    [Fact]
    public void A_closed_account_reopens_and_keeps_its_close_date_while_renamed()
    {
        var wallet = AddWallet(Store);
        Count(Store, D(2026, 6, 1), new SnapshotAccountLine(wallet.Id, 2000));
        Store.CloseAsset(wallet.Id, D(2026, 6, 5));

        var editor = Edit(wallet);
        Assert.True(editor.ShowsReopen);
        Assert.False(editor.ShowsClose);
        editor.NameText = "Old wallet";
        editor.SaveCommand.Execute(null);
        Assert.Equal(D(2026, 6, 5), Store.LoadAssetState(wallet.Id).Asset.CloseDate);

        Edit(wallet).ReopenCommand.Execute(null);

        Assert.Null(_screen.Dialog);
        Assert.Null(Store.LoadAssetState(wallet.Id).Asset.CloseDate);
        Assert.Equal(wallet.Id, _screen.Groups[0].Boxes[0].Id);
    }
}
