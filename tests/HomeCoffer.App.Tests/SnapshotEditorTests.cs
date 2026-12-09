using System.Globalization;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.App.ViewModels;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Snapshots;
using static HomeCoffer.App.Tests.SnapshotSeed;

namespace HomeCoffer.App.Tests;

/// <summary>
/// A wallet counted at 2,000 TRY on 1 June 2026 and 20 g of gold held since 1 June 2025 (never counted). The fixture's
/// unpaid TRY and USD expenses give overdue lines.
/// </summary>
public sealed class SnapshotEditorTests : EditorFixture
{
    private readonly AssetsViewModel _screen;
    private readonly Asset _wallet;
    private readonly Asset _gold;
    private readonly Snapshot _june;

    public SnapshotEditorTests()
    {
        _wallet = AddWallet(Store);
        _gold = new Asset(AssetId.New(), "Gold", AssetKind.Metal, null, Try, new StartPosition(20, 60000, D(2025, 6, 1)));
        Store.AddAsset(_gold);
        _june = Count(Store, D(2026, 6, 1), new SnapshotAccountLine(_wallet.Id, 2000));
        _screen = new AssetsViewModel(Store, Time);
    }

    private static DateOnly D(int y, int m, int d) => new(y, m, d);

    private SnapshotEditorViewModel New()
    {
        _screen.NewSnapshotCommand.Execute(null);
        return Assert.IsType<SnapshotEditorViewModel>(_screen.Dialog);
    }

    private static SnapshotAccountFieldViewModel Field(SnapshotEditorViewModel editor, Asset asset) =>
        editor.Groups.SelectMany(g => g.Fields).Single(f => f.Account == asset.Id);

    private static SnapshotLineFieldViewModel Overdue(SnapshotEditorViewModel editor) =>
        editor.Debts.Single(l => l.Name == Strings.Snapshot_Overdue && l.UnitText == "TRY");

    private static SnapshotRateFieldViewModel Rate(SnapshotEditorViewModel editor, ValuationUnit unit) => editor.Rates.Single(r => r.Unit == unit);

    [Fact]
    public void A_new_snapshot_starts_from_today_the_last_figures_and_the_last_rates()
    {
        var editor = New();

        Assert.True(editor.IsNew);
        Assert.Equal(Strings.SnapshotEditor_TitleNew, editor.Title);
        Assert.Equal((DateTime?)new DateTime(2026, 6, 10), editor.Date);
        Assert.Equal([SnapshotText.SubtotalName(Subtotal.MoneyAssets)], editor.Groups.Select(g => g.Title));
        Assert.Equal("2000", Field(editor, _wallet).AmountText);
        Assert.Equal("TRY", Field(editor, _wallet).UnitText);
        Assert.Equal("20", Field(editor, _gold).AmountText);
        Assert.Equal(Strings.Weight_Gram, Field(editor, _gold).UnitText);
        Assert.Equal([ValuationUnit.Usd, ValuationUnit.GoldGram], editor.Rates.Select(r => r.Unit));
        Assert.Equal("40", Rate(editor, ValuationUnit.Usd).Text);
        Assert.Equal("3000", Rate(editor, ValuationUnit.GoldGram).Text);
        Assert.False(Overdue(editor).IsCorrected);
        Assert.True(editor.CanSave);
        Assert.NotNull(editor.PreviewText);
    }

