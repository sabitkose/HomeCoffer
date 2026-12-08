using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.App.ViewModels;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Snapshots;
using static HomeCoffer.App.Tests.SnapshotSeed;

namespace HomeCoffer.App.Tests;

/// <summary>Metal accounts, metal units, weight units and rates typed by hand, on the Net worth history tab (TRY main currency).</summary>
public sealed class MetalTests : EditorFixture
{
    private readonly AssetsViewModel _screen;

    public MetalTests() => _screen = new AssetsViewModel(Store, Time);

    private static DateOnly D(int y, int m, int d) => new(y, m, d);

    private AssetEditorViewModel NewAsset()
    {
        _screen.AddAssetCommand.Execute(null);
        var editor = Assert.IsType<AssetEditorViewModel>(_screen.Dialog);
        editor.NameText = "Coins";
        return editor;
    }

    private static MetalFormOption Form(AssetEditorViewModel editor, MetalForm form) => editor.FormOptions.Single(o => o.Form == form);

    private Asset Gold(MetalSpec metal)
    {
        var gold = new Asset(AssetId.New(), "Gold", AssetKind.Metal, null, Try, new StartPosition(10, 30000, D(2025, 6, 1))) { Metal = metal };
        Store.AddAsset(gold);
        return gold;
    }

    [Fact]
    public void A_new_metal_account_offers_the_types_of_its_metal_and_main_currency()
    {
        var editor = NewAsset();

        Assert.True(editor.IsMetal);
        Assert.Equal(Metal.Gold, editor.SelectedMetal.Metal);
        Assert.Equal(MetalForm.Pure, editor.SelectedForm!.Form);
        Assert.Equal(WeightUnit.Gram, editor.SelectedWeight.Unit);
        Assert.Contains(editor.FormOptions, o => o.Form == MetalForm.Quarter);
        Assert.True(editor.HasWeight);
        Assert.False(editor.HasFineness);

        editor.SelectedForm = Form(editor, MetalForm.Quarter);
        Assert.False(editor.HasWeight);

        editor.SelectedMetal = editor.MetalOptions.Single(o => o.Metal == Metal.Silver);
        Assert.Equal([MetalForm.Pure, MetalForm.Custom], editor.FormOptions.Select(o => o.Form));
        Assert.Equal(MetalForm.Pure, editor.SelectedForm!.Form);
    }

    [Fact]
    public void A_custom_fineness_is_checked_and_saved()
    {
        var editor = NewAsset();
        editor.SelectedMetal = editor.MetalOptions.Single(o => o.Metal == Metal.Silver);
        editor.SelectedForm = Form(editor, MetalForm.Custom);
        Assert.Equal(Strings.AssetEditor_Millesimal, editor.FinenessLabel);

        editor.FinenessText = "1200";
        Assert.Equal(Strings.AssetEditor_MillesimalRange, editor.FinenessError);
        Assert.False(editor.CanSave);

        editor.FinenessText = "925";
        editor.SelectedWeight = editor.WeightOptions.Single(o => o.Unit == WeightUnit.TroyOunce);
        Assert.Null(editor.FinenessError);
        editor.SaveCommand.Execute(null);

        var saved = Assert.Single(Store.LoadAssetStates()).Asset;
        Assert.Equal(new MetalSpec(Metal.Silver, MetalForm.Custom, WeightUnit.TroyOunce, 0.925m), saved.Metal);
        Assert.Equal(DisplayText.Format(Strings.Asset_WeightOfMetal, "2", Strings.Weight_TroyOunce, Strings.Metal_Silver),
            AssetText.Quantity(saved, 2));
    }

    [Fact]
    public void A_traded_metal_account_keeps_its_type_and_shows_it()
    {
        var gold = Gold(new MetalSpec(Metal.Gold, MetalForm.Karat22, WeightUnit.Gram));

        Store.AddTrade(new AssetTrade(Guid.NewGuid(), gold.Id, TradeKind.Buy, D(2025, 7, 1), 2, new HomeCoffer.Domain.Monetary.Money(8000, Try)));
        _screen.EditAsset(gold.Id);
        var editor = Assert.IsType<AssetEditorViewModel>(_screen.Dialog);

        Assert.True(editor.IsLocked);
        Assert.Equal(MetalForm.Karat22, editor.SelectedForm!.Form);
        Assert.Equal(DisplayText.Format(Strings.Asset_Coins, "5", Strings.MetalForm_Quarter),
            AssetText.Quantity(gold with { Metal = new MetalSpec(Metal.Gold, MetalForm.Quarter, null) }, 5));
    }

