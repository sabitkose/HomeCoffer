using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.App.ViewModels;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Snapshots;
using static HomeCoffer.App.Tests.SnapshotSeed;

namespace HomeCoffer.App.Tests;

public sealed class SnapshotTableTests : EditorFixture
{
    private static readonly ValuationUnit TryUnit = ValuationUnit.Of(Currency.Parse("TRY"));

    private static DateOnly D(int y, int m, int d) => new(y, m, d);

    private static readonly string[] TotalHeaders = [Strings.Snapshot_TotalAssets, Strings.Snapshot_TotalDebt, Strings.Snapshot_NetWorth];

    [Fact]
    public void Without_snapshots_the_table_says_so()
    {
        var screen = new AssetsViewModel(Store, Time);

        Assert.True(screen.HasNoSnapshots);
        Assert.Empty(screen.SnapshotRows);
        Assert.Equal(TotalHeaders, screen.ColumnHeaders);
        Assert.Equal(["TRY", "USD", SnapshotText.Unit(ValuationUnit.GoldGram)], screen.UnitChoices.Select(c => c.Label));
        Assert.Equal(TryUnit, screen.ShownUnit!.Unit);
    }

    [Fact]
    public void Rows_show_each_account_the_money_total_and_the_totals_newest_first()
    {
        var wallet = AddWallet(Store);
        var bank = AddBank(Store, "Bank");
        Count(Store, D(2026, 5, 1), new SnapshotAccountLine(wallet.Id, 2000));
        Count(Store, D(2026, 6, 1), new SnapshotAccountLine(wallet.Id, 4000), new SnapshotAccountLine(bank.Id, 36000));

        var screen = new AssetsViewModel(Store, Time);

        Assert.Equal(["Bank", "Wallet", DisplayText.Format(Strings.Snapshots_UnitTotal, "TRY"), .. TotalHeaders], screen.ColumnHeaders);
        Assert.Equal([DisplayText.Date(D(2026, 6, 1)), DisplayText.Date(D(2026, 5, 1))], screen.SnapshotRows.Select(r => r.DateText));
        var amount = (decimal a) => SnapshotText.Amount(a, TryUnit);
        Assert.Equal([amount(36000), amount(4000), amount(40000), amount(40000), amount(0), amount(40000)], screen.SnapshotRows[0].Cells);
        Assert.Equal([Strings.Snapshots_Missing, amount(2000), amount(2000), amount(2000), amount(0), amount(2000)], screen.SnapshotRows[1].Cells);
    }

    [Fact]
    public void Closed_accounts_have_columns_only_when_asked_for()
    {
        var wallet = AddWallet(Store);
        var bank = AddBank(Store, "Bank");
        Count(Store, D(2026, 5, 1), new SnapshotAccountLine(wallet.Id, 2000), new SnapshotAccountLine(bank.Id, 36000));
        var screen = new AssetsViewModel(Store, Time);
        Assert.False(screen.HasClosedColumns);

        Store.CloseAsset(bank.Id, D(2026, 6, 1));
        screen.Refresh();

        var total = DisplayText.Format(Strings.Snapshots_UnitTotal, "TRY");
        var amount = (decimal a) => SnapshotText.Amount(a, TryUnit);
        Assert.True(screen.HasClosedColumns);
        Assert.Equal(["Wallet", total, .. TotalHeaders], screen.ColumnHeaders);
        // The closed account is still counted in the totals.
        Assert.Equal([amount(2000), amount(38000), amount(38000), amount(0), amount(38000)], screen.SnapshotRows[0].Cells);

        screen.ShowClosedColumns = true;

        Assert.Equal(["Bank", "Wallet", total, .. TotalHeaders], screen.ColumnHeaders);
        Assert.Equal([amount(36000), amount(2000), amount(38000), amount(38000), amount(0), amount(38000)], screen.SnapshotRows[0].Cells);
    }