    [Fact]
    public void Fields_show_their_errors_and_warnings()
    {
        var editor = New();

        Field(editor, _wallet).AmountText = "";
        Assert.Equal(Strings.CardEditor_Required, Field(editor, _wallet).AmountError);
        Assert.False(editor.CanSave);
        Field(editor, _wallet).AmountText = "-5";
        Assert.Equal(Strings.Snapshot_Negative, Field(editor, _wallet).AmountError);
        Field(editor, _wallet).AmountText = "2500";
        Assert.Null(Field(editor, _wallet).AmountError);

        Field(editor, _gold).AmountText = "22";
        Assert.Equal(DisplayText.Format(Strings.SnapshotEditor_Warning, AssetText.Quantity(_gold, 20), AssetText.Quantity(_gold, 22)),
            Field(editor, _gold).WarningText);
        Assert.True(editor.CanSave);

        Rate(editor, ValuationUnit.Usd).Text = "";
        Assert.Equal(Strings.Snapshot_RateRequired, Rate(editor, ValuationUnit.Usd).Error);
        Assert.False(editor.CanSave);
        Rate(editor, ValuationUnit.Usd).Text = "41";
        Assert.True(editor.CanSave);

        editor.Date = new DateTime(2026, 6, 1);
        Assert.Equal(Strings.Snapshot_DateTaken, editor.DateError);
        Assert.False(editor.CanSave);
    }

    [Fact]
    public void A_date_change_keeps_typed_figures_and_corrected_lines_and_recounts_the_rest()
    {
        var editor = New();
        Field(editor, _wallet).AmountText = "2500";
        Overdue(editor).AmountText = "100";
        Assert.True(Overdue(editor).IsCorrected);

        editor.Date = new DateTime(2026, 5, 15);

        Assert.Equal("2500", Field(editor, _wallet).AmountText);
        Assert.Equal("100", Overdue(editor).AmountText);
        Assert.True(Overdue(editor).CanGoBack);

        Overdue(editor).BackToComputedCommand.Execute(null);

        var computed = SnapshotDebts.Compute(SnapshotData.Sources(Store), D(2026, 5, 15), Store.Calendar)
            .Single(l => l.Source == DebtSource.Overdue && l.Amount.Currency == Try);
        Assert.Equal(computed.Amount.Amount.ToString(CultureInfo.CurrentCulture), Overdue(editor).AmountText);
        Assert.False(Overdue(editor).IsCorrected);
    }

    [Fact]
    public void An_account_not_yet_held_on_the_date_has_no_field()
    {
        var editor = New();

        editor.Date = new DateTime(2025, 5, 1);

        Assert.DoesNotContain(editor.Groups.SelectMany(g => g.Fields), f => f.Account == _gold.Id);
        Assert.Contains(editor.Groups.SelectMany(g => g.Fields), f => f.Account == _wallet.Id);
    }

    [Fact]
    public void Saving_stores_the_snapshot_and_the_unit_settings()
    {
        var editor = New();
        Field(editor, _wallet).AmountText = "2500";

        editor.SaveCommand.Execute(null);

        Assert.Null(_screen.Dialog);
        Assert.True(UnitSettings.IsSaved(Store));
        var saved = Store.LoadSnapshots().Single(s => s.Date == D(2026, 6, 10));
        Assert.Equal([new SnapshotAccountLine(_wallet.Id, 2500), new SnapshotAccountLine(_gold.Id, 20)], saved.Accounts);
        Assert.Contains(saved.Lines, l => l.Source == DebtSource.Overdue);
        Assert.Equal((decimal?)40m, saved.Rates.ShownIn(ValuationUnit.Usd, ValuationUnit.Of(Try)));
        Assert.Equal(2, _screen.SnapshotRows.Count);
    }

    [Fact]
    public void Editing_loads_the_snapshot_and_saves_it_in_place()
    {
        _screen.SnapshotRows.Single(r => r.Id == _june.Id).EditCommand.Execute(null);
        var editor = Assert.IsType<SnapshotEditorViewModel>(_screen.Dialog);

        Assert.False(editor.IsNew);
        Assert.Equal((DateTime?)new DateTime(2026, 6, 1), editor.Date);
        Assert.Equal("2000", Field(editor, _wallet).AmountText);
        Assert.True(editor.HasNoDebts);
        Field(editor, _wallet).AmountText = "2200";
        editor.SaveCommand.Execute(null);

        var saved = Assert.Single(Store.LoadSnapshots());
        Assert.Equal(_june.Id, saved.Id);
        Assert.Equal(2200m, saved.Accounts.Single(l => l.Account == _wallet.Id).Amount);
    }

