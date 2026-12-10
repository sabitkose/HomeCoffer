using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.App.ViewModels;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Family;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Snapshots;
using static HomeCoffer.App.Tests.SnapshotSeed;

namespace HomeCoffer.App.Tests;

public sealed class FamilyAndLiquidTests : EditorFixture
{
    private static readonly ValuationUnit TryUnit = ValuationUnit.Of(Currency.Parse("TRY"));

    private readonly AssetsViewModel _screen;

    public FamilyAndLiquidTests() => _screen = new AssetsViewModel(Store, Time);

    private static DateOnly D(int y, int m, int d) => new(y, m, d);

    private FamilyEditorViewModel OpenFamily()
    {
        return new FamilyEditorViewModel(Store, changed =>
        {
            if (changed)
            {
                _screen.Refresh();
            }
        });
    }

    private FamilyMember[] SaveFamily(params string[] names)
    {
        Store.SaveFamilyMembers([.. names.Select(n => new FamilyMember(FamilyMemberId.New(), n))]);
        _screen.Refresh();
        return [.. Store.LoadFamilyMembers()];
    }

    [Fact]
    public void A_new_asset_is_owned_by_this_devices_member_until_that_member_is_removed()
    {
        var members = SaveFamily("Mom", "Dad");
        var screen = new AssetsViewModel(Store, Time, member: members[1].Id);

        screen.AddAssetCommand.Execute(null);
        Assert.Equal(members[1].Id, Assert.IsType<AssetEditorViewModel>(screen.Dialog).SelectedOwner.Member);

        Store.SaveFamilyMembers([members[0]]);
        screen.AddAssetCommand.Execute(null);
        Assert.Null(Assert.IsType<AssetEditorViewModel>(screen.Dialog).SelectedOwner.Member);
    }

    [Fact]
    public void The_family_dialog_adds_renames_and_saves()
    {
        Assert.False(_screen.HasOwnerFilter);
        var dialog = OpenFamily();
        Assert.True(dialog.HasNoMembers);

        dialog.AddText = "Mum";
        dialog.AddCommand.Execute(null);
        dialog.AddText = "Dad";
        dialog.AddCommand.Execute(null);
        dialog.Members[1].Name = "Father";
        dialog.SaveCommand.Execute(null);

        Assert.Null(_screen.Dialog);
        Assert.Equal(["Mum", "Father"], Store.LoadFamilyMembers().Select(m => m.Name));
        Assert.True(_screen.HasOwnerFilter);
        Assert.Equal([Strings.Assets_AllOwners, "Mum", "Father", Strings.Owner_Shared], _screen.OwnerFilters.Select(o => o.Label));
    }

    [Fact]
    public void Empty_or_repeated_names_cannot_be_saved()
    {
        var dialog = OpenFamily();
        dialog.AddText = "Ali";
        dialog.AddCommand.Execute(null);
        dialog.AddText = "ali";
        dialog.AddCommand.Execute(null);

        Assert.Equal(Strings.FamilyEditor_NameTaken, dialog.ListError);
        Assert.False(dialog.CanSave);

        dialog.Members[1].Name = " ";
        Assert.Equal(Strings.FamilyEditor_NameRequired, dialog.ListError);

        dialog.Members[1].Name = "Ayşe";
        Assert.True(dialog.CanSave);
    }

    [Fact]
    public void Removing_a_member_with_accounts_asks_first_and_makes_them_shared()
    {
        var ali = SaveFamily("Ali")[0];
        var wallet = new Asset(AssetId.New(), "Ali's wallet", AssetKind.Cash, Lira, Lira) { Owner = ali.Id };
        Store.AddAsset(wallet);
        var dialog = OpenFamily();
        var row = dialog.Members[0];

        row.RemoveCommand.Execute(null);
        Assert.True(row.ConfirmingRemove);
        Assert.Equal(DisplayText.Format(Strings.FamilyEditor_OwnsAccounts, "Ali", 1), row.OwnsAccountsText);
        row.CancelRemoveCommand.Execute(null);
        Assert.Single(dialog.Members);

        row.RemoveCommand.Execute(null);
        row.ConfirmRemoveCommand.Execute(null);
        dialog.SaveCommand.Execute(null);

        Assert.Empty(Store.LoadFamilyMembers());
        Assert.Null(Store.LoadAssetState(wallet.Id).Asset.Owner);
        Assert.False(_screen.HasOwnerFilter);
    }

