# Snapshot Table Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Replace the snapshot table's "net worth per unit" columns with a column per account, receivable and debt line, a
total per money unit, and Total assets · Total debt · Net worth in a unit the user picks; trim the opened row to what the
table does not show.

**Architecture:** A new domain class `SnapshotTable` works out the columns across all snapshots and each snapshot's figure
in a column. `AssetsViewModel` adds a "Show totals in" choice; `SnapshotRowViewModel` turns the columns into cell texts
and keeps only rates, warnings, corrected lines and per-unit totals for the opened part. The view scrolls the cells
sideways while the Date column stays put (each row's cell strip is its own `ScrollViewer`, kept in step by code-behind).

**Tech Stack:** .NET 10, C#, Avalonia 11, CommunityToolkit.Mvvm, xUnit.

**Spec:** `docs/superpowers/specs/2026-12-04-asset-snapshots-design.md`, sections "Net worth history screen" ›
"Snapshots section (top)" and "Snapshot table" (revised 2026-12-05).

## Global Constraints

- Everything in the repository is in English; Turkish only in `Strings.tr.resx`.
- No new dependencies. Build with no warnings: `dotnet build HomeCoffer.slnx -c Release` must report 0 warnings.
- No schema change: the table is computed from the stored snapshots.
- The unit choice is not saved; it starts on the main currency.
- Cells of groups 1–3 are not converted: each shows its figure in its own unit. A line corrected by hand carries "✎".
- "—" (`Strings.Snapshots_Missing`) for: an account or line the snapshot lacks, a per-currency total with no figure in
  that unit, a total when the snapshot has no rate for the chosen unit.
- Commit messages: plain English sentence, ending with the `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>` line.
- Branch: `asset-snapshots` (already checked out). Do not push.

## Files

- Create `src/HomeCoffer.Domain/Snapshots/SnapshotTable.cs` — columns and cell figures (Task 1).
- Modify `src/HomeCoffer.Domain/Assets/Asset.cs` — `AssetKinds.GroupRank` shared by the screen and the table (Task 1).
- Create `tests/HomeCoffer.Domain.Tests/Snapshots/SnapshotTableTests.cs` (Task 1).
- Modify `src/HomeCoffer.App/Formatting/SnapshotText.cs` — column headers and cell texts (Task 2).
- Modify `src/HomeCoffer.App/ViewModels/SnapshotRowViewModel.cs`, `AssetsViewModel.cs` (Task 2).
- Modify `src/HomeCoffer.App/Resources/Strings.resx`, `Strings.tr.resx` (Task 2).
- Modify `tests/HomeCoffer.App.Tests/SnapshotTableTests.cs`, `UnitsEditorTests.cs` (Task 2).
- Modify `src/HomeCoffer.App/Views/AssetsView.axaml`, `AssetsView.axaml.cs` (Task 3).
- Modify the spec's "Decisions made while planning" section (Task 3).

---

### Task 1: `SnapshotTable` in the domain

**Files:**
- Modify: `src/HomeCoffer.Domain/Assets/Asset.cs` (class `AssetKinds`)
- Create: `src/HomeCoffer.Domain/Snapshots/SnapshotTable.cs`
- Test: `tests/HomeCoffer.Domain.Tests/Snapshots/SnapshotTableTests.cs`

**Interfaces:**
- Consumes: `Snapshot`, `SnapshotAccountLine`, `SnapshotDebtLine` (with `.Key`), `SnapshotRules.SubtotalOf`, `SnapshotRules.UnitOf`,
  `ValuationUnit`, `Asset`, `AssetKind`.
- Produces:
  - `AssetKinds.GroupRank(this AssetKind kind) : int` — Cash/BankAccount 0, Metal 1, Currency 2, Investment 3, Home/Car 4, Other 5.
  - `enum SnapshotColumnGroup { Accounts, Receivables, Debts, CurrencyTotals }`
  - `sealed record SnapshotColumn(SnapshotColumnGroup Group, AssetId? Account = null, SnapshotDebtLine? Line = null, ValuationUnit? Unit = null)`
    — `Line` is the line as in the newest snapshot that has it (its `Name`, `Source` and `Amount.Currency` give the header).
  - `static class SnapshotTable` with
    - `IReadOnlyList<SnapshotColumn> Columns(IReadOnlyList<Snapshot> snapshots, IReadOnlyDictionary<AssetId, Asset> assets, ValuationUnit main)`
    - `SnapshotAccountLine? AccountLine(Snapshot snapshot, SnapshotColumn column)`
    - `SnapshotDebtLine? DebtLine(Snapshot snapshot, SnapshotColumn column)`
    - `decimal? CurrencyTotal(Snapshot snapshot, SnapshotColumn column, IReadOnlyDictionary<AssetId, Asset> assets)`

- [ ] **Step 1: Write the failing tests**

```csharp
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Snapshots;
using static HomeCoffer.Domain.Tests.Snapshots.SnapshotFixture;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Snapshots;

public sealed class SnapshotTableTests
{
    private static readonly Currency Gbp = Currency.Parse("GBP");
    private static readonly Currency Eur = Currency.Parse("EUR");
    private static DateOnly D(int y, int m, int d) => new(y, m, d);

    private static Asset Account(string name, AssetKind kind, Currency? held = null) =>
        new(AssetId.New(), name, kind, kind is AssetKind.Cash or AssetKind.BankAccount or AssetKind.Currency ? held ?? Try : null, Try);

    private static Dictionary<AssetId, Asset> ById(params Asset[] assets) => assets.ToDictionary(a => a.Id);

    private static Snapshot Snap(DateOnly date, SnapshotAccountLine[] accounts, params SnapshotDebtLine[] lines) =>
        new(SnapshotId.New(), date, Rates(), accounts, lines);

    [Fact]
    public void Account_columns_follow_the_groups_then_the_name_and_skip_uncounted_accounts()
    {
        var home = Account("Home", AssetKind.Home);
        var pounds = Account("Pounds", AssetKind.Currency, Gbp);
        var gold = Account("Gold", AssetKind.Metal);
        var wallet = Account("Wallet", AssetKind.Cash);
        var bank = Account("Bank", AssetKind.BankAccount);
        var funds = Account("Funds", AssetKind.Investment);
        var neverCounted = Account("Car", AssetKind.Car);
        var assets = ById(home, pounds, gold, wallet, bank, funds, neverCounted);
        var older = Snap(D(2026, 5, 1), [new(home.Id, 5_000_000, Try), new(wallet.Id, 100)]);
        var newer = Snap(D(2026, 6, 1), [new(pounds.Id, 1500), new(gold.Id, 40), new(bank.Id, 9000), new(funds.Id, 70000, Try)]);

        var columns = SnapshotTable.Columns([older, newer], assets, Lira).Where(c => c.Group == SnapshotColumnGroup.Accounts);

        Assert.Equal(["Bank", "Wallet", "Gold", "Pounds", "Funds", "Home"], columns.Select(c => assets[c.Account!.Value].Name));
    }

    [Fact]
    public void Line_columns_are_one_per_source_named_as_in_the_newest_snapshot()
    {
        var loan = Guid.NewGuid();
        var friend = Guid.NewGuid();
        var card = Guid.NewGuid();
        SnapshotDebtLine Line(DebtSide side, DebtSource source, Guid? id, string? name, decimal amount, Currency? currency = null) =>
            new(Guid.NewGuid(), side, source, id, name, new Money(amount, currency ?? Try));
        var older = Snap(D(2026, 5, 1), [],
            Line(DebtSide.Debt, DebtSource.Overdue, null, null, 300),
            Line(DebtSide.Debt, DebtSource.Loan, loan, "Old loan name", 50000),
            Line(DebtSide.Receivable, DebtSource.PersonalDebt, friend, "Friend", 2000));
        var newer = Snap(D(2026, 6, 1), [],
            Line(DebtSide.Debt, DebtSource.Card, card, "Card", 7000),
            Line(DebtSide.Debt, DebtSource.Loan, loan, "Home loan", 48000),
            Line(DebtSide.Debt, DebtSource.Overdue, null, null, 20, Eur));

        var columns = SnapshotTable.Columns([older, newer], ById(), Lira);

        var receivable = Assert.Single(columns, c => c.Group == SnapshotColumnGroup.Receivables);
        Assert.Equal("Friend", receivable.Line!.Name);
        var debts = columns.Where(c => c.Group == SnapshotColumnGroup.Debts).Select(c => c.Line!).ToArray();
        Assert.Equal([DebtSource.Loan, DebtSource.Card, DebtSource.Overdue, DebtSource.Overdue], debts.Select(l => l.Source));
        Assert.Equal("Home loan", debts[0].Name);
        // Overdue columns: newest snapshot's currencies first, then older ones.
        Assert.Equal([Eur, Try], debts[2..].Select(l => l.Amount.Currency));
        Assert.Null(SnapshotTable.DebtLine(older, columns.Single(c => c.Line?.Source == DebtSource.Card)));
        Assert.Equal(50000, SnapshotTable.DebtLine(older, columns.Single(c => c.Line?.Source == DebtSource.Loan))!.Amount.Amount);
    }

    [Fact]
    public void Currency_totals_add_money_accounts_per_unit_main_first_gold_last()
    {
        var wallet = Account("Wallet", AssetKind.Cash);
        var bank = Account("Bank", AssetKind.BankAccount);
        var pounds = Account("Pounds", AssetKind.Currency, Gbp);
        var euros = Account("Euros", AssetKind.Cash, Eur);
        var gold = Account("Gold", AssetKind.Metal);
        var funds = Account("Funds", AssetKind.Investment);
        var assets = ById(wallet, bank, pounds, euros, gold, funds);
        var snapshot = Snap(D(2026, 6, 1),
            [new(wallet.Id, 1000), new(bank.Id, 9000), new(pounds.Id, 1500), new(gold.Id, 40), new(funds.Id, 70000, Try)]);
        var other = Snap(D(2026, 5, 1), [new(euros.Id, 200)]);

        var columns = SnapshotTable.Columns([snapshot, other], assets, Lira).Where(c => c.Group == SnapshotColumnGroup.CurrencyTotals).ToArray();

        Assert.Equal([Lira, ValuationUnit.Of(Eur), ValuationUnit.Of(Gbp), GoldGram], columns.Select(c => c.Unit!.Value));
        // Funds are not a money account: 1,000 + 9,000 only.
        Assert.Equal(10000, SnapshotTable.CurrencyTotal(snapshot, columns[0], assets));
        Assert.Null(SnapshotTable.CurrencyTotal(snapshot, columns[1], assets));
        Assert.Equal(40, SnapshotTable.CurrencyTotal(snapshot, columns[3], assets));
    }

    [Fact]
    public void Groups_come_in_order_and_account_cells_are_found_by_account()
    {
        var wallet = Account("Wallet", AssetKind.Cash);
        var assets = ById(wallet);
        var counted = Snap(D(2026, 6, 1), [new(wallet.Id, 1000)], Receivable("Friend", 500), Debt("Loan", 900));
        var empty = Snap(D(2026, 5, 1), []);

        var columns = SnapshotTable.Columns([empty, counted], assets, Lira);

        Assert.Equal([SnapshotColumnGroup.Accounts, SnapshotColumnGroup.Receivables, SnapshotColumnGroup.Debts, SnapshotColumnGroup.CurrencyTotals],
            columns.Select(c => c.Group));
        Assert.Equal(1000, SnapshotTable.AccountLine(counted, columns[0])!.Amount);
        Assert.Null(SnapshotTable.AccountLine(empty, columns[0]));
    }
}
```

- [ ] **Step 2: Run the tests to see them fail**

Run: `dotnet test tests/HomeCoffer.Domain.Tests --filter FullyQualifiedName~Snapshots.SnapshotTableTests`
Expected: build error, `SnapshotTable` does not exist.

- [ ] **Step 3: Add `GroupRank` to `AssetKinds` in `Asset.cs`**

```csharp
    /// <summary>The order of the account groups: cash and bank, metals, currencies, investments, home and car, other.</summary>
    public static int GroupRank(this AssetKind kind) => kind switch
    {
        AssetKind.Cash or AssetKind.BankAccount => 0,
        AssetKind.Metal => 1,
        AssetKind.Currency => 2,
        AssetKind.Investment => 3,
        AssetKind.Home or AssetKind.Car => 4,
        _ => 5,
    };
```

- [ ] **Step 4: Write `SnapshotTable.cs`**

```csharp
using HomeCoffer.Domain.Assets;

namespace HomeCoffer.Domain.Snapshots;

public enum SnapshotColumnGroup
{
    Accounts,
    Receivables,
    Debts,
    CurrencyTotals,
}

/// <summary>
/// One column of the snapshot table: an account, a receivable or debt line (as in the newest snapshot that has it), or a
/// money unit's total. The Total assets · Total debt · Net worth columns are not listed: they come from <see cref="SnapshotValuation"/>.
/// </summary>
public sealed record SnapshotColumn(SnapshotColumnGroup Group, AssetId? Account = null, SnapshotDebtLine? Line = null, ValuationUnit? Unit = null);

/// <summary>The table's columns across every snapshot, and a snapshot's figure in a column.</summary>
public static class SnapshotTable
{
    public static IReadOnlyList<SnapshotColumn> Columns(IReadOnlyList<Snapshot> snapshots, IReadOnlyDictionary<AssetId, Asset> assets,
        ValuationUnit main)
    {
        ArgumentNullException.ThrowIfNull(snapshots);
        ArgumentNullException.ThrowIfNull(assets);
        var newestFirst = snapshots.OrderByDescending(s => s.Date).ToArray();

        var accounts = newestFirst.SelectMany(s => s.Accounts).Select(l => l.Account).Distinct()
            .Select(id => assets[id])
            .OrderBy(a => a.Kind.GroupRank())
            .ThenBy(a => a.Name, StringComparer.CurrentCulture)
            .Select(a => new SnapshotColumn(SnapshotColumnGroup.Accounts, Account: a.Id));

        // The newest snapshot's line names the column; within a source, first seen (newest first) comes first.
        var lines = newestFirst.SelectMany(s => s.Lines).DistinctBy(l => l.Key).ToArray();
        var receivables = lines.Where(l => l.Side == DebtSide.Receivable)
            .Select(l => new SnapshotColumn(SnapshotColumnGroup.Receivables, Line: l));
        var debts = lines.Where(l => l.Side == DebtSide.Debt)
            .OrderBy(l => l.Source)
            .Select(l => new SnapshotColumn(SnapshotColumnGroup.Debts, Line: l));

        var units = newestFirst.SelectMany(s => s.Accounts)
            .Where(l => SnapshotRules.SubtotalOf(assets[l.Account].Kind) == Subtotal.MoneyAssets)
            .Select(l => SnapshotRules.UnitOf(assets[l.Account], l))
            .Distinct()
            .OrderBy(u => u == main ? 0 : u.IsGoldGram ? 2 : 1)
            .ThenBy(u => u.Code, StringComparer.Ordinal)
            .Select(u => new SnapshotColumn(SnapshotColumnGroup.CurrencyTotals, Unit: u));

        return [.. accounts, .. receivables, .. debts, .. units];
    }

    public static SnapshotAccountLine? AccountLine(Snapshot snapshot, SnapshotColumn column)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(column);
        return snapshot.Accounts.FirstOrDefault(l => l.Account == column.Account);
    }

    public static SnapshotDebtLine? DebtLine(Snapshot snapshot, SnapshotColumn column)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(column);
        return column.Line is { } line ? snapshot.Lines.FirstOrDefault(l => l.Key == line.Key) : null;
    }

    /// <summary>The snapshot's money-account figures in the column's unit, added up; null when it has none in that unit.</summary>
    public static decimal? CurrencyTotal(Snapshot snapshot, SnapshotColumn column, IReadOnlyDictionary<AssetId, Asset> assets)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(column);
        ArgumentNullException.ThrowIfNull(assets);
        var figures = snapshot.Accounts
            .Where(l => SnapshotRules.SubtotalOf(assets[l.Account].Kind) == Subtotal.MoneyAssets
                        && SnapshotRules.UnitOf(assets[l.Account], l) == column.Unit)
            .Select(l => l.Amount)
            .ToArray();
        return figures.Length == 0 ? null : figures.Sum();
    }
}
```

Note: `Debts` ordered by `DebtSource` (Loan, Card, PersonalDebt, Overdue); `OrderBy` is stable, so within a source the
newest-first order of first appearance is kept.

- [ ] **Step 5: Use `GroupRank` in `AssetsViewModel.Refresh`**

Replace

```csharp
                     .OrderBy(g => g.Key == AssetKind.Cash ? -1 : (int)g.Key))
```

with

```csharp
                     .OrderBy(g => g.Key.GroupRank()))
```

and the comment above it with `// Groups in their rank order; home and car share a group; boxes keep the order added.`

- [ ] **Step 6: Run the tests**

Run: `dotnet test HomeCoffer.slnx`
Expected: all pass (the 4 new tests included).

- [ ] **Step 7: Commit**

```bash
git add src/HomeCoffer.Domain src/HomeCoffer.App/ViewModels/AssetsViewModel.cs tests/HomeCoffer.Domain.Tests/Snapshots/SnapshotTableTests.cs
git commit -m "Work out the snapshot table's columns across snapshots

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Task 2: Columns, cells, unit choice and the trimmed details in the view models

**Files:**
- Modify: `src/HomeCoffer.App/Formatting/SnapshotText.cs`
- Modify: `src/HomeCoffer.App/ViewModels/SnapshotRowViewModel.cs`
- Modify: `src/HomeCoffer.App/ViewModels/AssetsViewModel.cs`
- Modify: `src/HomeCoffer.App/Resources/Strings.resx`, `Strings.tr.resx`
- Test: `tests/HomeCoffer.App.Tests/SnapshotTableTests.cs`, `tests/HomeCoffer.App.Tests/UnitsEditorTests.cs`

**Interfaces:**
- Consumes: Task 1's `SnapshotTable`, `SnapshotColumn`, `SnapshotColumnGroup`.
- Produces (used by Task 3's XAML):
  - `AssetsViewModel.ColumnHeaders : ObservableCollection<string>` — groups 1–4 headers, then "Total assets", "Total debt", "Net worth".
  - `AssetsViewModel.UnitChoices : ObservableCollection<UnitChoice>`; `UnitChoice(ValuationUnit Unit, string Label)`.
  - `AssetsViewModel.ShownUnit : UnitChoice?` (observable, settable; changing it updates every row's `Cells`).
  - `SnapshotRowViewModel.Cells : IReadOnlyList<string>` (observable), `UnitTotalLines`, `CorrectedLines`, `RateLines`,
    `WarningLines : IReadOnlyList<string>`, `HasCorrected`, `HasWarnings : bool`; existing `DateText`, `OpenLabel`,
    `IsOpen`, `ConfirmingDelete` and the commands stay.
  - Removed: `AssetsViewModel.UnitHeaders`, `SnapshotRowViewModel.TotalLines`, `AccountLines`, `DebtLines`, `ReceivableLines`,
    record `SnapshotTotalLine`, `SnapshotText.Totals` (only if no caller remains — `SnapshotEditorViewModel` line ~509 uses it: keep it).

- [ ] **Step 1: Add the strings**

In `Strings.resx` after `Snapshots_Missing`:

```xml
  <data name="Snapshots_ShowTotalsIn" xml:space="preserve"><value>Show totals in</value></data>
  <data name="Snapshots_UnitTotal" xml:space="preserve"><value>{0} total</value></data>
  <data name="Snapshots_OverdueColumn" xml:space="preserve"><value>{0} ({1})</value></data>
  <data name="Snapshot_UnitTotals" xml:space="preserve"><value>Total assets {0} · Total debt {1} · Net worth {2}</value></data>
  <data name="Snapshot_CorrectedLines" xml:space="preserve"><value>Corrected by hand</value></data>
```

In `Strings.tr.resx` at the same place:

```xml
  <data name="Snapshots_ShowTotalsIn" xml:space="preserve"><value>Toplamları göster</value></data>
  <data name="Snapshots_UnitTotal" xml:space="preserve"><value>{0} toplamı</value></data>
  <data name="Snapshots_OverdueColumn" xml:space="preserve"><value>{0} ({1})</value></data>
  <data name="Snapshot_UnitTotals" xml:space="preserve"><value>Toplam varlık {0} · Toplam borç {1} · Net varlık {2}</value></data>
  <data name="Snapshot_CorrectedLines" xml:space="preserve"><value>Elle düzeltilenler</value></data>
```

Remove `Snapshot_Accounts` from both files (its only use, the opened row, goes away in Task 3; keep `Snapshot_Debts` and
`Subtotal_*`, which the snapshot dialog uses). If the build in Step 8 still finds a use of `Snapshot_Accounts`, put it back.

- [ ] **Step 2: Rewrite the App table tests (failing)**

Replace the first three tests and the opening test in `tests/HomeCoffer.App.Tests/SnapshotTableTests.cs` with these
(keep `Deleting_asks_first_then_removes_the_row` as it is; drop the now unused `Values` helper):

```csharp
    private static readonly string[] TotalHeaders = [Strings.Snapshot_TotalAssets, Strings.Snapshot_TotalDebt, Strings.Snapshot_NetWorth];

    [Fact]
    public void Without_snapshots_the_table_says_so()
    {
        var screen = new AssetsViewModel(Store, Time);

        Assert.True(screen.HasNoSnapshots);
        Assert.Empty(screen.SnapshotRows);
        Assert.Equal(TotalHeaders, screen.ColumnHeaders);
        Assert.Equal(["TRY", "USD", Strings.Unit_GoldGrams], screen.UnitChoices.Select(c => c.Label));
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
            DisplayText.Format(Strings.Snapshots_UnitTotal, Strings.Unit_GoldGrams), .. TotalHeaders], screen.ColumnHeaders);
        var cells = screen.SnapshotRows[0].Cells;
        Assert.Equal(AssetText.Quantity(gold, 22), cells[0]);
        Assert.Equal(SnapshotText.Amount(6000, TryUnit), cells[1]);
        Assert.Equal(SnapshotText.Amount(20000, TryUnit) + " ✎", cells[2]);
        Assert.Equal(SnapshotText.Amount(22, ValuationUnit.GoldGram), cells[4]);
        // 22 g × 3,000 + 6,000 = 72,000 TRY of assets; 20,300 TRY of debt.
        Assert.Equal([SnapshotText.Amount(72000, TryUnit), SnapshotText.Amount(20300, TryUnit), SnapshotText.Amount(51700, TryUnit)], cells[5..]);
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
        Assert.Equal(DisplayText.Format(Strings.Snapshot_UnitTotals, Strings.Snapshots_Missing, Strings.Snapshots_Missing, Strings.Snapshots_Missing),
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
        Assert.Equal(DisplayText.Format(Strings.Snapshot_UnitTotals, SnapshotText.Amount(76000, TryUnit), SnapshotText.Amount(20000, TryUnit),
            SnapshotText.Amount(56000, TryUnit)), row.UnitTotalLines[0]);
        Assert.Equal(DisplayText.Format(Strings.Snapshot_UnitTotals, SnapshotText.Amount(1900, ValuationUnit.Usd), SnapshotText.Amount(500, ValuationUnit.Usd),
            SnapshotText.Amount(1400, ValuationUnit.Usd)), row.UnitTotalLines[1]);
        Assert.Equal(3, row.UnitTotalLines.Count);
        Assert.True(row.HasCorrected);
        Assert.Equal(DisplayText.Format(Strings.Snapshot_Line, "Home loan", SnapshotText.Amount(20000, TryUnit)), Assert.Single(row.CorrectedLines));
        Assert.Equal([SnapshotText.Rate(ValuationUnit.Usd, TryUnit, Rates()), SnapshotText.Rate(ValuationUnit.GoldGram, TryUnit, Rates())], row.RateLines);
        Assert.True(row.HasWarnings);
        Assert.Equal(DisplayText.Format(Strings.Snapshot_Warning, "Gold", AssetText.Quantity(gold, 20), AssetText.Quantity(gold, 22)),
            Assert.Single(row.WarningLines));
    }
