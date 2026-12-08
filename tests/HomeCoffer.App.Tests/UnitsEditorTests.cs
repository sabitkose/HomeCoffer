using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.App.ViewModels;
using HomeCoffer.Domain.Snapshots;

namespace HomeCoffer.App.Tests;

public sealed class UnitsEditorTests : EditorFixture
{
    private readonly AssetsViewModel _screen;

    public UnitsEditorTests() => _screen = new AssetsViewModel(Store, Time);

    private static string Display(string code) => CurrencyCatalog.Find(CurrencyCatalog.All, code)!.Display;

    private UnitsEditorViewModel Open()
    {
        _screen.EditUnitsCommand.Execute(null);
        return Assert.IsType<UnitsEditorViewModel>(_screen.Dialog);
    }

    [Fact]
    public void The_dialog_starts_with_the_computed_settings_and_the_main_currency_cannot_be_removed()
    {
        var editor = Open();

        Assert.Equal(Display("TRY"), editor.MainCurrencyText);
        Assert.Equal(["TRY", "USD", SnapshotText.Unit(ValuationUnit.GoldGram)], editor.Units.Select(u => u.Text));
        Assert.Equal([false, true, true], editor.Units.Select(u => u.CanRemove));
        Assert.Equal(Strings.MetalChoice_Gold, editor.AddChoices[0]);
        Assert.True(editor.CanSave);
    }

    [Fact]
    public void Units_are_added_and_removed_then_saved_for_the_household()
    {
        var editor = Open();

        editor.Units.Single(u => u.Unit == ValuationUnit.Usd).RemoveCommand.Execute(null);
        editor.AddText = Display("EUR");
        editor.AddCommand.Execute(null);
        editor.AddText = Strings.MetalChoice_Gold;
        editor.AddCommand.Execute(null);
        editor.AddText = "nothing";
        editor.AddCommand.Execute(null);
        Assert.Equal(Strings.Editor_CurrencyUnknown, editor.AddError);

        editor.SaveCommand.Execute(null);

        Assert.Null(_screen.Dialog);
        Assert.Equal(Try, Store.MainCurrency);
        Assert.Equal([ValuationUnit.Of(Try), ValuationUnit.GoldGram, ValuationUnit.Parse("EUR")], Store.ValuationUnits);
        Assert.Equal(["TRY", SnapshotText.Unit(ValuationUnit.GoldGram), "EUR"], _screen.UnitChoices.Select(c => c.Label));
    }

    [Fact]
    public void A_new_main_currency_joins_the_list_and_the_old_one_becomes_removable()
    {
        var editor = Open();
        editor.Units.Single(u => u.Unit == ValuationUnit.Usd).RemoveCommand.Execute(null);

        editor.MainCurrencyText = Display("USD");

        Assert.Equal(["USD", "TRY", SnapshotText.Unit(ValuationUnit.GoldGram)], editor.Units.Select(u => u.Text));
        Assert.Equal([false, true, true], editor.Units.Select(u => u.CanRemove));
        editor.MainCurrencyText = "nothing";
        Assert.Equal(Strings.Editor_CurrencyUnknown, editor.MainCurrencyError);
        Assert.False(editor.CanSave);
    }
}