    [Fact]
    public void Lines_show_in_their_own_unit_with_a_mark_when_corrected()
    {
        var gold = new Asset(AssetId.New(), "Gold", AssetKind.Metal, null, Try, new StartPosition(20, 60000, D(2025, 6, 1)));
        Store.AddAsset(gold);
        Store.AddSnapshot(new Snapshot(SnapshotId.New(), D(2026, 6, 1), Rates(), [new SnapshotAccountLine(gold.Id, 22)],
        [
            new SnapshotDebtLine(Guid.NewGuid(), DebtSide.Debt, DebtSource.Loan, Guid.NewGuid(), "Home loan", new Money(20000, Try), Corrected: true),
            new SnapshotDebtLine(Guid.NewGuid(), DebtSide.Receivable, DebtSource.PersonalDebt, Guid.NewGuid(), "Friend", new Money(6000, Try)),
            new SnapshotDebtLine(Guid.NewGuid(), DebtSide.Debt, DebtSource.Overdue, null, null, new Money(300, Try)),
        ]));

        var screen = new AssetsViewModel(Store, Time);

        Assert.Equal(["Gold", "Friend", "Home loan", DisplayText.Format(Strings.Snapshots_OverdueColumn, Strings.Snapshot_Overdue, "TRY"),
            DisplayText.Format(Strings.Snapshots_UnitTotal, SnapshotText.Unit(ValuationUnit.GoldGram)), .. TotalHeaders], screen.ColumnHeaders);
        var cells = screen.SnapshotRows[0].Cells;
        Assert.Equal(AssetText.Quantity(gold, 22), cells[0]);
        Assert.Equal(SnapshotText.Amount(6000, TryUnit), cells[1]);
        Assert.Equal(SnapshotText.Amount(20000, TryUnit) + " ✎", cells[2]);
        Assert.Equal(SnapshotText.Amount(22, ValuationUnit.GoldGram), cells[4]);
        // 22 g × 3,000 + 6,000 = 72,000 TRY of assets; 20,300 TRY of debt.
        Assert.Equal([SnapshotText.Amount(72000, TryUnit), SnapshotText.Amount(20300, TryUnit), SnapshotText.Amount(51700, TryUnit)], cells.Skip(5));
    }

    [Fact]
    public void Choosing_another_unit_converts_only_the_totals_and_keeps_rows_open()
    {
        var wallet = AddWallet(Store);
        Count(Store, D(2026, 6, 1), new SnapshotAccountLine(wallet.Id, 4000));
        var screen = new AssetsViewModel(Store, Time);
        var row = screen.SnapshotRows[0];
        row.ToggleCommand.Execute(null);

        screen.ShownUnit = screen.UnitChoices.Single(c => c.Unit == ValuationUnit.Usd);

        Assert.Same(row, screen.SnapshotRows[0]);
        Assert.True(row.IsOpen);
        Assert.Equal([SnapshotText.Amount(4000, TryUnit), SnapshotText.Amount(4000, TryUnit),
            SnapshotText.Amount(100, ValuationUnit.Usd), SnapshotText.Amount(0, ValuationUnit.Usd), SnapshotText.Amount(100, ValuationUnit.Usd)], row.Cells);
    }

    [Fact]
    public void A_unit_without_a_rate_shows_dashes_in_the_totals()
    {
        var wallet = AddWallet(Store);
        Count(Store, D(2026, 6, 1), new SnapshotAccountLine(wallet.Id, 4000));
        Store.SaveUnitSettings(Try, [TryUnit, ValuationUnit.Parse("EUR")]);
        var screen = new AssetsViewModel(Store, Time);

        screen.ShownUnit = screen.UnitChoices.Single(c => c.Label == "EUR");

        Assert.Equal([Strings.Snapshots_Missing, Strings.Snapshots_Missing, Strings.Snapshots_Missing], screen.SnapshotRows[0].Cells.TakeLast(3));
        Assert.Equal(DisplayText.Format(Strings.Snapshot_UnitTotals, "EUR", Strings.Snapshots_Missing, Strings.Snapshots_Missing, Strings.Snapshots_Missing),
            screen.SnapshotRows[0].UnitTotalLines[1]);
    }

    [Fact]
    public void The_chosen_unit_survives_a_refresh_and_falls_back_to_the_main_currency()
    {
        var screen = new AssetsViewModel(Store, Time);
        screen.ShownUnit = screen.UnitChoices.Single(c => c.Unit == ValuationUnit.Usd);

        screen.Refresh();
        Assert.Equal(ValuationUnit.Usd, screen.ShownUnit!.Unit);

        Store.SaveUnitSettings(Try, [TryUnit, ValuationUnit.GoldGram]);
        screen.Refresh();
        Assert.Equal(TryUnit, screen.ShownUnit!.Unit);
    }