```

In `UnitsEditorTests.cs` replace

```csharp
        Assert.Equal(["TRY", Strings.Unit_GoldGrams, "EUR"], _screen.UnitHeaders);
```

with

```csharp
        Assert.Equal(["TRY", Strings.Unit_GoldGrams, "EUR"], _screen.UnitChoices.Select(c => c.Label));
```

- [ ] **Step 3: Run the App tests to see them fail**

Run: `dotnet test tests/HomeCoffer.App.Tests --filter "FullyQualifiedName~SnapshotTableTests|FullyQualifiedName~UnitsEditorTests"`
Expected: build errors for `ColumnHeaders`, `UnitChoices`, `ShownUnit`, `UnitTotalLines`, `CorrectedLines`, `HasCorrected`.

- [ ] **Step 4: Add header and cell texts to `SnapshotText`**

```csharp
    /// <summary>The account's name, the line's name ("Overdue payments (TRY)" for overdue lines) or "TRY total".</summary>
    public static string Header(SnapshotColumn column, IReadOnlyDictionary<AssetId, Asset> assets)
    {
        ArgumentNullException.ThrowIfNull(column);
        ArgumentNullException.ThrowIfNull(assets);
        return column switch
        {
            { Account: { } account } => assets[account].Name,
            { Line: { Source: DebtSource.Overdue } line } => DisplayText.Format(Strings.Snapshots_OverdueColumn, Strings.Snapshot_Overdue,
                line.Amount.Currency.Code),
            { Line: { } line } => LineName(line),
            _ => DisplayText.Format(Strings.Snapshots_UnitTotal, Unit(column.Unit!.Value)),
        };
    }

    /// <summary>The snapshot's figure in the column in its own unit, "✎" after a corrected line; "—" when it has none.</summary>
    public static string Cell(Snapshot snapshot, SnapshotColumn column, IReadOnlyDictionary<AssetId, Asset> assets)
    {
        ArgumentNullException.ThrowIfNull(column);
        ArgumentNullException.ThrowIfNull(assets);
        switch (column.Group)
        {
            case SnapshotColumnGroup.Accounts:
                return SnapshotTable.AccountLine(snapshot, column) is { } account
                    ? Figure(assets[account.Account], account)
                    : Strings.Snapshots_Missing;
            case SnapshotColumnGroup.CurrencyTotals:
                return SnapshotTable.CurrencyTotal(snapshot, column, assets) is { } total
                    ? Amount(total, column.Unit!.Value)
                    : Strings.Snapshots_Missing;
            default:
                if (SnapshotTable.DebtLine(snapshot, column) is not { } line)
                {
                    return Strings.Snapshots_Missing;
                }

                var text = Amount(line.Amount.Amount, ValuationUnit.Of(line.Amount.Currency));
                return line.Corrected ? text + " ✎" : text;
        }
    }
