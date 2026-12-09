using HomeCoffer.App.Formatting;
using HomeCoffer.App.ViewModels;
using HomeCoffer.Domain.Snapshots;

namespace HomeCoffer.App.Tests;

/// <summary>BTC and ETH as valuation units, and rates shown in dollars or in the main currency (TRY main currency).</summary>
public sealed class CryptoAndRateDirectionTests : EditorFixture
{
    private readonly AssetsViewModel _screen;

    public CryptoAndRateDirectionTests() => _screen = new AssetsViewModel(Store, Time);

    [Fact]
    public void Crypto_amounts_keep_small_values()
    {
        Assert.Equal("1.8423 BTC", SnapshotText.Amount(1.84234m, ValuationUnit.Btc).Replace(',', '.'));
        Assert.Equal("0.00012345 ETH", SnapshotText.Amount(0.000123449m, ValuationUnit.Eth).Replace(',', '.'));
    }

    [Fact]
    public void The_units_dialog_adds_bitcoin_and_ether()
    {
        _screen.EditUnitsCommand.Execute(null);
        var editor = Assert.IsType<UnitsEditorViewModel>(_screen.Dialog);
        Assert.Contains(editor.AddChoices, c => c.StartsWith("BTC", StringComparison.Ordinal));

        editor.AddText = "BTC";
        editor.AddCommand.Execute(null);
        editor.AddText = "ETH — Ether";
        editor.AddCommand.Execute(null);
        Assert.Null(editor.AddError);
        editor.SaveCommand.Execute(null);

        Assert.Contains(ValuationUnit.Btc, Store.ValuationUnits!);
        Assert.Contains(ValuationUnit.Eth, Store.ValuationUnits!);
    }

    [Fact]
    public void The_rate_direction_defaults_to_the_main_currency_and_is_saved_from_the_units_dialog()
    {
        _screen.EditUnitsCommand.Execute(null);
        var editor = Assert.IsType<UnitsEditorViewModel>(_screen.Dialog);
        Assert.Equal(RateDirection.InMain, editor.SelectedDirection.Direction);

        editor.SelectedDirection = editor.DirectionChoices.Single(c => c.Direction == RateDirection.InUsd);
        editor.SaveCommand.Execute(null);

        Assert.Equal(RateDirection.InUsd, Store.RateDirection);
    }

    [Fact]
    public void Shown_in_dollars_the_dialog_asks_the_main_currency_rate_and_saves_stored_rates_unchanged()
    {
        Store.SaveUnitSettings(Try, [ValuationUnit.Of(Try), ValuationUnit.Usd, ValuationUnit.Btc], null, RateDirection.InUsd);

        _screen.NewSnapshotCommand.Execute(null);
        var editor = Assert.IsType<SnapshotEditorViewModel>(_screen.Dialog);

        Assert.Equal([ValuationUnit.Of(Try), ValuationUnit.Btc], editor.Rates.Select(r => r.Unit));
        Assert.All(editor.Rates, r => Assert.Equal("USD", r.MainText));
        editor.Rates[0].Text = "0.025";
        editor.Rates[1].Text = "100000";
        editor.SaveCommand.Execute(null);

        var saved = Assert.Single(Store.LoadSnapshots());
        Assert.Equal(0.025m, saved.Rates.RateOf(ValuationUnit.Of(Try)));
        Assert.Equal(100000m, saved.Rates.RateOf(ValuationUnit.Btc));
        Assert.Equal(40m, saved.Rates.ShownIn(ValuationUnit.Usd, ValuationUnit.Of(Try)));
    }
}