    [Fact]
    public void Liquid_follows_the_kind_and_the_owner_is_saved()
    {
        var mum = SaveFamily("Mum")[0];
        _screen.AddAssetCommand.Execute(null);
        var editor = Assert.IsType<AssetEditorViewModel>(_screen.Dialog);
        Assert.True(editor.HasOwners);
        Assert.Equal([Strings.Owner_Shared, "Mum"], editor.OwnerOptions.Select(o => o.Label));
        Assert.Null(editor.SelectedOwner.Member);

        editor.NameText = "Home";
        editor.SelectedKind = editor.KindOptions.Single(o => o.Kind == AssetKind.Home);
        Assert.False(editor.IsLiquid);
        editor.SelectedKind = editor.KindOptions.Single(o => o.Kind == AssetKind.Investment);
        Assert.True(editor.IsLiquid);
        editor.IsLiquid = false;
        editor.SelectedOwner = editor.OwnerOptions[1];
        editor.SaveCommand.Execute(null);

        var saved = Assert.Single(Store.LoadAssetStates()).Asset;
        Assert.False(saved.IsLiquid);
        Assert.Equal(mum.Id, saved.Owner);

        _screen.EditAsset(saved.Id);
        var again = Assert.IsType<AssetEditorViewModel>(_screen.Dialog);
        Assert.False(again.IsLiquid);
        Assert.Equal(mum.Id, again.SelectedOwner.Member);
    }

    [Fact]
    public void Without_family_members_the_owner_choice_is_hidden()
    {
        _screen.AddAssetCommand.Execute(null);
        var editor = Assert.IsType<AssetEditorViewModel>(_screen.Dialog);

        Assert.False(editor.HasOwners);
        Assert.True(editor.IsLiquid);
    }

    [Fact]
    public void The_owner_filter_narrows_the_accounts_and_the_table_and_hides_debts_and_net_worth()
    {
        var mum = SaveFamily("Mum")[0];
        var wallet = new Asset(AssetId.New(), "Mum's wallet", AssetKind.Cash, Lira, Lira) { Owner = mum.Id };
        Store.AddAsset(wallet);
        var bank = AddBank(Store, "Bank");
        Store.AddSnapshot(new Snapshot(SnapshotId.New(), D(2026, 6, 1), Rates(),
            [new SnapshotAccountLine(wallet.Id, 4000), new SnapshotAccountLine(bank.Id, 36000)],
            [new SnapshotDebtLine(Guid.NewGuid(), DebtSide.Debt, DebtSource.Loan, Guid.NewGuid(), "Loan", new Money(10000, Try))]));
        Count(Store, D(2026, 5, 1), new SnapshotAccountLine(bank.Id, 30000));
        _screen.Refresh();
        Assert.Null(_screen.FilterBannerText);

        _screen.OwnerFilter = _screen.OwnerFilters.Single(o => o.Label == "Mum");

        Assert.Equal(DisplayText.Format(Strings.Assets_FilterBanner, "Mum"), _screen.FilterBannerText);
        Assert.Equal(["Mum's wallet"], _screen.Groups.SelectMany(g => g.Boxes).Select(b => b.Name));
        Assert.Equal(["Mum's wallet", DisplayText.Format(Strings.Snapshots_UnitTotal, "TRY"), Strings.Snapshot_TotalAssets], _screen.ColumnHeaders);
        var row = Assert.Single(_screen.SnapshotRows); // the May snapshot counts none of Mum's accounts
        var amount = (decimal a) => SnapshotText.Amount(a, TryUnit);
        Assert.Equal([amount(4000), amount(4000), amount(4000)], row.Cells);
        Assert.All(row.UnitTotalLines, l => Assert.DoesNotContain(Strings.Snapshot_TotalDebt, l, StringComparison.Ordinal));

        _screen.OwnerFilter = _screen.OwnerFilters.Single(o => o.Label == Strings.Owner_Shared);
        Assert.Equal(["Bank"], _screen.Groups.SelectMany(g => g.Boxes).Select(b => b.Name));
        Assert.Equal(2, _screen.SnapshotRows.Count);

        _screen.ClearFilterCommand.Execute(null);
        Assert.Null(_screen.FilterBannerText);
        Assert.Equal(2, _screen.Groups.SelectMany(g => g.Boxes).Count());
        Assert.Contains(Strings.Snapshot_NetWorth, _screen.ColumnHeaders);
    }

    [Fact]
    public void The_filter_survives_a_refresh()
    {
        SaveFamily("Mum");
        _screen.OwnerFilter = _screen.OwnerFilters[1];

        _screen.Refresh();

        Assert.Equal("Mum", _screen.OwnerFilter!.Label);
        Assert.NotNull(_screen.FilterBannerText);
    }
}