```

- [ ] **Step 5: Rewrite `SnapshotRowViewModel`**

```csharp
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Snapshots;

namespace HomeCoffer.App.ViewModels;

/// <summary>One snapshot in the table: a cell per column; opened, what the table does not show.</summary>
public sealed partial class SnapshotRowViewModel : ObservableObject
{
    private readonly AssetsViewModel _screen;
    private readonly Snapshot _snapshot;
    private readonly IReadOnlyList<SnapshotColumn> _columns;
    private readonly IReadOnlyDictionary<AssetId, Asset> _assets;

    public SnapshotRowViewModel(Snapshot snapshot, IReadOnlyList<SnapshotColumn> columns, IReadOnlyList<ValuationUnit> units, ValuationUnit main,
        ValuationUnit shown, IReadOnlyDictionary<AssetId, AssetState> states, AssetsViewModel screen)
    {
        ArgumentNullException.ThrowIfNull(units);
        ArgumentNullException.ThrowIfNull(states);
        _snapshot = snapshot ?? throw new ArgumentNullException(nameof(snapshot));
        _columns = columns ?? throw new ArgumentNullException(nameof(columns));
        _screen = screen ?? throw new ArgumentNullException(nameof(screen));
        _assets = states.ToDictionary(p => p.Key, p => p.Value.Asset);
        Id = snapshot.Id;
        DateText = DisplayText.Date(snapshot.Date);
        OpenLabel = DisplayText.Format(Strings.Snapshot_OpenLabel, DateText);
        UnitTotalLines = units.Select(u => SnapshotValuation.In(snapshot, u, _assets))
            .Select(t => DisplayText.Format(Strings.Snapshot_UnitTotals, Total(t, x => x.TotalAssets), Total(t, x => x.TotalDebt), Total(t, x => x.NetWorth)))
            .ToArray();
        CorrectedLines = snapshot.Lines.Where(l => l.Corrected)
            .Select(l => DisplayText.Format(Strings.Snapshot_Line, SnapshotText.LineName(l), SnapshotText.Amount(l.Amount.Amount, ValuationUnit.Of(l.Amount.Currency))))
            .ToArray();
        RateLines = snapshot.Rates.UsdPerUnit.Keys.Append(ValuationUnit.Usd)
            .Where(u => u != main && (u != ValuationUnit.Usd || snapshot.Rates.Has(main)))
            .OrderBy(u => u.Code, StringComparer.Ordinal)
            .Select(u => SnapshotText.Rate(u, main, snapshot.Rates))
            .ToArray();
        WarningLines = SnapshotRules.Warnings(snapshot.Date, snapshot.Accounts, states)
            .Select(w => DisplayText.Format(Strings.Snapshot_Warning, _assets[w.Account].Name,
                AssetText.Quantity(_assets[w.Account], w.Held), AssetText.Quantity(_assets[w.Account], w.Counted)))
            .ToArray();
        ShowTotalsIn(shown);
    }