    [Fact]
    public void Opening_a_row_shows_rates_warnings_corrected_lines_and_totals_per_unit()
    {
        var wallet = AddWallet(Store);
        var gold = new Asset(AssetId.New(), "Gold", AssetKind.Metal, null, Try, new StartPosition(20, 60000, D(2025, 6, 1)));
        Store.AddAsset(gold);
        Store.AddSnapshot(new Snapshot(SnapshotId.New(), D(2026, 6, 1), Rates(),
            [new SnapshotAccountLine(wallet.Id, 4000), new SnapshotAccountLine(gold.Id, 22)],
            [
                new SnapshotDebtLine(Guid.NewGuid(), DebtSide.Debt, DebtSource.Loan, Guid.NewGuid(), "Home loan", new Money(20000, Try), Corrected: true),
                new SnapshotDebtLine(Guid.NewGuid(), DebtSide.Receivable, DebtSource.PersonalDebt, Guid.NewGuid(), "Friend", new Money(6000, Try)),
            ]));
        var row = Assert.Single(new AssetsViewModel(Store, Time).SnapshotRows);

        // 4,000 + 22 g × 3,000 + 6,000 = 76,000 TRY of assets; 76,000 − 20,000 = 56,000 TRY net worth.
        Assert.Equal(DisplayText.Format(Strings.Snapshot_UnitTotals, "TRY", SnapshotText.Amount(76000, TryUnit), SnapshotText.Amount(20000, TryUnit),
            SnapshotText.Amount(56000, TryUnit)), row.UnitTotalLines[0]);
        Assert.Equal(DisplayText.Format(Strings.Snapshot_UnitTotals, "USD", SnapshotText.Amount(1900, ValuationUnit.Usd), SnapshotText.Amount(500, ValuationUnit.Usd),
            SnapshotText.Amount(1400, ValuationUnit.Usd)), row.UnitTotalLines[1]);
        Assert.Equal(3, row.UnitTotalLines.Count);
        Assert.True(row.HasCorrected);
        Assert.Equal(DisplayText.Format(Strings.Snapshot_Line, "Home loan", SnapshotText.Amount(20000, TryUnit)), Assert.Single(row.CorrectedLines));
        Assert.Equal([SnapshotText.Rate(ValuationUnit.Usd, TryUnit, Rates()), SnapshotText.Rate(ValuationUnit.GoldGram, TryUnit, Rates())], row.RateLines);
        Assert.True(row.HasWarnings);
        Assert.Equal(DisplayText.Format(Strings.Snapshot_Warning, "Gold", AssetText.Quantity(gold, 20), AssetText.Quantity(gold, 22)),
            Assert.Single(row.WarningLines));
    }

    [Fact]
    public void Five_snapshots_are_listed_and_each_ask_adds_five_more()
    {
        var wallet = AddWallet(Store);
        for (var month = 1; month <= 12; month++)
        {
            Count(Store, D(2025, month, 1), new SnapshotAccountLine(wallet.Id, month));
        }

        var screen = new AssetsViewModel(Store, Time);
        Assert.Equal(5, screen.SnapshotRows.Count);
        Assert.Equal(DisplayText.Date(D(2025, 12, 1)), screen.SnapshotRows[0].DateText);
        Assert.True(screen.HasMoreSnapshots);
        var first = screen.SnapshotRows[0];
        first.ToggleCommand.Execute(null);

        screen.ShowMoreSnapshotsCommand.Execute(null);
        Assert.Equal(10, screen.SnapshotRows.Count);
        Assert.Same(first, screen.SnapshotRows[0]);
        Assert.True(first.IsOpen);

        screen.ShowMoreSnapshotsCommand.Execute(null);
        Assert.Equal(12, screen.SnapshotRows.Count);
        Assert.False(screen.HasMoreSnapshots);

        screen.Refresh();
        Assert.Equal(12, screen.SnapshotRows.Count);
    }

    [Fact]
    public void Opening_an_older_snapshot_lists_the_rows_down_to_it()
    {
        var wallet = AddWallet(Store);
        for (var month = 1; month <= 12; month++)
        {
            Count(Store, D(2025, month, 1), new SnapshotAccountLine(wallet.Id, month));
        }

        var screen = new AssetsViewModel(Store, Time);
        var seventh = Store.LoadSnapshots().Single(s => s.Date == D(2025, 6, 1)).Id;

        screen.OpenSnapshot(seventh);

        Assert.Equal(10, screen.SnapshotRows.Count);
        Assert.True(screen.SnapshotRows[6].IsOpen);
    }

    [Fact]
    public void Deleting_asks_first_then_removes_the_row()
    {
        var wallet = AddWallet(Store);
        Count(Store, D(2026, 6, 1), new SnapshotAccountLine(wallet.Id, 4000));
        var screen = new AssetsViewModel(Store, Time);
        var row = screen.SnapshotRows[0];

        row.DeleteCommand.Execute(null);
        Assert.True(row.ConfirmingDelete);
        Assert.Single(Store.LoadSnapshots());
        row.ConfirmDeleteCommand.Execute(null);

        Assert.Empty(Store.LoadSnapshots());
        Assert.True(screen.HasNoSnapshots);
        Assert.Equal(Strings.Asset_NotCounted, screen.Groups[0].Boxes[0].ValueText);
    }
}
