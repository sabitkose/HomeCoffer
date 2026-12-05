using System.Globalization;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.App.ViewModels;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Snapshots;
using static HomeCoffer.App.Tests.SnapshotSeed;

namespace HomeCoffer.App.Tests;

public sealed class BalanceAccountScreenTests : EditorFixture
{
    private static DateOnly D(int y, int m, int d) => new(y, m, d);

    [Fact]
    public void The_tab_is_named_net_worth_history()
    {
        Assert.Equal("Net worth history", Strings.ResourceManager.GetString(nameof(Strings.Nav_Assets), CultureInfo.InvariantCulture));
        Assert.Equal("Varlık Geçmişi", Strings.ResourceManager.GetString(nameof(Strings.Nav_Assets), new CultureInfo("tr-TR")));
    }

    [Fact]
    public void Cash_and_bank_accounts_come_first_and_show_their_latest_balance()
    {
        var gold = new Asset(AssetId.New(), "Gold", AssetKind.Metal, null, Try, new StartPosition(20, 60000, D(2025, 6, 1)));
        Store.AddAsset(gold);
        var wallet = AddWallet(Store);
        var bank = AddBank(Store);
        Count(Store, D(2026, 5, 1), new SnapshotAccountLine(wallet.Id, 1500), new SnapshotAccountLine(bank.Id, 30000));
        Count(Store, D(2026, 6, 1), new SnapshotAccountLine(wallet.Id, 2000));

        var screen = new AssetsViewModel(Store, Time);

        var group = screen.Groups[0];
        Assert.Equal(AssetText.Group(AssetKind.Cash), group.Title);
        Assert.Equal([wallet.Id, bank.Id], group.Boxes.Select(b => b.Id));
        var box = group.Boxes[0];
        Assert.True(box.IsBalance);
        Assert.False(box.IsTraded);
        Assert.Equal(DisplayText.Format(Strings.Asset_Balance, DisplayText.AmountWithCurrency(new Money(2000, Try)), DisplayText.Date(D(2026, 6, 1))),
            box.ValueText);
        Assert.Null(box.CostText);
        Assert.Null(box.QuantityText);
        Assert.Equal(DisplayText.Format(Strings.Asset_Balance, DisplayText.AmountWithCurrency(new Money(30000, Try)), DisplayText.Date(D(2026, 5, 1))),
            group.Boxes[1].ValueText);
        Assert.Equal(DisplayText.Format(Strings.Assets_Total, DisplayText.AmountWithCurrency(new Money(92000, Try))), screen.TotalText);
    }

    [Fact]
    public void An_account_never_counted_says_so()
    {
        AddWallet(Store);

        var box = Assert.Single(Assert.Single(new AssetsViewModel(Store, Time).Groups).Boxes);

        Assert.Equal(Strings.Asset_NotCounted, box.ValueText);
    }

    [Fact]
    public void A_snapshot_figure_newer_than_the_value_records_is_the_current_value()
    {
        var car = new Asset(AssetId.New(), "Car", AssetKind.Car, null, Try, new StartPosition(1, 500000, D(2025, 1, 1)));
        Store.AddAsset(car);
        Store.AddAssetValue(new AssetValue(Guid.NewGuid(), car.Id, D(2026, 5, 1), new Money(480000, Try)));
        Count(Store, D(2026, 6, 1), new SnapshotAccountLine(car.Id, 470000, Try));

        var box = Assert.Single(Assert.Single(new AssetsViewModel(Store, Time).Groups).Boxes);

        Assert.Equal(DisplayText.Format(Strings.Asset_Value, DisplayText.AmountWithCurrency(new Money(470000, Try)), DisplayText.Date(D(2026, 6, 1))),
            box.ValueText);
    }

    [Fact]
    public void Closing_moves_the_account_to_the_closed_list()
    {
        var wallet = AddWallet(Store);
        var screen = new AssetsViewModel(Store, Time);

        screen.Groups[0].Boxes[0].CloseCommand.Execute(null);
        var dialog = Assert.IsType<CloseAssetViewModel>(screen.Dialog);
        Assert.Equal(DisplayText.Format(Strings.CloseAsset_Title, "Wallet"), dialog.Title);
        dialog.Date = new DateTime(2026, 6, 5);
        dialog.SaveCommand.Execute(null);

        Assert.Null(screen.Dialog);
        Assert.Empty(screen.Groups);
        var row = Assert.Single(screen.ClosedAssets);
        Assert.Equal(wallet.Id, row.Id);
        Assert.Equal(DisplayText.Format(Strings.Asset_ClosedOn, DisplayText.Date(D(2026, 6, 5))), row.Text);
    }

    [Fact]
    public void The_close_date_must_be_after_the_last_count_and_not_in_the_future()
    {
        var wallet = AddWallet(Store);
        Count(Store, D(2026, 6, 1), new SnapshotAccountLine(wallet.Id, 2000));
        var screen = new AssetsViewModel(Store, Time);
        screen.CloseAsset(wallet.Id);
        var dialog = Assert.IsType<CloseAssetViewModel>(screen.Dialog);

        Assert.Equal(DisplayText.Format(Strings.CloseAsset_Hint, DisplayText.Date(D(2026, 6, 1))), dialog.Hint);
        dialog.Date = new DateTime(2026, 6, 1);
        Assert.Equal(Strings.Asset_CloseBeforeSnapshot, dialog.DateError);
        Assert.False(dialog.CanSave);
        dialog.Date = new DateTime(2026, 6, 11);
        Assert.Equal(Strings.Asset_InFuture, dialog.DateError);
        dialog.Date = new DateTime(2026, 6, 2);
        Assert.True(dialog.CanSave);
    }

    [Fact]
    public void Unit_settings_are_computed_until_saved()
    {
        Assert.Equal(Try, UnitSettings.Main(Store));
        Assert.Equal([ValuationUnit.Of(Try), ValuationUnit.Usd, ValuationUnit.GoldGram], UnitSettings.Units(Store, Try));
        Assert.Equal([ValuationUnit.Usd, ValuationUnit.GoldGram], UnitSettings.Units(Store, Usd));
        Assert.False(UnitSettings.IsSaved(Store));

        Store.SaveUnitSettings(Usd, [ValuationUnit.Usd]);

        Assert.Equal(Usd, UnitSettings.Main(Store));
        Assert.Equal([ValuationUnit.Usd], UnitSettings.Units(Store, Usd));
        Assert.True(UnitSettings.IsSaved(Store));
    }
}