    public SnapshotId Id { get; }

    public string DateText { get; }

    public string OpenLabel { get; }

    /// <summary>A text per column of <see cref="AssetsViewModel.ColumnHeaders"/>: accounts, lines, money totals, then the three totals.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<string> Cells { get; private set; } = [];

    /// <summary>"Total assets … · Total debt … · Net worth …", one per valuation unit.</summary>
    public IReadOnlyList<string> UnitTotalLines { get; }

    public IReadOnlyList<string> CorrectedLines { get; }

    public bool HasCorrected => CorrectedLines.Count > 0;

    public IReadOnlyList<string> RateLines { get; }

    public IReadOnlyList<string> WarningLines { get; }

    public bool HasWarnings => WarningLines.Count > 0;

    [ObservableProperty]
    public partial bool IsOpen { get; private set; }

    [ObservableProperty]
    public partial bool ConfirmingDelete { get; private set; }

    /// <summary>Recomputes the last three cells in <paramref name="unit"/>; the other cells do not depend on it.</summary>
    internal void ShowTotalsIn(ValuationUnit unit)
    {
        var totals = SnapshotValuation.In(_snapshot, unit, _assets);
        Cells = [.. _columns.Select(c => SnapshotText.Cell(_snapshot, c, _assets)),
            Total(totals, t => t.TotalAssets), Total(totals, t => t.TotalDebt), Total(totals, t => t.NetWorth)];
    }