    [Fact]
    public void Coins_are_counted_and_valued_as_pure_gold()
    {
        var quarters = Gold(new MetalSpec(Metal.Gold, MetalForm.Quarter, null));
        _screen.NewSnapshotCommand.Execute(null);
        var editor = Assert.IsType<SnapshotEditorViewModel>(_screen.Dialog);
        var field = editor.Groups.SelectMany(g => g.Fields).Single(f => f.Account == quarters.Id);

        Assert.Equal(Strings.MetalForm_Quarter, field.UnitText);
        editor.Rates.Single(r => r.Unit == ValuationUnit.Usd).Text = "40";
        editor.Rates.Single(r => r.Unit == ValuationUnit.GoldGram).Text = "3000";
        editor.SaveCommand.Execute(null);

        var snapshot = Assert.Single(Store.LoadSnapshots());
        var totals = SnapshotValuation.In(snapshot, ValuationUnit.Of(Try), new Dictionary<AssetId, Asset> { [quarters.Id] = quarters })!;
        Assert.Equal(Math.Round(10 * 1.75m * 22 / 24 * 3000, 6), Math.Round(totals.MoneyAssets, 6));
        Assert.True(snapshot.Rates.IsByHand(ValuationUnit.GoldGram));
    }

    [Fact]
    public void Metal_rates_are_typed_per_the_household_weight_unit_and_marked_when_typed_by_hand()
    {
        Gold(MetalSpec.GoldGram);
        Store.SaveUnitSettings(Try, [ValuationUnit.Of(Try), ValuationUnit.GoldGram], WeightUnit.TroyOunce);
        var june = Count(Store, D(2026, 6, 1));
        _screen.Refresh();

        _screen.EditSnapshot(june.Id);
        var editor = Assert.IsType<SnapshotEditorViewModel>(_screen.Dialog);
        var rate = editor.Rates.Single(r => r.Unit == ValuationUnit.GoldGram);
        Assert.Equal(DisplayText.Format(Strings.SnapshotEditor_RateLabel, SnapshotText.Unit(ValuationUnit.GoldGram, WeightUnit.TroyOunce)), rate.Label);
        Assert.False(rate.IsByHand);
        Assert.Equal(Strings.SnapshotEditor_MetalPriceHelp, rate.Help);

        rate.Text = "62206.9536";
        Assert.True(rate.IsByHand);
        editor.SaveCommand.Execute(null);

        var saved = Assert.Single(Store.LoadSnapshots());
        Assert.Equal(2000m, Math.Round(saved.Rates.ShownIn(ValuationUnit.GoldGram, ValuationUnit.Of(Try))!.Value, 4));
        Assert.True(saved.Rates.IsByHand(ValuationUnit.GoldGram));
        var row = Assert.Single(_screen.SnapshotRows);
        Assert.Contains(row.RateLines, l => l.Contains(Strings.Weight_TroyOunce, StringComparison.Ordinal)
            && l.EndsWith(Strings.Snapshot_ByHand, StringComparison.Ordinal));

        _screen.EditSnapshot(june.Id);
        var reopened = Assert.IsType<SnapshotEditorViewModel>(_screen.Dialog);
        Assert.True(reopened.Rates.Single(r => r.Unit == ValuationUnit.GoldGram).IsByHand);
    }

    [Fact]
    public void Metal_amounts_are_shown_in_the_weight_unit()
    {
        Assert.Equal(DisplayText.Format(Strings.Unit_MetalAmount, AssetText.Number(1m), Strings.Weight_TroyOunce, Strings.Metal_Gold),
            SnapshotText.Amount(31.1034768m, ValuationUnit.GoldGram, WeightUnit.TroyOunce));
        Assert.Equal(DisplayText.Format(Strings.Unit_Metal, Strings.Weight_Gram, Strings.Metal_Silver),
            SnapshotText.Unit(ValuationUnit.MetalGram(Metal.Silver)));
    }

    [Fact]
    public void The_units_dialog_adds_metals_and_saves_the_weight_unit()
    {
        _screen.EditUnitsCommand.Execute(null);
        var editor = Assert.IsType<UnitsEditorViewModel>(_screen.Dialog);
        Assert.Equal(WeightUnit.Gram, editor.SelectedWeight.Unit);

        editor.AddText = Strings.MetalChoice_Silver;
        editor.AddCommand.Execute(null);
        editor.SelectedWeight = editor.WeightChoices.Single(c => c.Unit == WeightUnit.Tola);
        Assert.Contains(editor.Units, u => u.Text == SnapshotText.Unit(ValuationUnit.MetalGram(Metal.Silver), WeightUnit.Tola));
        editor.SaveCommand.Execute(null);

        Assert.Contains(ValuationUnit.MetalGram(Metal.Silver), Store.ValuationUnits!);
        Assert.Equal(WeightUnit.Tola, Store.MetalWeightUnit);
    }
}
