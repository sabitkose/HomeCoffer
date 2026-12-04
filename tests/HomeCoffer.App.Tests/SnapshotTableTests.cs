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

    private static string Values(params (decimal Amount, ValuationUnit Unit)[] values) =>
        string.Join(" · ", values.Select(v => SnapshotText.Amount(v.Amount, v.Unit)));

    [Fact]
    public void Without_snapshots_the_table_says_so()
    {
        var screen = new AssetsViewModel(Store, Time);

        Assert.True(screen.HasNoSnapshots);
        Assert.Empty(screen.SnapshotRows);
        Assert.Equal(["TRY", "USD", Strings.Unit_GoldGrams], screen.UnitHeaders);
    }

    [Fact]
    public void Rows_show_net_worth_in_every_unit_newest_first()
    {
        var wallet = AddWallet(Store);
        var bank = AddBank(Store);
        Count(Store, D(2026, 5, 1), new SnapshotAccountLine(wallet.Id, 2000), new SnapshotAccountLine(bank.Id, 28000));
        Count(Store, D(2026, 6, 1), new SnapshotAccountLine(wallet.Id, 4000), new SnapshotAccountLine(bank.Id, 36000));

        var screen = new AssetsViewModel(Store, Time);

        Assert.False(screen.HasNoSnapshots);
        Assert.Equal([DisplayText.Date(D(2026, 6, 1)), DisplayText.Date(D(2026, 5, 1))], screen.SnapshotRows.Select(r => r.DateText));
        Assert.Equal([SnapshotText.Amount(40000, TryUnit), SnapshotText.Amount(1000, ValuationUnit.Usd), SnapshotText.Amount(40000m / 3000m, ValuationUnit.GoldGram)],
            screen.SnapshotRows[0].Cells);
    }

    [Fact]
    public void A_unit_without_a_rate_in_an_older_snapshot_shows_a_dash()
    {
        var wallet = AddWallet(Store);
        Count(Store, D(2026, 6, 1), new SnapshotAccountLine(wallet.Id, 4000));
        Store.SaveUnitSettings(Try, [TryUnit, ValuationUnit.Parse("EUR")]);

        var screen = new AssetsViewModel(Store, Time);

        Assert.Equal(["TRY", "EUR"], screen.UnitHeaders);
        Assert.Equal([SnapshotText.Amount(4000, TryUnit), Strings.Snapshots_Missing], screen.SnapshotRows[0].Cells);
    }

    [Fact]
    public void Opening_a_row_shows_totals_figures_lines_and_rates()
    {
        var wallet = AddWallet(Store);
        var gold = new Asset(AssetId.New(), "Gold", AssetKind.Metal, null, Try, new StartPosition(20, 60000, D(2025, 6, 1)));
        Store.AddAsset(gold);
        var snapshot = new Snapshot(SnapshotId.New(), D(2026, 6, 1), Rates(),
            [new SnapshotAccountLine(wallet.Id, 4000), new SnapshotAccountLine(gold.Id, 22)],
            [
                new SnapshotDebtLine(Guid.NewGuid(), DebtSide.Debt, DebtSource.Loan, Guid.NewGuid(), "Home loan", new Money(20000, Try), Corrected: true),
                new SnapshotDebtLine(Guid.NewGuid(), DebtSide.Receivable, DebtSource.PersonalDebt, Guid.NewGuid(), "Friend", new Money(6000, Try)),
            ]);
        Store.AddSnapshot(snapshot);
        var row = Assert.Single(new AssetsViewModel(Store, Time).SnapshotRows);

        Assert.False(row.IsOpen);
        row.ToggleCommand.Execute(null);
        Assert.True(row.IsOpen);

        Assert.Equal([Strings.Snapshot_TotalAssets, Strings.Subtotal_MoneyAssets, Strings.Subtotal_Investments, Strings.Subtotal_Valuables,
            Strings.Subtotal_Receivables, Strings.Snapshot_TotalDebt, Strings.Snapshot_NetWorth], row.TotalLines.Select(l => l.Label));
        // 4,000 + 22 g × 3,000 + 6,000 = 76,000 TRY of assets; 76,000 − 20,000 = 56,000 TRY net worth.
        Assert.Equal(Values((76000, TryUnit), (1900, ValuationUnit.Usd), (76000m / 3000m, ValuationUnit.GoldGram)), row.TotalLines[0].Values);
        Assert.Equal(Values((56000, TryUnit), (1400, ValuationUnit.Usd), (56000m / 3000m, ValuationUnit.GoldGram)), row.TotalLines[^1].Values);
        Assert.Equal([DisplayText.Format(Strings.Snapshot_Line, "Wallet", SnapshotText.Amount(4000, TryUnit)),
            DisplayText.Format(Strings.Snapshot_Line, "Gold", AssetText.Quantity(gold, 22))], row.AccountLines);
        Assert.Equal(DisplayText.Format(Strings.Snapshot_Corrected, DisplayText.Format(Strings.Snapshot_Line, "Home loan", SnapshotText.Amount(20000, TryUnit))),
            Assert.Single(row.DebtLines));
        Assert.Equal(DisplayText.Format(Strings.Snapshot_Line, "Friend", SnapshotText.Amount(6000, TryUnit)), Assert.Single(row.ReceivableLines));
        Assert.Equal([SnapshotText.Rate(ValuationUnit.Usd, TryUnit, Rates()), SnapshotText.Rate(ValuationUnit.GoldGram, TryUnit, Rates())], row.RateLines);
        Assert.Equal("1 USD = 40 TRY", SnapshotText.Rate(ValuationUnit.Usd, TryUnit, Rates()));
        // Trades hold 20 g on that day: the 22 g figure is flagged.
        Assert.True(row.HasWarnings);
        Assert.Equal(DisplayText.Format(Strings.Snapshot_Warning, "Gold", AssetText.Quantity(gold, 20), AssetText.Quantity(gold, 22)),
            Assert.Single(row.WarningLines));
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