    [RelayCommand]
    private void Toggle() => IsOpen = !IsOpen;

    [RelayCommand]
    private void Delete() => ConfirmingDelete = true;

    [RelayCommand]
    private void CancelDelete() => ConfirmingDelete = false;

    [RelayCommand]
    private void Edit() => _screen.EditSnapshot(Id);

    [RelayCommand]
    private void ConfirmDelete() => _screen.DeleteSnapshot(Id);

    private static string Total(SnapshotTotals? totals, Func<SnapshotTotals, decimal> figure) =>
        totals is null ? Strings.Snapshots_Missing : SnapshotText.Amount(figure(totals), totals.Unit);
}
```

- [ ] **Step 6: Update `AssetsViewModel`**

Add next to the other option records (top of `AssetsViewModel.cs`, before the class):

```csharp
/// <summary>A valuation unit in the "Show totals in" choice.</summary>
public sealed record UnitChoice(ValuationUnit Unit, string Label)
{
    public override string ToString() => Label;
}
```

Replace the `Units` / `UnitHeaders` members with:

```csharp
    /// <summary>The valuation units, main currency first.</summary>
    public IReadOnlyList<ValuationUnit> Units { get; private set; } = [];

    /// <summary>The table's headers after the Date column: accounts, lines, money totals, then the three totals.</summary>
    public ObservableCollection<string> ColumnHeaders { get; } = [];

    /// <summary>The "Show totals in" choices: the valuation units, main currency first.</summary>
    public ObservableCollection<UnitChoice> UnitChoices { get; } = [];

    /// <summary>The unit of the table's three total columns; not saved.</summary>
    [ObservableProperty]
    public partial UnitChoice? ShownUnit { get; set; }

    partial void OnShownUnitChanged(UnitChoice? value)
    {
        if (value is null)
        {
            return;
        }

        foreach (var row in SnapshotRows)
        {
            row.ShowTotalsIn(value.Unit);
        }
    }