    [Fact]
    public void An_opened_row_lists_its_saved_versions_newest_first()
    {
        var editor = Edit();
        Field(editor, _wallet).AmountText = "2200";
        editor.SaveCommand.Execute(null);
        var row = _screen.SnapshotRows.Single(r => r.Id == _june.Id);
        Assert.Empty(row.HistoryLines); // not read until the row is opened

        row.ToggleCommand.Execute(null);

        Assert.Equal(2, row.HistoryLines.Count);
        Assert.Contains(_wallet.Name, row.HistoryLines[0]);
        Assert.Contains("2,200", row.HistoryLines[0]);
        Assert.DoesNotContain(_wallet.Name, row.HistoryLines[1]);
    }

    private SnapshotEditorViewModel Edit()
    {
        _screen.SnapshotRows.Single(r => r.Id == _june.Id).EditCommand.Execute(null);
        return Assert.IsType<SnapshotEditorViewModel>(_screen.Dialog);
    }

    [Fact]
    public void Editing_leaves_an_account_the_snapshot_did_not_count_empty_and_optional()
    {
        var bank = AddBank(Store);
        var editor = Edit();

        Assert.Equal("", Field(editor, bank).AmountText);
        Assert.Equal("", Field(editor, _gold).AmountText);
        Assert.Null(Field(editor, bank).AmountError);
        Assert.True(editor.CanSave);
        editor.SaveCommand.Execute(null);

        Assert.Equal([new SnapshotAccountLine(_wallet.Id, 2000)], Assert.Single(Store.LoadSnapshots()).Accounts);
    }

    [Fact]
    public void Editing_saves_a_figure_typed_for_an_account_the_snapshot_did_not_count()
    {
        var bank = AddBank(Store);
        var editor = Edit();

        Field(editor, bank).AmountText = "700";
        Assert.True(editor.CanSave);
        editor.SaveCommand.Execute(null);

        Assert.Equal([new SnapshotAccountLine(_wallet.Id, 2000), new SnapshotAccountLine(bank.Id, 700)],
            Assert.Single(Store.LoadSnapshots()).Accounts);
    }

    [Fact]
    public void Editing_does_not_prefill_a_traded_account_started_back_dated_after_the_snapshot()
    {
        var silver = new Asset(AssetId.New(), "Silver", AssetKind.Metal, null, Try, new StartPosition(5, 1000, D(2026, 1, 1)));
        Store.AddAsset(silver);
        var editor = Edit();

        Assert.Equal("", Field(editor, silver).AmountText);
        Assert.True(editor.CanSave);
        editor.SaveCommand.Execute(null);

        Assert.DoesNotContain(Assert.Single(Store.LoadSnapshots()).Accounts, l => l.Account == silver.Id);
    }

    [Fact]
    public void Editing_keeps_an_uncounted_field_empty_and_optional_across_a_date_change()
    {
        var bank = AddBank(Store);
        var editor = Edit();

        editor.Date = new DateTime(2026, 5, 15);

        Assert.Equal("2000", Field(editor, _wallet).AmountText);
        Assert.Equal("", Field(editor, bank).AmountText);
        Assert.True(editor.CanSave);
    }

    [Fact]
    public void An_uncounted_foreign_account_asks_for_a_rate_only_once_a_figure_is_typed()
    {
        var euro = Currency.Parse("EUR");
        var euroUnit = ValuationUnit.Of(euro);
        var bank = new Asset(AssetId.New(), "Euro bank", AssetKind.BankAccount, euro, euro);
        Store.AddAsset(bank);
        var editor = Edit();

        Assert.DoesNotContain(editor.Rates, r => r.Unit == euroUnit);
        Assert.True(editor.CanSave);
        editor.SaveCommand.Execute(null);
        Assert.Equal(_june.Accounts, Assert.Single(Store.LoadSnapshots()).Accounts);

        var again = Edit();
        Field(again, bank).AmountText = "300";
        Assert.Contains(again.Rates, r => r.Unit == euroUnit);
        Assert.False(again.CanSave);
        Rate(again, euroUnit).Text = "45";
        Assert.True(again.CanSave);
    }
}