```

Replace the end of `Refresh()` (from `var main = UnitSettings.Main(_store);` to the end) with:

```csharp
        var main = UnitSettings.Main(_store);
        MainUnit = ValuationUnit.Of(main);
        var units = UnitSettings.Units(_store, main);
        Units = [.. units.Where(u => u == MainUnit), .. units.Where(u => u != MainUnit)];

        var byId = states.ToDictionary(s => s.Asset.Id);
        var assets = states.ToDictionary(s => s.Asset.Id, s => s.Asset);
        var columns = SnapshotTable.Columns(Snapshots, assets, MainUnit);
        ColumnHeaders.Clear();
        foreach (var header in columns.Select(c => SnapshotText.Header(c, assets))
                     .Concat([Strings.Snapshot_TotalAssets, Strings.Snapshot_TotalDebt, Strings.Snapshot_NetWorth]))
        {
            ColumnHeaders.Add(header);
        }

        // Rows are rebuilt before the choice is reset, so OnShownUnitChanged only touches the new rows.
        var shown = Units.Contains(ShownUnit?.Unit ?? MainUnit) ? ShownUnit?.Unit ?? MainUnit : MainUnit;
        SnapshotRows.Clear();
        foreach (var snapshot in Snapshots.OrderByDescending(s => s.Date))
        {
            SnapshotRows.Add(new SnapshotRowViewModel(snapshot, columns, Units, MainUnit, shown, byId, this));
        }

        UnitChoices.Clear();
        foreach (var unit in Units)
        {
            UnitChoices.Add(new UnitChoice(unit, SnapshotText.Unit(unit)));
        }

        ShownUnit = UnitChoices.FirstOrDefault(c => c.Unit == shown);
        HasNoSnapshots = Snapshots.Count == 0;
    }
```

Note: `UnitChoices.Clear()` makes a bound `ComboBox` set `ShownUnit` to null; `OnShownUnitChanged` ignores null and the
last line sets it again.

- [ ] **Step 7: Run the tests**

Run: `dotnet test HomeCoffer.slnx`
Expected: all pass. (The XAML still binds `UnitHeaders`, `TotalLines` etc.; compiled bindings fail the build — if so, do
the minimal XAML part of Task 3 Step 1 now: replace `UnitHeaders` with `ColumnHeaders` and delete the `TotalLines`,
`AccountLines`, `DebtLines`, `ReceivableLines` blocks of the opened row, so the build passes. Task 3 does the rest.)

- [ ] **Step 8: Release build without warnings**

Run: `dotnet build HomeCoffer.slnx -c Release 2>&1 | tail -3`
Expected: `0 Warning(s)`, `0 Error(s)`.

- [ ] **Step 9: Commit**

```bash
git add src/HomeCoffer.App tests/HomeCoffer.App.Tests
git commit -m "Show a cell per account and line, money totals and totals in a chosen unit

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Task 3: The table in the view, the spec and the full check

**Files:**
- Modify: `src/HomeCoffer.App/Views/AssetsView.axaml` (the snapshots `Border` around lines 114–175)
- Modify: `src/HomeCoffer.App/Views/AssetsView.axaml.cs`
- Modify: `docs/superpowers/specs/2026-12-04-asset-snapshots-design.md` ("Decisions made while planning")

**Interfaces:**
- Consumes: Task 2's `ColumnHeaders`, `UnitChoices`, `ShownUnit`, and the row's `Cells`, `UnitTotalLines`, `CorrectedLines`,
  `HasCorrected`, `RateLines`, `WarningLines`, `HasWarnings`.

Layout: every cell (header or row) is 150 wide, right aligned, trimmed with a tooltip, so columns line up across rows. The
Date column (140 wide) sits outside the scrolling strip. Each strip is a `ScrollViewer` with class `tableStrip`; the header
strip shows the horizontal scroll bar, the row strips hide theirs; code-behind copies any strip's horizontal offset to all
the others. The opened details sit under the row, full width, not scrolled.

- [ ] **Step 1: Replace the snapshots `Border` content**

Replace the `<Border … IsVisible="{Binding !HasNoSnapshots}">` element and everything inside it with:

```xml
          <Border Background="White" BorderBrush="#E5E7EB" BorderThickness="1" CornerRadius="10" Padding="12" IsVisible="{Binding !HasNoSnapshots}">
            <StackPanel Spacing="4">
              <StackPanel Orientation="Horizontal" Spacing="8" Margin="0,0,0,6">
                <TextBlock Text="{x:Static res:Strings.Snapshots_ShowTotalsIn}" VerticalAlignment="Center" Classes="fieldLabel" />
                <ComboBox ItemsSource="{Binding UnitChoices}" SelectedItem="{Binding ShownUnit}" MinWidth="120"
                          AutomationProperties.Name="{x:Static res:Strings.Snapshots_ShowTotalsIn}" />
              </StackPanel>
              <Grid ColumnDefinitions="140,*">
                <TextBlock Text="{x:Static res:Strings.Snapshots_Date}" Classes="fieldLabel" VerticalAlignment="Top" />
                <ScrollViewer Grid.Column="1" Classes="tableStrip" HorizontalScrollBarVisibility="Auto" VerticalScrollBarVisibility="Disabled"
                              ScrollChanged="OnStripScrolled" AttachedToVisualTree="OnStripAttached">
                  <ItemsControl ItemsSource="{Binding ColumnHeaders}" Margin="0,0,0,6">
                    <ItemsControl.ItemsPanel><ItemsPanelTemplate><StackPanel Orientation="Horizontal" /></ItemsPanelTemplate></ItemsControl.ItemsPanel>
                    <ItemsControl.ItemTemplate>
                      <DataTemplate x:DataType="x:String">
                        <TextBlock Text="{Binding}" Width="150" Padding="8,0,0,0" TextAlignment="Right" TextTrimming="CharacterEllipsis"
                                   Classes="fieldLabel" ToolTip.Tip="{Binding}" />
                      </DataTemplate>
                    </ItemsControl.ItemTemplate>
                  </ItemsControl>
                </ScrollViewer>
              </Grid>
              <ItemsControl ItemsSource="{Binding SnapshotRows}">
                <ItemsControl.ItemTemplate>
                  <DataTemplate x:DataType="vm:SnapshotRowViewModel">
                    <StackPanel>
                      <Grid ColumnDefinitions="140,*">
                        <Button Command="{Binding ToggleCommand}" Background="Transparent" Padding="0,6" HorizontalAlignment="Stretch"
                                HorizontalContentAlignment="Left" AutomationProperties.Name="{Binding OpenLabel}">
                          <TextBlock Text="{Binding DateText}" FontWeight="SemiBold" />
                        </Button>
                        <ScrollViewer Grid.Column="1" Classes="tableStrip" HorizontalScrollBarVisibility="Hidden" VerticalScrollBarVisibility="Disabled"
                                      ScrollChanged="OnStripScrolled" AttachedToVisualTree="OnStripAttached">
                          <ItemsControl ItemsSource="{Binding Cells}" VerticalAlignment="Center">
                            <ItemsControl.ItemsPanel><ItemsPanelTemplate><StackPanel Orientation="Horizontal" /></ItemsPanelTemplate></ItemsControl.ItemsPanel>
                            <ItemsControl.ItemTemplate>
                              <DataTemplate x:DataType="x:String">
                                <TextBlock Text="{Binding}" Width="150" Padding="8,0,0,0" TextAlignment="Right" TextTrimming="CharacterEllipsis"
                                           ToolTip.Tip="{Binding}" />
                              </DataTemplate>
                            </ItemsControl.ItemTemplate>
                          </ItemsControl>
                        </ScrollViewer>
                      </Grid>
                      <Border IsVisible="{Binding IsOpen}" Background="#F9FAFB" CornerRadius="8" Padding="12" Margin="0,0,0,8">
                        <StackPanel Spacing="6">
                          <ItemsControl ItemsSource="{Binding UnitTotalLines}" ItemTemplate="{StaticResource TextLine}" />
                          <TextBlock Classes="fieldLabel" Text="{x:Static res:Strings.Snapshot_Rates}" />
                          <ItemsControl ItemsSource="{Binding RateLines}" ItemTemplate="{StaticResource TextLine}" />
                          <TextBlock Classes="fieldLabel" Text="{x:Static res:Strings.Snapshot_CorrectedLines}" IsVisible="{Binding HasCorrected}" />
                          <ItemsControl ItemsSource="{Binding CorrectedLines}" ItemTemplate="{StaticResource TextLine}" IsVisible="{Binding HasCorrected}" />
                          <TextBlock Classes="fieldLabel" Text="{x:Static res:Strings.Snapshot_Warnings}" IsVisible="{Binding HasWarnings}" />
                          <ItemsControl ItemsSource="{Binding WarningLines}" ItemTemplate="{StaticResource TextLine}" IsVisible="{Binding HasWarnings}" />
                          <StackPanel Orientation="Horizontal" Spacing="8">
                            <Button Content="{x:Static res:Strings.Card_Edit}" Command="{Binding EditCommand}" />
                            <Button Content="{x:Static res:Strings.Snapshot_Delete}" Command="{Binding DeleteCommand}" IsVisible="{Binding !ConfirmingDelete}"
                                    Foreground="#B91C1C" Background="Transparent" BorderBrush="#FCA5A5" BorderThickness="1" />
                            <StackPanel Orientation="Horizontal" Spacing="8" IsVisible="{Binding ConfirmingDelete}">
                              <TextBlock Text="{x:Static res:Strings.Snapshot_DeleteConfirm}" VerticalAlignment="Center" FontSize="13" />
                              <Button Content="{x:Static res:Strings.Editor_DeleteConfirmButton}" Command="{Binding ConfirmDeleteCommand}" Background="#B91C1C" Foreground="White" />
                              <Button Content="{x:Static res:Strings.Editor_Keep}" Command="{Binding CancelDeleteCommand}" />
                            </StackPanel>
                          </StackPanel>
                        </StackPanel>
                      </Border>
                    </StackPanel>
                  </DataTemplate>
                </ItemsControl.ItemTemplate>
              </ItemsControl>
            </StackPanel>
          </Border>
```

The page's outer `StackPanel` has `MaxWidth="1100"`; leave it, so the strips scroll inside it.

- [ ] **Step 2: Keep the strips in step in `AssetsView.axaml.cs`**

Add to the class (with `using Avalonia;` and `using Avalonia.VisualTree;` at the top):

```csharp
    private double _stripOffset;
    private bool _syncing;

    /// <summary>A table strip scrolled sideways: move every other strip to the same offset.</summary>
    private void OnStripScrolled(object? sender, ScrollChangedEventArgs e)
    {
        if (_syncing || sender is not ScrollViewer source || source.Offset.X == _stripOffset)
        {
            return;
        }

        _syncing = true;
        try
        {
            _stripOffset = source.Offset.X;
            foreach (var strip in this.GetVisualDescendants().OfType<ScrollViewer>().Where(s => s.Classes.Contains("tableStrip") && s != source))
            {
                strip.Offset = new Vector(_stripOffset, strip.Offset.Y);
            }
        }
        finally
        {
            _syncing = false;
        }
    }

    /// <summary>A strip created after scrolling (a refresh, a new snapshot) starts at the current offset.</summary>
    private void OnStripAttached(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (sender is ScrollViewer strip)
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(() => strip.Offset = new Vector(_stripOffset, strip.Offset.Y),
                Avalonia.Threading.DispatcherPriority.Loaded);
        }
    }
```

- [ ] **Step 3: Build and run all tests**

Run: `dotnet build HomeCoffer.slnx -c Release 2>&1 | tail -3 && dotnet test HomeCoffer.slnx 2>&1 | tail -5`
Expected: 0 warnings, 0 errors; every test passes.

- [ ] **Step 4: Record the planning decisions in the spec**

Append to "Decisions made while planning" in `docs/superpowers/specs/2026-12-04-asset-snapshots-design.md`:

```markdown
- Snapshot table (2026-12-05): account columns follow the screen's group order (cash and bank, metals, currencies,
  investments, home and car, other). Within a debt source, and among receivables, columns come in order of first
  appearance, newest snapshot first. Per-currency total columns: main currency first, then currencies by code, grams of
  gold last. Overdue columns are headed "Overdue payments (TRY)". Cells are 150 wide with the full text as a tooltip.
  In the opened row the per-unit totals read "Total assets … · Total debt … · Net worth …", one line per unit, the main
  currency first; corrected lines are listed under "Corrected by hand". The "Show totals in" choice survives a refresh
  while the unit is still a valuation unit, else it goes back to the main currency.
```

- [ ] **Step 5: Run the app and look**

Run: `dotnet run --project src/HomeCoffer.App`
Check (database backed up first, as for the whole branch): Ctrl+3; the table shows a column per counted account, the
receivable and debt lines, "TRY total" etc., then Total assets · Total debt · Net worth; with many columns it scrolls
sideways by the header's scroll bar and by Shift+wheel on any row, the Date column stays and all rows move together;
"Show totals in" changes only the last three columns and keeps opened rows open; opening a row shows the per-unit totals,
rates, corrected lines and warnings, Edit and Delete.

- [ ] **Step 6: Commit**

```bash
git add src/HomeCoffer.App/Views docs/superpowers/specs/2026-12-04-asset-snapshots-design.md
git commit -m "Lay the snapshot table out with a fixed Date column and cells that scroll sideways

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

## Manual check (for the PR description)

Replace item 7 of the branch's checklist with:

7. Save: a row appears with a column per counted account, receivable and debt line in its own unit ("✎" on a corrected
   line), a total per money unit, then Total assets · Total debt · Net worth. Switch "Show totals in": only the last three
   columns change. Scroll sideways: the Date column stays. Open the row (click or Enter): per-unit totals, rates,
   corrected lines, warnings; Edit and Delete work (Delete asks first).
