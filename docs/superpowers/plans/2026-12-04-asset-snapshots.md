# Asset Snapshots (Net Worth History) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Let the household record dated snapshots of what it owns and owes — account figures typed by hand, debts and receivables computed from the Debts data and correctable, exchange rates typed by hand — and see net worth per snapshot in chosen valuation units, on the Assets tab renamed "Net worth history".

**Architecture:** Cash and bank accounts join the existing asset accounts as two new `AssetKind`s with a close date. A new `HomeCoffer.Domain.Snapshots` namespace holds valuation units, USD-based rate tables, the snapshot model, eligibility and unit rules, the valuation, the computed debt lines and the prefill. The store gets schema version 6 (a `close_date` column and four snapshot tables), unit settings, close / reopen, snapshot CRUD and the rules that keep saved snapshots valid. The App adds a snapshots table with details, a snapshot dialog, a units dialog, a close dialog, cash and bank boxes and demo snapshots.

**Tech Stack:** .NET 10, C#, Avalonia 11 with compiled bindings, CommunityToolkit.Mvvm 8.4 (partial `[ObservableProperty]` properties, `[RelayCommand]`), Microsoft.Data.Sqlite with hand-written SQL, xunit v3 on Microsoft.Testing.Platform.

**Spec:** `docs/superpowers/specs/2026-12-04-asset-snapshots-design.md`

## Global Constraints

- Everything in the repository is in English (code, comments, commit messages, docs). Turkish appears only as values in `Strings.tr.resx` and in `DemoData`'s `N("…", "…")` Turkish arguments.
- Amounts, quantities and rates are `decimal`; amounts are `Money`. All are stored as invariant-culture text (`Codec.Amount`).
- `TreatWarningsAsErrors` is on (analyzers and compiled XAML bindings): fix every warning properly, never suppress. Never call parameterless `First()`, `Last()`, `FirstOrDefault()`, `LastOrDefault()` or `Count()` on a list or array (CA1826): use indexing / `Count`.
- Never edit a released migration script (1–5); add script 6.
- Every store write is one transaction with exactly one `change_log` row, through the existing `Write(kind, payload, apply)`.
- New change-log kinds: `SnapshotAdded`, `SnapshotChanged`, `SnapshotDeleted`, `AssetClosed`, `AssetReopened`; unit settings use the existing `SettingsChanged`.
- Every new UI string goes into both `src/HomeCoffer.App/Resources/Strings.resx` and `Strings.tr.resx` (append before `</root>`, same one-line format as the existing entries). There is no `Strings.Designer.cs` to edit; it is generated at build.
- Typed numbers go through `InputNumber.ParseDecimal`, and invalid-number messages through `InputNumber.ErrorFor(text, fallback)`.
- No real person, bank or brand names. Demo accounts are "Wallet" / "Cüzdan" and "Bank account" / "Banka hesabı"; rates are fictional.
- Never run the desktop app and never open, copy or migrate the user's real database (`~/.local/share/HomeCoffer/homecoffer.db`). Tests use in-memory or temp-folder databases only.
- Commits use the repository's configured identity (do not change git config) and end with the attribution line from your session's reminder (default: `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`).
- Run one test project with `dotnet test --project tests/<Project>`; run everything with `dotnet build HomeCoffer.slnx && dotnet test --solution HomeCoffer.slnx`.

## Agreed deviations from the spec (Task 13 writes them into the spec)

- Snapshot rules live in `SnapshotChecks` (used by the dialog and the store); there is no separate `SnapshotDraft`: the dialog parses its fields itself, then runs `SnapshotChecks`.
- The store requires a rate for every unit the snapshot's figures use; the dialog also asks for the valuation units and the main currency. An older snapshot without a rate for a unit added later shows "—" in that column.
- A card's line is its latest statement of a month up to the snapshot's month, minus the payments of that month dated on or before the snapshot (a later statement already includes an unpaid earlier one), not the sum of every statement.
- The overdue-payments lines cover the expense item cells of the snapshot date's budget year.
- A personal debt or receivable counts from its start month (it has no start date).
- Lines whose computed amount is 0 are left out.
- The main currency and the valuation units are saved the first time a snapshot or the Units dialog is saved; until then they are computed (opening a screen writes nothing).
- A cash or bank account's close date must be after the latest snapshot that counts it (a snapshot dated on the close day no longer counts it).
- The balances of open cash and bank accounts (latest snapshot) join the per-currency total at the top of the screen.
- A trade-based account's kind and held currency also lock once a snapshot counts it.
- Rates shown in the main currency are rounded to 8 decimals.
- The Close dialog returns to the screen, also when opened from the account dialog.
- Existing tests asserting schema version 5 now assert 6; the demo test expecting one asset account now expects one metal account.

## File Structure

| File | Responsibility |
|---|---|
| `src/HomeCoffer.Domain/Assets/Asset.cs` (modify) | `AssetKind.Cash`, `AssetKind.BankAccount`, `AssetKinds.IsBalance / IsValued / HoldsCurrency`, `Asset.CloseDate` |
| `src/HomeCoffer.Domain/Assets/AssetLedger.cs` (modify) | New problems, balance accounts in `Position` / `Problem`, `Totals` with balances |
| `src/HomeCoffer.Domain/Assets/AssetDrafts.cs` (modify) | Cash and bank drafts |
| `src/HomeCoffer.Domain/Debts/DebtPlan.cs` (modify) | `DebtState.Increases` |
| `src/HomeCoffer.Domain/Snapshots/ValuationUnit.cs` (new) | `ValuationUnit` |
| `src/HomeCoffer.Domain/Snapshots/RateTable.cs` (new) | USD-based rates, conversion, shown ↔ stored |
| `src/HomeCoffer.Domain/Snapshots/Snapshot.cs` (new) | `SnapshotId`, `SnapshotAccountLine`, `DebtSide`, `DebtSource`, `SnapshotDebtLine`, `Snapshot` |
| `src/HomeCoffer.Domain/Snapshots/SnapshotRules.cs` (new) | Subtotals, units, eligibility, quantity on a date, required units, snapshot figures as values and balances, quantity warnings |
| `src/HomeCoffer.Domain/Snapshots/SnapshotValuation.cs` (new) | `SnapshotTotals`, `SnapshotValuation.In` |
| `src/HomeCoffer.Domain/Snapshots/SnapshotDebts.cs` (new) | `SnapshotSources`, computed debt and receivable lines, merge |
| `src/HomeCoffer.Domain/Snapshots/SnapshotPrefill.cs` (new) | Prefilled figures and rates |
| `src/HomeCoffer.Domain/Snapshots/SnapshotChecks.cs` (new) | `SnapshotProblem`, `SnapshotChecks.Problem`, `SnapshotRefusedException` |
| `src/HomeCoffer.Data/Migrations.cs` (modify) | Script 6 |
| `src/HomeCoffer.Data/BudgetStore.cs` (modify) | Period settings read only their keys, string settings, unit settings, `IsEmpty` |
| `src/HomeCoffer.Data/BudgetStore.Assets.cs` (modify) | `close_date`, close / reopen, counted rules |
| `src/HomeCoffer.Data/BudgetStore.Snapshots.cs` (new) | Snapshot reads and writes |
| `src/HomeCoffer.App/Formatting/AssetText.cs` (modify) | Cash and bank labels |
| `src/HomeCoffer.App/Formatting/SnapshotText.cs` (new) | Units, unit amounts, rates, figures, debt lines |
| `src/HomeCoffer.App/ViewModels/UnitSettings.cs` (new) | Main currency and valuation units with defaults |
| `src/HomeCoffer.App/ViewModels/SnapshotData.cs` (new) | Loads `SnapshotSources` from the store |
| `src/HomeCoffer.App/ViewModels/AssetsViewModel.cs` (modify) | Cash and bank boxes, merged values, totals, snapshots table, dialogs |
| `src/HomeCoffer.App/ViewModels/AssetBoxViewModel.cs` (modify) | Balance boxes, close, closed cash rows |
| `src/HomeCoffer.App/ViewModels/CloseAssetViewModel.cs` (new) | The close dialog |
| `src/HomeCoffer.App/ViewModels/AssetEditorViewModel.cs` (modify) | New kinds, counted locks, close / reopen, messages |
| `src/HomeCoffer.App/ViewModels/SnapshotRowViewModel.cs` (new) | Table rows and their details |
| `src/HomeCoffer.App/ViewModels/SnapshotEditorViewModel.cs` (new) | The snapshot dialog and its field view models |
| `src/HomeCoffer.App/ViewModels/UnitsEditorViewModel.cs` (new) | The units dialog |
| `src/HomeCoffer.App/Views/AssetsView.axaml` (modify) | Snapshots section, balance boxes, new dialogs |
| `src/HomeCoffer.App/Demo/DemoData.cs` (modify) | Wallet, bank account, two snapshots, unit settings |
| `src/HomeCoffer.App/Resources/Strings.resx`, `Strings.tr.resx` (modify) | New and renamed strings |
| `tests/HomeCoffer.Domain.Tests/Assets/BalanceAccountTests.cs`, `AssetFixture.cs` | Cash and bank accounts |
| `tests/HomeCoffer.Domain.Tests/Snapshots/*` (new) | Units, rates, rules, valuation, debts, prefill, checks |
| `tests/HomeCoffer.Data.Tests/SnapshotStorageTests.cs`, `UnitSettingsStorageTests.cs` (new), `MigrationTests.cs`, `BudgetDatabaseTests.cs` (modify) | Storage |
| `tests/HomeCoffer.App.Tests/BalanceAccountScreenTests.cs`, `SnapshotTableTests.cs`, `SnapshotEditorTests.cs`, `UnitsEditorTests.cs` (new), `DemoDataTests.cs` (modify) | View models |

---

### Task 1: Cash and bank accounts in the domain

**Files:**
- Modify: `src/HomeCoffer.Domain/Assets/Asset.cs`
- Modify: `src/HomeCoffer.Domain/Assets/AssetLedger.cs`
- Modify: `src/HomeCoffer.Domain/Assets/AssetDrafts.cs`
- Modify: `tests/HomeCoffer.Domain.Tests/Assets/AssetFixture.cs`
- Test: `tests/HomeCoffer.Domain.Tests/Assets/BalanceAccountTests.cs`

**Interfaces:**
- Produces:
  - `AssetKind.Cash`, `AssetKind.BankAccount` (appended after `Other`; stored by name).
  - `AssetKinds.IsBalance(this AssetKind)` (Cash, BankAccount), `AssetKinds.IsValued(this AssetKind)` (Investment, Home, Car, Other), `AssetKinds.HoldsCurrency(this AssetKind)` (Currency, Cash, BankAccount).
  - `Asset.CloseDate` (`DateOnly?`, init; only for balance kinds). A balance account has a held currency, no start, and its cost currency equals the held currency.
  - `AssetProblem.NotTraded`, `AssetProblem.Counted`, `AssetProblem.Invalidates`, `AssetProblem.CloseBeforeSnapshot` (appended).
  - `AssetLedger.Position`: a balance account's `ClosedOn` is its `CloseDate`, `Start` is null.
  - `AssetLedger.Problem`: a balance account with a trade or value → `NotTraded`; a close date after today → `InFuture`.
  - `AssetLedger.Totals(IEnumerable<AssetPosition> positions, IEnumerable<Money> balances)`.
  - `AssetDraft`: held currency required for balance kinds; `HasStart` false for them; `ToAsset` gives cost = held.
  - Test fixture: `AssetFixture.Wallet()` (Cash, TRY), `AssetFixture.Bank()` (BankAccount, TRY).

- [ ] **Step 1: Write the failing test**

In `tests/HomeCoffer.Domain.Tests/Assets/AssetFixture.cs` add after `DollarAccount`:

```csharp
    public static Asset Wallet() => new(AssetId.New(), "Wallet", AssetKind.Cash, Try, Try);

    public static Asset Bank() => new(AssetId.New(), "Bank account", AssetKind.BankAccount, Try, Try);
```

Create `tests/HomeCoffer.Domain.Tests/Assets/BalanceAccountTests.cs`:

```csharp
using HomeCoffer.Domain.Assets;
using static HomeCoffer.Domain.Tests.Assets.AssetFixture;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Assets;

public sealed class BalanceAccountTests
{
    [Fact]
    public void A_cash_account_holds_its_currency_and_costs_in_it()
    {
        var wallet = Wallet();

        Assert.Equal(Try, wallet.HeldCurrency);
        Assert.Equal(Try, wallet.CostCurrency);
        Assert.True(wallet.Kind.IsBalance());
        Assert.True(wallet.Kind.HoldsCurrency());
        Assert.False(wallet.Kind.HasQuantity());
        Assert.False(wallet.Kind.IsValued());
        Assert.True(AssetKind.Home.IsValued());
        Assert.True(AssetKind.Investment.IsValued());
        Assert.False(AssetKind.Metal.IsValued());
    }

    [Fact]
    public void A_cash_or_bank_account_needs_a_currency_and_has_no_start()
    {
        Assert.Throws<ArgumentException>(() => new Asset(AssetId.New(), "Wallet", AssetKind.Cash, null, Try));
        Assert.Throws<ArgumentException>(() => new Asset(AssetId.New(), "Bank", AssetKind.BankAccount, Try, Usd));
        Assert.Throws<ArgumentException>(() =>
            new Asset(AssetId.New(), "Bank", AssetKind.BankAccount, Try, Try, new StartPosition(1, 100, D(2026, 1, 1))));
    }

    [Fact]
    public void Only_cash_and_bank_accounts_close_by_date()
    {
        var closed = Wallet() with { CloseDate = D(2026, 5, 31) };

        Assert.Equal(D(2026, 5, 31), closed.CloseDate);
        Assert.Throws<ArgumentException>(() => Gold() with { CloseDate = D(2026, 5, 31) });
    }

    [Fact]
    public void A_closed_cash_account_is_closed_on_its_close_date()
    {
        var position = AssetLedger.Position(State(Wallet() with { CloseDate = D(2026, 5, 31) }));

        Assert.True(position.IsClosed);
        Assert.Equal(D(2026, 5, 31), position.ClosedOn);
        Assert.Null(position.Start);
        Assert.False(AssetLedger.Position(State(Wallet())).IsClosed);
    }

    [Fact]
    public void A_cash_account_takes_no_trades_or_values_and_no_future_close()
    {
        var wallet = Wallet();

        Assert.Equal(AssetProblem.NotTraded, AssetLedger.Problem(State(wallet, Buy(wallet, D(2026, 1, 5), 1, 100)), Today));
        Assert.Equal(AssetProblem.NotTraded, AssetLedger.Problem(State(wallet, [], [Value(wallet, D(2026, 1, 5), 100)]), Today));
        Assert.Equal(AssetProblem.InFuture, AssetLedger.Problem(State(wallet with { CloseDate = Today.AddDays(1) }), Today));
        Assert.Null(AssetLedger.Problem(State(wallet), Today));
    }

    [Fact]
    public void Totals_add_the_balances_of_cash_and_bank_accounts()
    {
        var gold = Gold(new StartPosition(20, 60000, D(2025, 6, 1)));

        var totals = AssetLedger.Totals([AssetLedger.Position(State(gold))], [TL(2500), Dollars(100)]);

        Assert.Equal([TL(62500), Dollars(100)], totals);
    }

    [Fact]
    public void A_cash_draft_needs_a_currency_and_ignores_the_start()
    {
        var draft = AssetDraft.New(Try) with { Name = "Wallet", Kind = AssetKind.Cash, StartValue = 5 };

        Assert.Contains(new AssetDraftError(AssetField.HeldCurrency, AssetProblem.Required), draft.Validate(Today));
        var ok = draft with { HeldCurrency = Usd };
        Assert.Empty(ok.Validate(Today));
        Assert.False(ok.HasStart);
        var asset = ok.ToAsset(AssetId.New());
        Assert.Equal(Usd, asset.HeldCurrency);
        Assert.Equal(Usd, asset.CostCurrency);
        Assert.Null(asset.Start);
    }
}
```

- [ ] **Step 2: Run test to verify it fails**

Run: `dotnet test --project tests/HomeCoffer.Domain.Tests`
Expected: build FAIL — `AssetKind.Cash`, `IsBalance`, `CloseDate`, `AssetProblem.NotTraded` and the two-argument `Totals` do not exist.

- [ ] **Step 3: Write the implementation**

In `src/HomeCoffer.Domain/Assets/Asset.cs`, append to `AssetKind` after `Other,`:

```csharp
    /// <summary>Cash in a wallet or at home: a balance typed in each snapshot.</summary>
    Cash,

    /// <summary>A bank account: a balance typed in each snapshot; it may be overdrawn.</summary>
    BankAccount,
```

Add to `AssetKinds`:

```csharp
    /// <summary>Cash and bank accounts: a balance in their currency; no trades, start position or value records.</summary>
    public static bool IsBalance(this AssetKind kind) => kind is AssetKind.Cash or AssetKind.BankAccount;

    /// <summary>Investments, home, car and other: a snapshot gives their value as an amount in a chosen currency.</summary>
    public static bool IsValued(this AssetKind kind) => kind is AssetKind.Investment or AssetKind.Home or AssetKind.Car or AssetKind.Other;

    /// <summary>The account names the currency it holds: a currency account, cash and bank accounts.</summary>
    public static bool HoldsCurrency(this AssetKind kind) => kind == AssetKind.Currency || kind.IsBalance();
```

In the `Asset` constructor replace the held-currency check with:

```csharp
        if (Kind.HoldsCurrency() != (HeldCurrency is not null))
        {
            throw new ArgumentException("A currency, cash or bank account needs the currency it holds; other kinds have none.", nameof(HeldCurrency));
        }

        if (Kind.IsBalance() && (Start is not null || CostCurrency != HeldCurrency))
        {
            throw new ArgumentException("A cash or bank account has no start position and costs in the currency it holds.", nameof(Start));
        }
```

Update the `Asset` summary to mention cash and bank accounts, and add after `Start`:

```csharp
    /// <summary>The day a cash or bank account was closed; other kinds close by selling everything.</summary>
    public DateOnly? CloseDate
    {
        get;
        init => field = value is not null && !Kind.IsBalance()
            ? throw new ArgumentException("Only a cash or bank account is closed by date.", nameof(CloseDate))
            : value;
    }
```

In `src/HomeCoffer.Domain/Assets/AssetLedger.cs` append to `AssetProblem` after `HasTrades,`:

```csharp
    /// <summary>A purchase, sale, start position or value record on a cash or bank account.</summary>
    NotTraded,

    /// <summary>A snapshot counts the account: it cannot be deleted and its kind and currency cannot change.</summary>
    Counted,

    /// <summary>The change would leave a snapshot counting the account on a day it had not started or was already closed.</summary>
    Invalidates,

    /// <summary>A cash or bank account would close on or before a snapshot that counts it.</summary>
    CloseBeforeSnapshot,
```

In `AssetLedger.Position`, just before `var currency = asset.CostCurrency;` add:

```csharp
        if (asset.Kind.IsBalance())
        {
            closedOn = asset.CloseDate;
        }
```

In `AssetLedger.Problem`, right after `var asset = state.Asset;` add:

```csharp
        if (asset.Kind.IsBalance())
        {
            if (state.Trades.Count > 0 || state.Values.Count > 0)
            {
                return AssetProblem.NotTraded;
            }

            return asset.CloseDate > today ? AssetProblem.InFuture : null;
        }
```

Replace `Totals` with:

```csharp
    /// <summary>The worth of the open, started accounts added up per currency, in order of first appearance.</summary>
    public static IReadOnlyList<Money> Totals(IEnumerable<AssetPosition> positions) => Totals(positions, []);

    /// <summary>Like <see cref="Totals(IEnumerable{AssetPosition})"/>, plus the balances of open cash and bank accounts.</summary>
    public static IReadOnlyList<Money> Totals(IEnumerable<AssetPosition> positions, IEnumerable<Money> balances)
    {
        ArgumentNullException.ThrowIfNull(positions);
        ArgumentNullException.ThrowIfNull(balances);
        return positions.Where(p => !p.IsClosed && p.Start is not null)
            .Select(p => p.Worth)
            .Concat(balances)
            .GroupBy(m => m.Currency)
            .Select(g => Money.Sum(g, g.Key))
            .ToArray();
    }
```

In `src/HomeCoffer.Domain/Assets/AssetDrafts.cs`:

- Change the `HeldCurrency` doc comment to `/// <summary>Used for currency, cash and bank accounts.</summary>`.
- Replace `HasStart` with:

```csharp
    /// <summary>A start field is filled: the start position is being entered (never for cash and bank accounts).</summary>
    public bool HasStart => !Kind.IsBalance()
        && ((Kind.HasQuantity() && StartQuantity is not null) || StartValue is not null || StartDate is not null);
```

- In `Validate` replace `if (Kind == AssetKind.Currency && HeldCurrency is null)` with `if (Kind.HoldsCurrency() && HeldCurrency is null)`.
- Replace `ToAsset` with:

```csharp
    /// <exception cref="InvalidOperationException">The draft has errors (dates are not checked here).</exception>
    public Asset ToAsset(AssetId id)
    {
        var heldMissing = Kind.HoldsCurrency() && HeldCurrency is null;
        var startBroken = HasStart && ((Kind.HasQuantity() && StartQuantity is not > 0) || StartValue is not >= 0 || StartDate is null);
        if (string.IsNullOrWhiteSpace(Name) || heldMissing || startBroken)
        {
            throw new InvalidOperationException("The asset draft has errors.");
        }

        if (Kind.IsBalance())
        {
            return new Asset(id, Name.Trim(), Kind, HeldCurrency, HeldCurrency!.Value);
        }

        var start = HasStart ? new StartPosition(Kind.HasQuantity() ? StartQuantity!.Value : 1m, StartValue!.Value, StartDate!.Value) : null;
        return new Asset(id, Name.Trim(), Kind, Kind == AssetKind.Currency ? HeldCurrency : null, CostCurrency, start);
    }
```

- [ ] **Step 4: Run tests to verify they pass**

Run: `dotnet test --project tests/HomeCoffer.Domain.Tests`
Expected: PASS (all domain tests, including the existing asset tests).

- [ ] **Step 5: Commit**

```bash
git add src/HomeCoffer.Domain/Assets tests/HomeCoffer.Domain.Tests/Assets
git commit -m "Add cash and bank accounts to the asset model"
```

---

### Task 2: Valuation units and rate tables

**Files:**
- Create: `src/HomeCoffer.Domain/Snapshots/ValuationUnit.cs`
- Create: `src/HomeCoffer.Domain/Snapshots/RateTable.cs`
- Test: `tests/HomeCoffer.Domain.Tests/Snapshots/RateTableTests.cs`

**Interfaces:**
- Produces:
  - `readonly record struct ValuationUnit` with `string Code` ("TRY" or `"XAU-g"`), `static ValuationUnit GoldGram`, `static ValuationUnit Usd`, `static ValuationUnit Of(Currency)`, `static ValuationUnit Parse(string code)`, `bool IsGoldGram`, `Currency AsCurrency` (throws for gold).
  - `sealed class RateTable : IEquatable<RateTable>` — USD per unit; USD is always 1 and never stored:
    - `RateTable(IReadOnlyDictionary<ValuationUnit, decimal> usdPerUnit)` (every rate > 0, USD entries dropped), `static RateTable Empty`.
    - `IReadOnlyDictionary<ValuationUnit, decimal> UsdPerUnit`, `bool Has(ValuationUnit)`, `decimal? RateOf(ValuationUnit)`.
    - `decimal Convert(decimal amount, ValuationUnit from, ValuationUnit to)` (throws `KeyNotFoundException` for a missing rate).
    - `static RateTable FromShown(ValuationUnit main, IReadOnlyDictionary<ValuationUnit, decimal> shown)` — `shown[u]` is "1 u = x main"; when main is not USD, `shown` must contain USD.
    - `decimal? ShownIn(ValuationUnit unit, ValuationUnit main)` — "1 unit = x main", rounded to 8 decimals.

- [ ] **Step 1: Write the failing test**

Create `tests/HomeCoffer.Domain.Tests/Snapshots/RateTableTests.cs`:

```csharp
using HomeCoffer.Domain.Snapshots;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Snapshots;

public sealed class RateTableTests
{
    private static readonly ValuationUnit Lira = ValuationUnit.Of(Try);
    private static readonly ValuationUnit Euro = ValuationUnit.Parse("EUR");
    private static readonly ValuationUnit Gold = ValuationUnit.GoldGram;

    /// <summary>1 USD = 34.50 TRY, 1 EUR = 37.20 TRY, 1 g gold = 2,600 TRY.</summary>
    private static RateTable Shown() => RateTable.FromShown(Lira, new Dictionary<ValuationUnit, decimal>
    {
        [ValuationUnit.Usd] = 34.5m, [Euro] = 37.2m, [Gold] = 2600m,
    });

    [Fact]
    public void Units_are_currencies_or_grams_of_gold()
    {
        Assert.Equal("TRY", Lira.Code);
        Assert.Equal("XAU-g", Gold.Code);
        Assert.True(Gold.IsGoldGram);
        Assert.Equal(Try, Lira.AsCurrency);
        Assert.Equal(Gold, ValuationUnit.Parse("XAU-g"));
        Assert.Equal(Lira, ValuationUnit.Parse("try"));
        Assert.Throws<InvalidOperationException>(() => Gold.AsCurrency);
    }

    [Fact]
    public void Usd_is_always_one_and_never_stored()
    {
        var rates = new RateTable(new Dictionary<ValuationUnit, decimal> { [ValuationUnit.Usd] = 5m, [Euro] = 1.08m });

        Assert.Equal(1m, rates.RateOf(ValuationUnit.Usd));
        Assert.True(rates.Has(ValuationUnit.Usd));
        Assert.Equal([Euro], rates.UsdPerUnit.Keys);
        Assert.Null(rates.RateOf(Lira));
        Assert.False(rates.Has(Lira));
    }

    [Fact]
    public void Rates_must_be_positive()
    {
        Assert.Throws<ArgumentException>(() => new RateTable(new Dictionary<ValuationUnit, decimal> { [Euro] = 0m }));
    }

    [Fact]
    public void Shown_rates_in_the_main_currency_are_stored_per_usd_and_shown_back()
    {
        var rates = Shown();

        Assert.Equal(1m / 34.5m, rates.RateOf(Lira));
        Assert.Equal(34.5m, rates.ShownIn(ValuationUnit.Usd, Lira));
        Assert.Equal(37.2m, rates.ShownIn(Euro, Lira));
        Assert.Equal(2600m, rates.ShownIn(Gold, Lira));
        Assert.Equal(1m, rates.ShownIn(Lira, Lira));
        Assert.Null(rates.ShownIn(ValuationUnit.Parse("GBP"), Lira));
    }

    [Fact]
    public void With_usd_as_main_the_shown_rates_are_the_stored_ones()
    {
        var rates = RateTable.FromShown(ValuationUnit.Usd, new Dictionary<ValuationUnit, decimal> { [Euro] = 1.08m });

        Assert.Equal(1.08m, rates.RateOf(Euro));
        Assert.Equal(1.08m, rates.ShownIn(Euro, ValuationUnit.Usd));
    }

    [Fact]
    public void Amounts_convert_through_usd()
    {
        var rates = Shown();

        Assert.Equal(345m, Math.Round(rates.Convert(10m, ValuationUnit.Usd, Lira), 8));
        Assert.Equal(2600m, Math.Round(rates.Convert(1m, Gold, Lira), 8));
        Assert.Equal(1m, Math.Round(rates.Convert(2600m, Lira, Gold), 8));
        Assert.Equal(7m, rates.Convert(7m, Euro, Euro));
        Assert.Throws<KeyNotFoundException>(() => rates.Convert(1m, ValuationUnit.Parse("GBP"), Lira));
    }

    [Fact]
    public void Tables_with_the_same_rates_are_equal()
    {
        Assert.Equal(Shown(), Shown());
        Assert.NotEqual(Shown(), RateTable.Empty);
    }
}
```

- [ ] **Step 2: Run test to verify it fails**

Run: `dotnet test --project tests/HomeCoffer.Domain.Tests`
Expected: build FAIL — namespace `HomeCoffer.Domain.Snapshots` does not exist.

- [ ] **Step 3: Write the implementation**

Create `src/HomeCoffer.Domain/Snapshots/ValuationUnit.cs`:

```csharp
using HomeCoffer.Domain.Monetary;

namespace HomeCoffer.Domain.Snapshots;

/// <summary>A unit net worth is counted in: a currency, or grams of pure gold ("XAU-g").</summary>
public readonly record struct ValuationUnit
{
    public const string GoldGramCode = "XAU-g";

    private ValuationUnit(string code) => Code = code;

    /// <summary>The three-letter code of a currency, or <see cref="GoldGramCode"/>.</summary>
    public string Code { get; }

    public static ValuationUnit GoldGram { get; } = new(GoldGramCode);

    public static ValuationUnit Usd { get; } = new("USD");

    public bool IsGoldGram => Code == GoldGramCode;

    /// <exception cref="InvalidOperationException">The unit is grams of gold.</exception>
    public Currency AsCurrency => IsGoldGram
        ? throw new InvalidOperationException("Grams of gold are not a currency.")
        : Currency.Parse(Code);

    public static ValuationUnit Of(Currency currency) => new(currency.Code);

    /// <exception cref="ArgumentException">The code is neither a currency code nor <see cref="GoldGramCode"/>.</exception>
    public static ValuationUnit Parse(string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        return code.Trim() == GoldGramCode ? GoldGram : Of(Currency.Parse(code));
    }

    public override string ToString() => Code;
}
```

Create `src/HomeCoffer.Domain/Snapshots/RateTable.cs`:

```csharp
namespace HomeCoffer.Domain.Snapshots;

/// <summary>
/// Exchange rates as USD per one unit, frozen with a snapshot. USD itself is always 1 and is never stored. On screen a
/// rate is "1 unit = x main currency"; <see cref="FromShown"/> and <see cref="ShownIn"/> convert between the two.
/// </summary>
public sealed class RateTable : IEquatable<RateTable>
{
    private readonly Dictionary<ValuationUnit, decimal> _usdPerUnit;

    /// <exception cref="ArgumentException">A rate is zero or negative.</exception>
    public RateTable(IReadOnlyDictionary<ValuationUnit, decimal> usdPerUnit)
    {
        ArgumentNullException.ThrowIfNull(usdPerUnit);
        if (usdPerUnit.Values.Any(rate => rate <= 0))
        {
            throw new ArgumentException("Every rate must be positive.", nameof(usdPerUnit));
        }

        _usdPerUnit = usdPerUnit.Where(p => p.Key != ValuationUnit.Usd).ToDictionary(p => p.Key, p => p.Value);
    }

    public static RateTable Empty { get; } = new(new Dictionary<ValuationUnit, decimal>());

    /// <summary>The stored rates; USD is not among them.</summary>
    public IReadOnlyDictionary<ValuationUnit, decimal> UsdPerUnit => _usdPerUnit;

    public bool Has(ValuationUnit unit) => RateOf(unit) is not null;

    /// <summary>USD per one <paramref name="unit"/>; 1 for USD; null when missing.</summary>
    public decimal? RateOf(ValuationUnit unit) =>
        unit == ValuationUnit.Usd ? 1m : _usdPerUnit.TryGetValue(unit, out var rate) ? rate : null;

    /// <exception cref="KeyNotFoundException">A rate is missing.</exception>
    public decimal Convert(decimal amount, ValuationUnit from, ValuationUnit to) =>
        from == to ? amount : amount * Required(from) / Required(to);

    /// <summary>Builds the table from rates shown as "1 unit = x <paramref name="main"/>".</summary>
    /// <exception cref="KeyNotFoundException">The main currency is not USD and USD has no shown rate.</exception>
    public static RateTable FromShown(ValuationUnit main, IReadOnlyDictionary<ValuationUnit, decimal> shown)
    {
        ArgumentNullException.ThrowIfNull(shown);
        var mainRate = main == ValuationUnit.Usd ? 1m : 1m / shown[ValuationUnit.Usd];
        var rates = shown.Where(p => p.Key != ValuationUnit.Usd && p.Key != main).ToDictionary(p => p.Key, p => p.Value * mainRate);
        if (main != ValuationUnit.Usd)
        {
            rates[main] = mainRate;
        }

        return new RateTable(rates);
    }

    /// <summary>"1 <paramref name="unit"/> = x <paramref name="main"/>", rounded to 8 decimals; null when a rate is missing.</summary>
    public decimal? ShownIn(ValuationUnit unit, ValuationUnit main) =>
        RateOf(unit) is { } rate && RateOf(main) is { } mainRate ? Math.Round(rate / mainRate, 8) / 1.000000000000000000000000000m : null;

    public bool Equals(RateTable? other) =>
        other is not null && _usdPerUnit.Count == other._usdPerUnit.Count
        && _usdPerUnit.All(p => other._usdPerUnit.TryGetValue(p.Key, out var rate) && rate == p.Value);

    public override bool Equals(object? obj) => Equals(obj as RateTable);

    public override int GetHashCode() => _usdPerUnit.Count;

    private decimal Required(ValuationUnit unit) =>
        RateOf(unit) ?? throw new KeyNotFoundException($"No rate for {unit}.");
}
```

(The division by `1.000…m` normalises trailing zeros, so `34.50000000` reads back as `34.5`.)

- [ ] **Step 4: Run tests to verify they pass**

Run: `dotnet test --project tests/HomeCoffer.Domain.Tests`
Expected: PASS.

- [ ] **Step 5: Commit**

```bash
git add src/HomeCoffer.Domain/Snapshots tests/HomeCoffer.Domain.Tests/Snapshots
git commit -m "Add valuation units and USD-based rate tables"
```

---
### Task 3: Snapshot model, rules and valuation

**Files:**
- Create: `src/HomeCoffer.Domain/Snapshots/Snapshot.cs`
- Create: `src/HomeCoffer.Domain/Snapshots/SnapshotRules.cs`
- Create: `src/HomeCoffer.Domain/Snapshots/SnapshotValuation.cs`
- Create: `tests/HomeCoffer.Domain.Tests/Snapshots/SnapshotFixture.cs`
- Test: `tests/HomeCoffer.Domain.Tests/Snapshots/SnapshotRulesTests.cs`
- Test: `tests/HomeCoffer.Domain.Tests/Snapshots/SnapshotValuationTests.cs`

**Interfaces:**
- Consumes: `ValuationUnit`, `RateTable` (Task 2); `AssetKinds.IsBalance / IsValued / HoldsCurrency`, `Asset.CloseDate` (Task 1); `AssetState.Of`, `AssetLedger.Position`.
- Produces:
  - `SnapshotId(Guid Value)` with `New()`.
  - `SnapshotAccountLine(AssetId Account, decimal Amount, Currency? Currency = null)` — `Currency` only for valued kinds.
  - `enum DebtSide { Debt, Receivable }`, `enum DebtSource { Loan, Card, PersonalDebt, Overdue }`.
  - `SnapshotDebtLine(Guid Id, DebtSide Side, DebtSource Source, Guid? SourceId, string? Name, Money Amount, bool Corrected = false)` with `Key` = `(Source, SourceId, Amount.Currency)`. Overdue lines have no source id and no name; only personal records can be receivables; amount ≥ 0.
  - `Snapshot(SnapshotId Id, DateOnly Date, RateTable Rates, IReadOnlyList<SnapshotAccountLine> Accounts, IReadOnlyList<SnapshotDebtLine> Lines)`.
  - `enum Subtotal { MoneyAssets, Investments, Valuables, Receivables }`, `QuantityWarning(AssetId Account, decimal Counted, decimal Held)`.
  - `SnapshotRules`: `SubtotalOf(AssetKind)`, `UnitOf(Asset, SnapshotAccountLine)`, `IsEligible(AssetState, DateOnly)`, `AsOf(AssetState, DateOnly)`, `QuantityOn(AssetState, DateOnly)`, `FigureUnits(IReadOnlyDictionary<AssetId, Asset>, IEnumerable<SnapshotAccountLine>, IEnumerable<SnapshotDebtLine>)`, `ShownUnits(ValuationUnit main, IEnumerable<ValuationUnit> valuationUnits, IEnumerable<ValuationUnit> figureUnits)`, `ValuesOf(Asset, IEnumerable<Snapshot>)`, `LatestBalance(Asset, IEnumerable<Snapshot>)` → `(Money Balance, DateOnly Date)?`, `Warnings(DateOnly, IEnumerable<SnapshotAccountLine>, IReadOnlyDictionary<AssetId, AssetState>)`.
  - `SnapshotTotals(ValuationUnit Unit, decimal MoneyAssets, decimal Investments, decimal Valuables, decimal Receivables, decimal TotalDebt)` with `TotalAssets`, `NetWorth`.
  - `SnapshotValuation.In(Snapshot, ValuationUnit, IReadOnlyDictionary<AssetId, Asset>)` and `SnapshotValuation.In(ValuationUnit, RateTable, IReadOnlyList<SnapshotAccountLine>, IReadOnlyList<SnapshotDebtLine>, IReadOnlyDictionary<AssetId, Asset>)` → `SnapshotTotals?` (null when a rate is missing).
  - Test fixture `SnapshotFixture`: `Lira`, `GoldGram` units, `Rates()` (1 USD = 40 TRY, 1 g gold = 3,000 TRY), `Funds()` (Investment, TRY), `Debt(...)`, `Receivable(...)`, `Snap(...)`.

- [ ] **Step 1: Write the failing tests**

Create `tests/HomeCoffer.Domain.Tests/Snapshots/SnapshotFixture.cs`:

```csharp
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Snapshots;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Snapshots;

/// <summary>Round rates (1 USD = 40 TRY, 1 g gold = 3,000 TRY) and snapshot building helpers.</summary>
internal static class SnapshotFixture
{
    public static readonly ValuationUnit Lira = ValuationUnit.Of(Try);
    public static readonly ValuationUnit GoldGram = ValuationUnit.GoldGram;

    public static RateTable Rates() => RateTable.FromShown(Lira, new Dictionary<ValuationUnit, decimal>
    {
        [ValuationUnit.Usd] = 40m, [GoldGram] = 3000m,
    });

    public static Asset Funds() => new(AssetId.New(), "Funds", AssetKind.Investment, null, Try);

    public static SnapshotDebtLine Debt(string name, decimal amount, DebtSource source = DebtSource.Loan, Guid? sourceId = null,
        bool corrected = false) =>
        new(Guid.NewGuid(), DebtSide.Debt, source, sourceId ?? Guid.NewGuid(), name, TL(amount), corrected);

    public static SnapshotDebtLine Receivable(string name, decimal amount) =>
        new(Guid.NewGuid(), DebtSide.Receivable, DebtSource.PersonalDebt, Guid.NewGuid(), name, TL(amount));

    public static Snapshot Snap(DateOnly date, params SnapshotAccountLine[] accounts) =>
        new(SnapshotId.New(), date, Rates(), accounts, []);
}
```

Create `tests/HomeCoffer.Domain.Tests/Snapshots/SnapshotRulesTests.cs`:

```csharp
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Snapshots;
using static HomeCoffer.Domain.Tests.Assets.AssetFixture;
using static HomeCoffer.Domain.Tests.Snapshots.SnapshotFixture;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Snapshots;

public sealed class SnapshotRulesTests
{
    private static readonly StartPosition Twenty = new(20, 60000, D(2025, 6, 1));

    [Fact]
    public void Kinds_fall_into_subtotals()
    {
        Assert.Equal(Subtotal.MoneyAssets, SnapshotRules.SubtotalOf(AssetKind.Cash));
        Assert.Equal(Subtotal.MoneyAssets, SnapshotRules.SubtotalOf(AssetKind.BankAccount));
        Assert.Equal(Subtotal.MoneyAssets, SnapshotRules.SubtotalOf(AssetKind.Currency));
        Assert.Equal(Subtotal.MoneyAssets, SnapshotRules.SubtotalOf(AssetKind.Metal));
        Assert.Equal(Subtotal.Investments, SnapshotRules.SubtotalOf(AssetKind.Investment));
        Assert.Equal(Subtotal.Valuables, SnapshotRules.SubtotalOf(AssetKind.Home));
        Assert.Equal(Subtotal.Valuables, SnapshotRules.SubtotalOf(AssetKind.Car));
        Assert.Equal(Subtotal.Valuables, SnapshotRules.SubtotalOf(AssetKind.Other));
    }

    [Fact]
    public void A_figure_is_in_grams_of_gold_the_held_currency_or_its_own_currency()
    {
        var gold = Gold(Twenty);
        var dollars = DollarAccount();
        var car = Car();

        Assert.Equal(GoldGram, SnapshotRules.UnitOf(gold, new SnapshotAccountLine(gold.Id, 20)));
        Assert.Equal(ValuationUnit.Usd, SnapshotRules.UnitOf(dollars, new SnapshotAccountLine(dollars.Id, 100)));
        Assert.Equal(Lira, SnapshotRules.UnitOf(Wallet(), new SnapshotAccountLine(AssetId.New(), 100)));
        Assert.Equal(ValuationUnit.Usd, SnapshotRules.UnitOf(car, new SnapshotAccountLine(car.Id, 9000, Usd)));
    }

    [Fact]
    public void A_traded_account_is_counted_from_its_start_until_it_is_sold_off()
    {
        var gold = Gold(Twenty);
        var state = State(gold, Sell(gold, D(2026, 3, 1), 20, 70000));

        Assert.False(SnapshotRules.IsEligible(state, D(2025, 5, 31)));
        Assert.True(SnapshotRules.IsEligible(state, D(2025, 6, 1)));
        Assert.True(SnapshotRules.IsEligible(state, D(2026, 2, 28)));
        Assert.False(SnapshotRules.IsEligible(state, D(2026, 3, 1)));
        Assert.False(SnapshotRules.IsEligible(State(Gold()), D(2026, 3, 1)));
    }

    [Fact]
    public void A_cash_account_is_counted_until_its_close_date()
    {
        var closed = State(Wallet() with { CloseDate = D(2026, 5, 31) });

        Assert.True(SnapshotRules.IsEligible(State(Wallet()), D(2020, 1, 1)));
        Assert.True(SnapshotRules.IsEligible(closed, D(2026, 5, 30)));
        Assert.False(SnapshotRules.IsEligible(closed, D(2026, 5, 31)));
    }

    [Fact]
    public void The_quantity_on_a_date_counts_the_start_and_the_trades_until_then()
    {
        var gold = Gold(Twenty);
        var state = State(gold, Buy(gold, D(2026, 1, 5), 5, 17500));

        Assert.Equal(0m, SnapshotRules.QuantityOn(state, D(2025, 5, 31)));
        Assert.Equal(20m, SnapshotRules.QuantityOn(state, D(2026, 1, 4)));
        Assert.Equal(25m, SnapshotRules.QuantityOn(state, D(2026, 1, 5)));
    }

    [Fact]
    public void The_dialog_asks_rates_for_every_unit_but_the_main_currency()
    {
        ValuationUnit[] units = [Lira, ValuationUnit.Usd, ValuationUnit.Parse("EUR"), GoldGram];
        ValuationUnit[] figures = [Lira, ValuationUnit.Parse("CHF")];

        Assert.Equal([ValuationUnit.Usd, ValuationUnit.Parse("EUR"), GoldGram, ValuationUnit.Parse("CHF")],
            SnapshotRules.ShownUnits(Lira, units, figures));
        Assert.Equal([Lira, ValuationUnit.Parse("EUR"), GoldGram, ValuationUnit.Parse("CHF")],
            SnapshotRules.ShownUnits(ValuationUnit.Usd, units, figures));
    }

    [Fact]
    public void The_figure_units_follow_the_accounts_and_the_lines()
    {
        var gold = Gold(Twenty);
        var car = Car();
        var assets = new Dictionary<AssetId, Asset> { [gold.Id] = gold, [car.Id] = car };

        var units = SnapshotRules.FigureUnits(assets,
            [new SnapshotAccountLine(gold.Id, 20), new SnapshotAccountLine(car.Id, 9000, Usd)], [Debt("Loan", 1000)]);

        Assert.Equal([GoldGram, ValuationUnit.Usd, Lira], units);
    }

    [Fact]
    public void Valued_figures_become_value_records_and_balances_come_from_the_latest_snapshot()
    {
        var car = Car();
        var wallet = Wallet();
        var first = Snap(D(2026, 1, 1), new SnapshotAccountLine(car.Id, 500000, Try), new SnapshotAccountLine(wallet.Id, 2000));
        var second = Snap(D(2026, 2, 1), new SnapshotAccountLine(wallet.Id, 3000));

        var values = SnapshotRules.ValuesOf(car, [first, second]).ToArray();
        var value = Assert.Single(values);
        Assert.Equal(first.Id.Value, value.Id);
        Assert.Equal(D(2026, 1, 1), value.Date);
        Assert.Equal(TL(500000), value.Amount);
        Assert.Empty(SnapshotRules.ValuesOf(wallet, [first, second]));
        Assert.Equal((TL(3000), D(2026, 2, 1)), SnapshotRules.LatestBalance(wallet, [first, second]));
        Assert.Null(SnapshotRules.LatestBalance(Bank(), [first, second]));
        Assert.Null(SnapshotRules.LatestBalance(car, [first, second]));
    }

    [Fact]
    public void A_metal_counted_off_its_trades_gets_a_warning()
    {
        var gold = Gold(Twenty);
        var dollars = DollarAccount(new StartPosition(100, 4000, D(2025, 1, 1)));
        var states = new Dictionary<AssetId, AssetState> { [gold.Id] = State(gold), [dollars.Id] = State(dollars) };

        var warnings = SnapshotRules.Warnings(D(2026, 1, 1), [new SnapshotAccountLine(gold.Id, 30), new SnapshotAccountLine(dollars.Id, 100)], states);

        Assert.Equal([new QuantityWarning(gold.Id, 30, 20)], warnings);
    }

    [Fact]
    public void Overdue_lines_have_no_source_and_receivables_are_personal()
    {
        Assert.Throws<ArgumentException>(() => new SnapshotDebtLine(Guid.NewGuid(), DebtSide.Debt, DebtSource.Overdue, Guid.NewGuid(), null, TL(1)));
        Assert.Throws<ArgumentException>(() => new SnapshotDebtLine(Guid.NewGuid(), DebtSide.Debt, DebtSource.Loan, null, "Loan", TL(1)));
        Assert.Throws<ArgumentException>(() => new SnapshotDebtLine(Guid.NewGuid(), DebtSide.Receivable, DebtSource.Card, Guid.NewGuid(), "Card", TL(1)));
        Assert.Throws<ArgumentException>(() => new SnapshotDebtLine(Guid.NewGuid(), DebtSide.Debt, DebtSource.Loan, Guid.NewGuid(), "Loan", TL(-1)));
        var overdue = new SnapshotDebtLine(Guid.NewGuid(), DebtSide.Debt, DebtSource.Overdue, null, null, TL(900));
        Assert.Equal((DebtSource.Overdue, (Guid?)null, Try), overdue.Key);
    }
}
```

Create `tests/HomeCoffer.Domain.Tests/Snapshots/SnapshotValuationTests.cs`:

```csharp
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Snapshots;
using static HomeCoffer.Domain.Tests.Assets.AssetFixture;
using static HomeCoffer.Domain.Tests.Snapshots.SnapshotFixture;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Snapshots;

public sealed class SnapshotValuationTests
{
    /// <summary>
    /// Wallet 2,000 TRY, bank 10,000 TRY, 100 USD, 10 g gold, funds 1,000 USD, car 500,000 TRY,
    /// a receivable of 8,000 TRY and a loan of 200,000 TRY.
    /// </summary>
    private static (Snapshot Snapshot, Dictionary<AssetId, Asset> Assets) Household()
    {
        Asset[] accounts = [Wallet(), Bank(), DollarAccount(), Gold(), Funds(), Car()];
        var lines = new SnapshotAccountLine[]
        {
            new(accounts[0].Id, 2000), new(accounts[1].Id, 10000), new(accounts[2].Id, 100), new(accounts[3].Id, 10),
            new(accounts[4].Id, 1000, Usd), new(accounts[5].Id, 500000, Try),
        };
        var snapshot = new Snapshot(SnapshotId.New(), D(2026, 6, 1), Rates(), lines, [Receivable("Friend", 8000), Debt("Home loan", 200000)]);
        return (snapshot, accounts.ToDictionary(a => a.Id));
    }

    [Fact]
    public void The_totals_add_up_by_subtotal_in_the_main_currency()
    {
        var (snapshot, assets) = Household();

        var totals = SnapshotValuation.In(snapshot, Lira, assets)!;

        Assert.Equal(46000m, Math.Round(totals.MoneyAssets, 8));
        Assert.Equal(40000m, Math.Round(totals.Investments, 8));
        Assert.Equal(500000m, Math.Round(totals.Valuables, 8));
        Assert.Equal(8000m, Math.Round(totals.Receivables, 8));
        Assert.Equal(594000m, Math.Round(totals.TotalAssets, 8));
        Assert.Equal(200000m, Math.Round(totals.TotalDebt, 8));
        Assert.Equal(394000m, Math.Round(totals.NetWorth, 8));
    }

    [Fact]
    public void The_same_snapshot_is_counted_in_dollars_and_in_gold()
    {
        var (snapshot, assets) = Household();

        Assert.Equal(9850m, Math.Round(SnapshotValuation.In(snapshot, ValuationUnit.Usd, assets)!.NetWorth, 8));
        Assert.Equal(131.33m, Math.Round(SnapshotValuation.In(snapshot, GoldGram, assets)!.NetWorth, 2));
    }

    [Fact]
    public void A_missing_rate_gives_no_totals()
    {
        var (snapshot, assets) = Household();

        Assert.Null(SnapshotValuation.In(snapshot, ValuationUnit.Parse("EUR"), assets));
        Assert.Null(SnapshotValuation.In(snapshot with { Rates = RateTable.Empty }, ValuationUnit.Usd, assets));
    }
}
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `dotnet test --project tests/HomeCoffer.Domain.Tests`
Expected: build FAIL — `Snapshot`, `SnapshotRules`, `SnapshotValuation` do not exist.

- [ ] **Step 3: Write the implementation**

Create `src/HomeCoffer.Domain/Snapshots/Snapshot.cs`:

```csharp
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Monetary;

namespace HomeCoffer.Domain.Snapshots;

public readonly record struct SnapshotId(Guid Value)
{
    public static SnapshotId New() => new(Guid.NewGuid());
}

/// <summary>
/// One account's figure in a snapshot: a balance in the held currency (cash, bank, currency accounts), grams (metal), or
/// an amount in <see cref="Currency"/> (investment, home, car, other — the only kinds that have one).
/// </summary>
public sealed record SnapshotAccountLine(AssetId Account, decimal Amount, Currency? Currency = null);

public enum DebtSide
{
    Debt,
    Receivable,
}

/// <summary>Where a debt or receivable line of a snapshot comes from.</summary>
public enum DebtSource
{
    Loan,
    Card,
    PersonalDebt,

    /// <summary>Overdue expense items, one line per currency.</summary>
    Overdue,
}

/// <summary>
/// A debt or receivable as counted in a snapshot, frozen once saved. Loan, card and personal lines name their source and
/// keep its name; overdue lines have neither. <see cref="Corrected"/> marks a figure typed over the computed one.
/// </summary>
public sealed record SnapshotDebtLine
{
    public SnapshotDebtLine(Guid Id, DebtSide Side, DebtSource Source, Guid? SourceId, string? Name, Money Amount, bool Corrected = false)
    {
        if (Amount.Amount < 0)
        {
            throw new ArgumentException("A debt or receivable cannot be negative.", nameof(Amount));
        }

        var overdue = Source == DebtSource.Overdue;
        if (overdue != (SourceId is null) || overdue != (Name is null))
        {
            throw new ArgumentException("Overdue lines have no source and no name; the others have both.", nameof(Source));
        }

        if (Side == DebtSide.Receivable && Source != DebtSource.PersonalDebt)
        {
            throw new ArgumentException("Only a personal record can be a receivable.", nameof(Side));
        }

        this.Id = Id;
        this.Side = Side;
        this.Source = Source;
        this.SourceId = SourceId;
        this.Name = Name;
        this.Amount = Amount;
        this.Corrected = Corrected;
    }

    public Guid Id { get; init; }

    public DebtSide Side { get; init; }

    public DebtSource Source { get; init; }

    public Guid? SourceId { get; init; }

    public string? Name { get; init; }

    public Money Amount { get; init; }

    public bool Corrected { get; init; }

    /// <summary>The same source on another date: the loan, card or personal record, or the overdue currency.</summary>
    public (DebtSource Source, Guid? SourceId, Currency Currency) Key => (Source, SourceId, Amount.Currency);
}

/// <summary>What the household owned and owed on <see cref="Date"/>, with the rates of that day. Lines keep their entry order.</summary>
public sealed record Snapshot(SnapshotId Id, DateOnly Date, RateTable Rates, IReadOnlyList<SnapshotAccountLine> Accounts,
    IReadOnlyList<SnapshotDebtLine> Lines);
```

Create `src/HomeCoffer.Domain/Snapshots/SnapshotRules.cs`:

```csharp
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Monetary;

namespace HomeCoffer.Domain.Snapshots;

public enum Subtotal
{
    MoneyAssets,
    Investments,
    Valuables,
    Receivables,
}

/// <summary>A metal or currency account counted differently from what its trades hold on the snapshot date.</summary>
public sealed record QuantityWarning(AssetId Account, decimal Counted, decimal Held);

/// <summary>Which accounts a snapshot counts, in which unit, and how snapshot figures feed the account boxes.</summary>
public static class SnapshotRules
{
    public static Subtotal SubtotalOf(AssetKind kind) => kind switch
    {
        AssetKind.Cash or AssetKind.BankAccount or AssetKind.Currency or AssetKind.Metal => Subtotal.MoneyAssets,
        AssetKind.Investment => Subtotal.Investments,
        _ => Subtotal.Valuables,
    };

    /// <summary>Grams of gold for a metal, the held currency for currency, cash and bank accounts, else the line's currency.</summary>
    public static ValuationUnit UnitOf(Asset asset, SnapshotAccountLine line)
    {
        ArgumentNullException.ThrowIfNull(asset);
        ArgumentNullException.ThrowIfNull(line);
        if (asset.Kind == AssetKind.Metal)
        {
            return ValuationUnit.GoldGram;
        }

        return ValuationUnit.Of(asset.Kind.HoldsCurrency() ? asset.HeldCurrency!.Value : line.Currency ?? asset.CostCurrency);
    }

    /// <summary>
    /// Cash and bank: not closed on or before <paramref name="date"/>. Others: started (start position or first trade) on
    /// or before it and not sold off on or before it.
    /// </summary>
    public static bool IsEligible(AssetState state, DateOnly date)
    {
        ArgumentNullException.ThrowIfNull(state);
        var asset = state.Asset;
        if (asset.Kind.IsBalance())
        {
            return asset.CloseDate is not { } closed || closed > date;
        }

        var position = AssetLedger.Position(state);
        return position.Start is { } start && start <= date && (position.ClosedOn is not { } closedOn || closedOn > date);
    }

    /// <summary>The account with only what is dated on or before <paramref name="date"/>: start position, trades, values.</summary>
    public static AssetState AsOf(AssetState state, DateOnly date)
    {
        ArgumentNullException.ThrowIfNull(state);
        var asset = state.Asset;
        var kept = asset.Start is { } start && start.Date > date
            ? new Asset(asset.Id, asset.Name, asset.Kind, asset.HeldCurrency, asset.CostCurrency)
            : asset;
        return AssetState.Of(kept, state.Trades.Where(t => t.Date <= date), state.Values.Where(v => v.Date <= date));
    }

    /// <summary>The quantity held by the start position and the trades dated on or before <paramref name="date"/>.</summary>
    public static decimal QuantityOn(AssetState state, DateOnly date) => AssetLedger.Position(AsOf(state, date)).Quantity;

    /// <summary>The units the figures and lines are in, in order of first use (USD included when used).</summary>
    public static IReadOnlyList<ValuationUnit> FigureUnits(IReadOnlyDictionary<AssetId, Asset> assets, IEnumerable<SnapshotAccountLine> accounts,
        IEnumerable<SnapshotDebtLine> lines)
    {
        ArgumentNullException.ThrowIfNull(assets);
        ArgumentNullException.ThrowIfNull(accounts);
        ArgumentNullException.ThrowIfNull(lines);
        return accounts.Select(l => UnitOf(assets[l.Account], l))
            .Concat(lines.Select(l => ValuationUnit.Of(l.Amount.Currency)))
            .Distinct()
            .ToArray();
    }

    /// <summary>
    /// The units the snapshot dialog asks a rate for: the valuation units, then the figure units, then USD, without the
    /// main currency (its rate follows from USD's).
    /// </summary>
    public static IReadOnlyList<ValuationUnit> ShownUnits(ValuationUnit main, IEnumerable<ValuationUnit> valuationUnits,
        IEnumerable<ValuationUnit> figureUnits)
    {
        ArgumentNullException.ThrowIfNull(valuationUnits);
        ArgumentNullException.ThrowIfNull(figureUnits);
        return valuationUnits.Concat(figureUnits).Append(ValuationUnit.Usd).Distinct().Where(u => u != main).ToArray();
    }

    /// <summary>
    /// A valued account's snapshot figures as value records (dated as the snapshot, with its id), so the latest of value
    /// records and snapshots is the current value. Other kinds give none.
    /// </summary>
    public static IReadOnlyList<AssetValue> ValuesOf(Asset asset, IEnumerable<Snapshot> snapshots)
    {
        ArgumentNullException.ThrowIfNull(asset);
        ArgumentNullException.ThrowIfNull(snapshots);
        if (!asset.Kind.IsValued())
        {
            return [];
        }

        return snapshots
            .SelectMany(s => s.Accounts.Where(l => l.Account == asset.Id)
                .Select(l => new AssetValue(s.Id.Value, asset.Id, s.Date, new Money(l.Amount, l.Currency ?? asset.CostCurrency))))
            .ToArray();
    }

    /// <summary>A cash or bank account's balance in the latest snapshot that counts it; null otherwise.</summary>
    public static (Money Balance, DateOnly Date)? LatestBalance(Asset asset, IEnumerable<Snapshot> snapshots)
    {
        ArgumentNullException.ThrowIfNull(asset);
        ArgumentNullException.ThrowIfNull(snapshots);
        if (!asset.Kind.IsBalance())
        {
            return null;
        }

        foreach (var snapshot in snapshots.OrderByDescending(s => s.Date))
        {
            if (snapshot.Accounts.FirstOrDefault(l => l.Account == asset.Id) is { } line)
            {
                return (new Money(line.Amount, asset.HeldCurrency!.Value), snapshot.Date);
            }
        }

        return null;
    }

    /// <summary>Metal and currency figures that differ from the quantity held by trades on <paramref name="date"/>.</summary>
    public static IReadOnlyList<QuantityWarning> Warnings(DateOnly date, IEnumerable<SnapshotAccountLine> accounts,
        IReadOnlyDictionary<AssetId, AssetState> states)
    {
        ArgumentNullException.ThrowIfNull(accounts);
        ArgumentNullException.ThrowIfNull(states);
        return accounts
            .Where(l => states[l.Account].Asset.Kind is AssetKind.Metal or AssetKind.Currency)
            .Select(l => new QuantityWarning(l.Account, l.Amount, QuantityOn(states[l.Account], date)))
            .Where(w => w.Counted != w.Held)
            .ToArray();
    }
}
```

Create `src/HomeCoffer.Domain/Snapshots/SnapshotValuation.cs`:

```csharp
using HomeCoffer.Domain.Assets;

namespace HomeCoffer.Domain.Snapshots;

/// <summary>A snapshot counted in one unit.</summary>
public sealed record SnapshotTotals(ValuationUnit Unit, decimal MoneyAssets, decimal Investments, decimal Valuables, decimal Receivables,
    decimal TotalDebt)
{
    /// <summary>Money assets, investments, valuables and receivables.</summary>
    public decimal TotalAssets => MoneyAssets + Investments + Valuables + Receivables;

    public decimal NetWorth => TotalAssets - TotalDebt;
}

/// <summary>Converts every figure and line with the snapshot's rates (through USD) and adds them up.</summary>
public static class SnapshotValuation
{
    public static SnapshotTotals? In(Snapshot snapshot, ValuationUnit unit, IReadOnlyDictionary<AssetId, Asset> assets)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return In(unit, snapshot.Rates, snapshot.Accounts, snapshot.Lines, assets);
    }

    /// <summary>The totals in <paramref name="unit"/>; null when the unit or a figure's unit has no rate.</summary>
    public static SnapshotTotals? In(ValuationUnit unit, RateTable rates, IReadOnlyList<SnapshotAccountLine> accounts,
        IReadOnlyList<SnapshotDebtLine> lines, IReadOnlyDictionary<AssetId, Asset> assets)
    {
        ArgumentNullException.ThrowIfNull(rates);
        ArgumentNullException.ThrowIfNull(accounts);
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(assets);
        if (!rates.Has(unit) || SnapshotRules.FigureUnits(assets, accounts, lines).Any(u => !rates.Has(u)))
        {
            return null;
        }

        var sums = new decimal[4];
        foreach (var line in accounts)
        {
            var asset = assets[line.Account];
            sums[(int)SnapshotRules.SubtotalOf(asset.Kind)] += rates.Convert(line.Amount, SnapshotRules.UnitOf(asset, line), unit);
        }

        var debt = 0m;
        foreach (var line in lines)
        {
            var amount = rates.Convert(line.Amount.Amount, ValuationUnit.Of(line.Amount.Currency), unit);
            if (line.Side == DebtSide.Receivable)
            {
                sums[(int)Subtotal.Receivables] += amount;
            }
            else
            {
                debt += amount;
            }
        }

        return new SnapshotTotals(unit, sums[(int)Subtotal.MoneyAssets], sums[(int)Subtotal.Investments], sums[(int)Subtotal.Valuables],
            sums[(int)Subtotal.Receivables], debt);
    }
}
```

- [ ] **Step 4: Run tests to verify they pass**

Run: `dotnet test --project tests/HomeCoffer.Domain.Tests`
Expected: PASS.

- [ ] **Step 5: Commit**

```bash
git add src/HomeCoffer.Domain/Snapshots tests/HomeCoffer.Domain.Tests/Snapshots
git commit -m "Add the snapshot model, its rules and its valuation"
```

---

### Task 4: Debt and receivable lines as of a date

**Files:**
- Modify: `src/HomeCoffer.Domain/Debts/DebtPlan.cs` (`DebtState`)
- Create: `src/HomeCoffer.Domain/Snapshots/SnapshotDebts.cs`
- Test: `tests/HomeCoffer.Domain.Tests/Snapshots/SnapshotDebtsTests.cs`

**Interfaces:**
- Consumes: `SnapshotDebtLine`, `DebtSide`, `DebtSource` (Task 3); `LoanState` (`Loan`, `Principals`, `Payoff`), `Card` (`IsActiveIn`), `Statement`, `DebtState`, `Item`, `CellRecord`, `CellEvaluator.Evaluate`.
- Produces:
  - `DebtState.Increases` — the record's own increases, by date.
  - `SnapshotSources(IReadOnlyList<LoanState> Loans, IReadOnlyList<Card> Cards, IReadOnlyList<Statement> Statements, IReadOnlyList<DebtState> Debts, IReadOnlyList<Item> Items, IReadOnlyList<CellRecord> Records)` with `SnapshotSources.None`. `Records` must hold the realized cells of items and cards (other cells are ignored).
  - `SnapshotDebts.Compute(SnapshotSources sources, DateOnly date, PeriodCalendar calendar)` → `IReadOnlyList<SnapshotDebtLine>` (new ids, not corrected; loans, then cards, then personal records, then overdue lines per currency; zero amounts left out).
  - `SnapshotDebts.Merge(IReadOnlyList<SnapshotDebtLine> current, IReadOnlyList<SnapshotDebtLine> computed)` → corrected lines of `current`, then computed lines whose `Key` no corrected line has.

- [ ] **Step 1: Write the failing test**

Create `tests/HomeCoffer.Domain.Tests/Snapshots/SnapshotDebtsTests.cs`:

```csharp
using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Debts;
using HomeCoffer.Domain.Loans;
using HomeCoffer.Domain.Snapshots;
using HomeCoffer.Domain.Tracking;
using static HomeCoffer.Domain.Tests.Snapshots.SnapshotFixture;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Snapshots;

public sealed class SnapshotDebtsTests
{
    private static IReadOnlyList<SnapshotDebtLine> Compute(SnapshotSources sources, DateOnly date) =>
        SnapshotDebts.Compute(sources, date, Calendar);

    [Fact]
    public void A_loan_counts_its_latest_principal_up_to_the_date()
    {
        var loan = Loans.LoanFixture.NewLoan();
        var state = Loans.LoanFixture.State(loan, principals:
        [
            Loans.LoanFixture.Principal(loan, D(2026, 1, 1), 280000),
            Loans.LoanFixture.Principal(loan, D(2026, 5, 10), 250000, PrincipalSource.Manual),
        ]);
        var sources = SnapshotSources.None with { Loans = [state] };

        var line = Assert.Single(Compute(sources, D(2026, 6, 10)));
        Assert.Equal((DebtSide.Debt, DebtSource.Loan, loan.Id.Value, "Home loan", TL(250000), false),
            (line.Side, line.Source, line.SourceId, line.Name, line.Amount, line.Corrected));
        Assert.Equal(TL(280000), Assert.Single(Compute(sources, D(2026, 4, 1))).Amount);
        Assert.Empty(Compute(sources, D(2025, 12, 31)));
    }

    [Fact]
    public void A_paid_off_loan_is_left_out()
    {
        var loan = Loans.LoanFixture.NewLoan();
        var state = Loans.LoanFixture.State(loan,
            payments: [new LoanPayment(Guid.NewGuid(), loan.Id, LoanPaymentKind.Payoff, D(2026, 3, 1), TL(270000))]);

        Assert.Empty(Compute(SnapshotSources.None with { Loans = [state] }, D(2026, 6, 10)));
    }

    [Fact]
    public void A_card_counts_what_is_left_of_its_latest_statement()
    {
        var card = Cards.CardFixture.NewCard();
        var sources = SnapshotSources.None with
        {
            Cards = [card],
            Statements =
            [
                new Statement(card.Id, M(2026, 1), TL(11800)), new Statement(card.Id, M(2026, 5), TL(12000)),
                new Statement(card.Id, M(2026, 6), TL(9000)), new Statement(card.Id, M(2026, 7), TL(5000)),
            ],
            Records = [Cards.CardFixture.Paid(card, M(2026, 5), TL(12000), TL(12000))], // paid on 1 May
        };

        var june = Assert.Single(Compute(sources, D(2026, 6, 10)));
        Assert.Equal((DebtSource.Card, card.Id.Value, "Card", TL(9000)), (june.Source, june.SourceId, june.Name, june.Amount));
        Assert.Empty(Compute(sources, D(2026, 5, 20)));
        Assert.Equal(TL(11800), Assert.Single(Compute(sources, D(2026, 4, 30))).Amount);
    }

    [Fact]
    public void A_personal_debt_counts_increases_and_payments_up_to_the_date()
    {
        var debt = Debts.DebtFixture.NewDebt(total: 12000);
        var receivable = Debts.DebtFixture.NewDebt(total: 4000, start: M(2026, 7), direction: DebtDirection.Receivable);
        var lent = Debts.DebtFixture.NewDebt(total: 2500, direction: DebtDirection.Receivable);
        var state = DebtState.Of(debt, [new DebtIncrease(Guid.NewGuid(), debt.Id, D(2026, 3, 1), TL(3000))],
            [Debts.DebtFixture.Paid(debt, M(2026, 2), TL(5000)), Debts.DebtFixture.Paid(debt, M(2026, 6), TL(2000))]);
        var sources = SnapshotSources.None with { Debts = [state, DebtState.Of(receivable, [], []), DebtState.Of(lent, [], [])] };

        var lines = Compute(sources, D(2026, 6, 10));

        Assert.Equal(2, lines.Count);
        Assert.Equal((DebtSide.Debt, DebtSource.PersonalDebt, "Brother", TL(8000)), (lines[0].Side, lines[0].Source, lines[0].Name, lines[0].Amount));
        Assert.Equal((DebtSide.Receivable, TL(2500)), (lines[1].Side, lines[1].Amount));
        Assert.Equal(TL(7000), Compute(sources, D(2026, 2, 15))[0].Amount);
    }

    [Fact]
    public void Overdue_expenses_of_the_year_make_one_line_per_currency()
    {
        var electricity = Monthly("Electricity", ItemKind.Expense, TL(900), dueDay: 5);
        var streaming = Monthly("Streaming", ItemKind.Expense, Dollars(15), dueDay: 20);
        var salary = Monthly("Salary", ItemKind.Income, TL(50000), dueDay: 1);
        var records = Enumerable.Range(1, 4)
            .Select(m => CellRecord.Realized(electricity, M(2026, m), TL(900), D(2026, m, 5), Calendar))
            .Concat(Enumerable.Range(1, 5).Select(m => CellRecord.Realized(streaming, M(2026, m), Dollars(15), D(2026, m, 20), Calendar)))
            .Append(CellRecord.Realized(electricity, M(2026, 6), TL(900), D(2026, 6, 12), Calendar)) // paid after the snapshot
            .ToArray();
        var sources = SnapshotSources.None with { Items = [electricity, streaming, salary], Records = records };

        var line = Assert.Single(Compute(sources, D(2026, 6, 10)));

        Assert.Equal((DebtSide.Debt, DebtSource.Overdue, (Guid?)null, (string?)null, TL(1800)),
            (line.Side, line.Source, line.SourceId, line.Name, line.Amount)); // May and June electricity
        Assert.Equal(Dollars(15), Compute(sources, D(2026, 6, 21)).Single(l => l.Amount.Currency == Usd).Amount);
    }

    [Fact]
    public void Merging_keeps_corrected_lines_and_takes_the_rest_from_the_new_date()
    {
        var loanId = Guid.NewGuid();
        var cardId = Guid.NewGuid();
        var corrected = Debt("Home loan", 240000, DebtSource.Loan, loanId, corrected: true);
        var old = Debt("Card", 9000, DebtSource.Card, cardId);
        var newLoan = Debt("Home loan", 250000, DebtSource.Loan, loanId);
        var newCard = Debt("Card", 4000, DebtSource.Card, cardId);

        var merged = SnapshotDebts.Merge([corrected, old], [newLoan, newCard]);

        Assert.Equal([corrected, newCard], merged);
    }
}
```

- [ ] **Step 2: Run test to verify it fails**

Run: `dotnet test --project tests/HomeCoffer.Domain.Tests`
Expected: build FAIL — `SnapshotSources` and `SnapshotDebts` do not exist.

- [ ] **Step 3: Write the implementation**

In `src/HomeCoffer.Domain/Debts/DebtPlan.cs`, give `DebtState` its increases:

```csharp
    private DebtState(PersonalDebt debt, Money total, Money paid, IReadOnlyList<DebtIncrease> increases,
        IReadOnlyDictionary<BudgetMonth, CellRecord> records)
    {
        Debt = debt;
        Total = total;
        Paid = paid;
        Increases = increases;
        Records = records;
    }
```

add after `Paid`:

```csharp
    /// <summary>This record's increases, by date.</summary>
    public IReadOnlyList<DebtIncrease> Increases { get; }
```

and in `Of` replace the last three lines (`added`, `paid`, `return`) with:

```csharp
        var ownIncreases = increases.Where(i => i.Debt == debt.Id).OrderBy(i => i.Date).ToArray();
        var added = Money.Sum(ownIncreases.Select(i => i.Amount), debt.Currency);
        var paid = Money.Sum(own.Values.Select(r => r.Actual), debt.Currency);
        return new DebtState(debt, debt.Total + added, paid, ownIncreases, own);
```

Create `src/HomeCoffer.Domain/Snapshots/SnapshotDebts.cs`:

```csharp
using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Debts;
using HomeCoffer.Domain.Loans;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.Domain.Snapshots;

/// <summary>What a snapshot's debt and receivable lines are computed from. <see cref="Records"/> holds realized item and card cells.</summary>
public sealed record SnapshotSources(IReadOnlyList<LoanState> Loans, IReadOnlyList<Card> Cards, IReadOnlyList<Statement> Statements,
    IReadOnlyList<DebtState> Debts, IReadOnlyList<Item> Items, IReadOnlyList<CellRecord> Records)
{
    public static SnapshotSources None { get; } = new([], [], [], [], [], []);
}

/// <summary>
/// The real obligations and claims on a date: remaining loan principals, what is left of each card's latest statement,
/// personal debts and receivables, and overdue expenses. Future planned expenses and potential spending are not debts.
/// </summary>
public static class SnapshotDebts
{
    public static IReadOnlyList<SnapshotDebtLine> Compute(SnapshotSources sources, DateOnly date, PeriodCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(calendar);
        var month = calendar.MonthOf(date);
        var records = sources.Records.ToDictionary(r => (r.Line, r.Month));
        var lines = new List<SnapshotDebtLine>();

        // Loans: the principal the bank gave last, unless paid off by then.
        foreach (var state in sources.Loans)
        {
            if (state.Payoff is { } payoff && payoff.Date <= date)
            {
                continue;
            }

            if (state.Principals.LastOrDefault(p => p.Date <= date) is { Amount.Amount: > 0 } principal)
            {
                lines.Add(Line(DebtSide.Debt, DebtSource.Loan, state.Loan.Id.Value, state.Loan.Name, principal.Amount));
            }
        }

        // Cards: a later statement already includes an unpaid earlier one, so only the latest one up to this month counts.
        foreach (var card in sources.Cards)
        {
            var statement = sources.Statements.Where(s => s.Card == card.Id && s.Month <= month && card.IsActiveIn(s.Month)).MaxBy(s => s.Month);
            if (statement is null)
            {
                continue;
            }

            var left = statement.Amount.Amount - PaidBy(records.GetValueOrDefault(((LineId)card.Id, statement.Month)), date);
            if (left > 0)
            {
                lines.Add(Line(DebtSide.Debt, DebtSource.Card, card.Id.Value, card.Name, new Money(left, card.Currency)));
            }
        }

        // Personal debts and receivables: from their start month, with increases and payments dated up to the snapshot.
        foreach (var state in sources.Debts)
        {
            var debt = state.Debt;
            if (month < debt.StartMonth)
            {
                continue;
            }

            var increased = state.Increases.Where(i => i.Date <= date).Sum(i => i.Amount.Amount);
            var paid = state.Records.Values.Sum(r => PaidBy(r, date));
            var left = debt.StartRemaining.Amount + increased - paid;
            if (left > 0)
            {
                var side = debt.Direction == DebtDirection.Debt ? DebtSide.Debt : DebtSide.Receivable;
                lines.Add(Line(side, DebtSource.PersonalDebt, debt.Id.Value, debt.Counterparty, new Money(left, debt.Currency)));
            }
        }

        // Overdue expenses of the snapshot's budget year, one line per currency. A cell paid after the date was still overdue.
        var overdue = new List<Money>();
        for (var m = calendar.YearOf(month).First; m <= month; m = m.Next())
        {
            foreach (var item in sources.Items.Where(i => i.Kind == ItemKind.Expense))
            {
                if (records.GetValueOrDefault(((LineId)item.Id, m)) is { } record && record.SubEntries.Any(e => e.Date <= date))
                {
                    continue;
                }

                var cell = CellEvaluator.Evaluate(item, m, null, date, calendar);
                if (cell.Status == CellStatus.Overdue && cell.Planned is { } planned)
                {
                    overdue.Add(planned);
                }
            }
        }

        foreach (var group in overdue.GroupBy(m => m.Currency))
        {
            lines.Add(new SnapshotDebtLine(Guid.NewGuid(), DebtSide.Debt, DebtSource.Overdue, null, null, Money.Sum(group, group.Key)));
        }

        return lines;
    }

    /// <summary>After a date change: corrected lines stay; computed lines replace the rest, unless a corrected line has their source.</summary>
    public static IReadOnlyList<SnapshotDebtLine> Merge(IReadOnlyList<SnapshotDebtLine> current, IReadOnlyList<SnapshotDebtLine> computed)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(computed);
        var corrected = current.Where(l => l.Corrected).ToArray();
        var kept = corrected.Select(l => l.Key).ToHashSet();
        return [.. corrected, .. computed.Where(l => !kept.Contains(l.Key))];
    }

    private static SnapshotDebtLine Line(DebtSide side, DebtSource source, Guid sourceId, string name, Money amount) =>
        new(Guid.NewGuid(), side, source, sourceId, name, amount);

    /// <summary>What was paid into the cell by <paramref name="date"/>.</summary>
    private static decimal PaidBy(CellRecord? record, DateOnly date) =>
        record?.SubEntries.Where(e => e.Date <= date).Sum(e => e.Amount.Amount) ?? 0m;
}
```

- [ ] **Step 4: Run tests to verify they pass**

Run: `dotnet test --project tests/HomeCoffer.Domain.Tests`
Expected: PASS (the existing debt tests still pass: `DebtState` only gained a property).

- [ ] **Step 5: Commit**

```bash
git add src/HomeCoffer.Domain/Debts/DebtPlan.cs src/HomeCoffer.Domain/Snapshots/SnapshotDebts.cs tests/HomeCoffer.Domain.Tests/Snapshots/SnapshotDebtsTests.cs
git commit -m "Compute a snapshot's debts and receivables as of its date"
```

---

### Task 5: Prefill and snapshot checks

**Files:**
- Create: `src/HomeCoffer.Domain/Snapshots/SnapshotPrefill.cs`
- Create: `src/HomeCoffer.Domain/Snapshots/SnapshotChecks.cs`
- Test: `tests/HomeCoffer.Domain.Tests/Snapshots/SnapshotPrefillTests.cs`
- Test: `tests/HomeCoffer.Domain.Tests/Snapshots/SnapshotChecksTests.cs`

**Interfaces:**
- Consumes: `Snapshot`, `SnapshotAccountLine`, `SnapshotRules.AsOf / IsEligible / FigureUnits` (Task 3); `RateTable` (Task 2).
- Produces:
  - `SnapshotPrefill.Account(AssetState state, DateOnly date, IEnumerable<Snapshot> snapshots)` → `SnapshotAccountLine?`: the figure of the latest snapshot dated before `date` that counts the account; else metal and currency: quantity on the date; valued kinds: their worth on the date (latest value record on or before it, else remaining cost) with its currency; cash and bank: null.
  - `SnapshotPrefill.Rates(DateOnly date, IEnumerable<Snapshot> snapshots)` → `IReadOnlyDictionary<ValuationUnit, decimal>` (USD per unit, each from the latest snapshot dated before `date` that has it).
  - `enum SnapshotProblem { InFuture, DateTaken, UnknownAccount, DuplicateAccount, NotEligible, Negative, CurrencyMismatch, RateMissing }`.
  - `SnapshotChecks.Problem(Snapshot snapshot, DateOnly today, IEnumerable<DateOnly> otherDates, IReadOnlyDictionary<AssetId, AssetState> accounts)` → `SnapshotProblem?`.
  - `SnapshotRefusedException(SnapshotProblem problem, string message)` with `Problem` (plus the three standard constructors).

- [ ] **Step 1: Write the failing tests**

Create `tests/HomeCoffer.Domain.Tests/Snapshots/SnapshotPrefillTests.cs`:

```csharp
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Snapshots;
using static HomeCoffer.Domain.Tests.Assets.AssetFixture;
using static HomeCoffer.Domain.Tests.Snapshots.SnapshotFixture;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Snapshots;

public sealed class SnapshotPrefillTests
{
    [Fact]
    public void An_account_starts_with_its_figure_in_the_latest_earlier_snapshot()
    {
        var wallet = Wallet();
        Snapshot[] snapshots =
        [
            Snap(D(2026, 4, 1), new SnapshotAccountLine(wallet.Id, 1500)),
            Snap(D(2026, 5, 1), new SnapshotAccountLine(wallet.Id, 2000)),
            Snap(D(2026, 7, 1), new SnapshotAccountLine(wallet.Id, 9999)),
        ];

        Assert.Equal(new SnapshotAccountLine(wallet.Id, 2000), SnapshotPrefill.Account(State(wallet), D(2026, 6, 10), snapshots));
        Assert.Equal(new SnapshotAccountLine(wallet.Id, 1500), SnapshotPrefill.Account(State(wallet), D(2026, 5, 1), snapshots));
    }

    [Fact]
    public void An_account_counted_for_the_first_time_starts_from_its_trades_and_values()
    {
        var gold = Gold(new StartPosition(20, 60000, D(2025, 6, 1)));
        var car = Car(new StartPosition(1, 500000, D(2025, 1, 1)));
        var funds = Funds();
        var date = D(2026, 6, 10);

        Assert.Equal(new SnapshotAccountLine(gold.Id, 25), SnapshotPrefill.Account(State(gold, Buy(gold, D(2026, 1, 5), 5, 17500)), date, []));
        Assert.Equal(new SnapshotAccountLine(car.Id, 500000, Try), SnapshotPrefill.Account(State(car), date, []));
        Assert.Equal(new SnapshotAccountLine(car.Id, 480000, Try),
            SnapshotPrefill.Account(State(car, [], [Value(car, D(2026, 5, 1), 480000), Value(car, D(2026, 7, 1), 1)]), date, []));
        Assert.Equal(new SnapshotAccountLine(funds.Id, 900, Usd),
            SnapshotPrefill.Account(State(funds, [Buy(funds, D(2026, 1, 5), 10, 30000)], [Value(funds, D(2026, 5, 1), 900, Usd)]), date, []));
        Assert.Null(SnapshotPrefill.Account(State(Wallet()), date, []));
    }

    [Fact]
    public void Rates_come_from_the_latest_earlier_snapshot_that_has_them()
    {
        var euro = ValuationUnit.Parse("EUR");
        var older = Snap(D(2026, 4, 1)) with { Rates = new RateTable(new Dictionary<ValuationUnit, decimal> { [Lira] = 0.03m, [euro] = 1.1m }) };
        var newer = Snap(D(2026, 5, 1)) with { Rates = new RateTable(new Dictionary<ValuationUnit, decimal> { [Lira] = 0.025m }) };
        var later = Snap(D(2026, 7, 1)) with { Rates = new RateTable(new Dictionary<ValuationUnit, decimal> { [Lira] = 0.02m }) };

        var rates = SnapshotPrefill.Rates(D(2026, 6, 10), [later, newer, older]);

        Assert.Equal(0.025m, rates[Lira]);
        Assert.Equal(1.1m, rates[euro]);
        Assert.Equal(2, rates.Count);
    }
}
```

Create `tests/HomeCoffer.Domain.Tests/Snapshots/SnapshotChecksTests.cs`:

```csharp
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Snapshots;
using static HomeCoffer.Domain.Tests.Assets.AssetFixture;
using static HomeCoffer.Domain.Tests.Snapshots.SnapshotFixture;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Snapshots;

public sealed class SnapshotChecksTests
{
    private static readonly DateOnly Date = D(2026, 6, 1);
    private readonly Asset _wallet = Wallet();
    private readonly Asset _bank = Bank();
    private readonly Asset _car = Car(new StartPosition(1, 500000, D(2025, 1, 1)));
    private readonly Asset _gold = Gold(new StartPosition(20, 60000, D(2026, 6, 5)));

    private Dictionary<AssetId, AssetState> Accounts() =>
        new[] { _wallet, _bank, _car, _gold }.ToDictionary(a => a.Id, a => State(a));

    private SnapshotProblem? Problem(Snapshot snapshot, params DateOnly[] others) =>
        SnapshotChecks.Problem(snapshot, Assets.AssetFixture.Today, others, Accounts());

    [Fact]
    public void A_valid_snapshot_has_no_problem()
    {
        var snapshot = Snap(Date, new SnapshotAccountLine(_wallet.Id, 2000), new SnapshotAccountLine(_bank.Id, -500),
            new SnapshotAccountLine(_car.Id, 480000, Try));

        Assert.Null(Problem(snapshot, D(2026, 5, 1)));
    }

    [Fact]
    public void Dates_must_be_past_and_free()
    {
        Assert.Equal(SnapshotProblem.InFuture, Problem(Snap(Assets.AssetFixture.Today.AddDays(1))));
        Assert.Equal(SnapshotProblem.DateTaken, Problem(Snap(Date), Date));
    }

    [Fact]
    public void Every_account_must_be_known_once_and_counted_on_the_date()
    {
        Assert.Equal(SnapshotProblem.UnknownAccount, Problem(Snap(Date, new SnapshotAccountLine(AssetId.New(), 1))));
        Assert.Equal(SnapshotProblem.DuplicateAccount,
            Problem(Snap(Date, new SnapshotAccountLine(_wallet.Id, 1), new SnapshotAccountLine(_wallet.Id, 2))));
        Assert.Equal(SnapshotProblem.NotEligible, Problem(Snap(Date, new SnapshotAccountLine(_gold.Id, 20))));
    }

    [Fact]
    public void Figures_are_not_negative_except_a_bank_balance_and_valued_kinds_name_a_currency()
    {
        Assert.Equal(SnapshotProblem.Negative, Problem(Snap(Date, new SnapshotAccountLine(_wallet.Id, -1))));
        Assert.Equal(SnapshotProblem.CurrencyMismatch, Problem(Snap(Date, new SnapshotAccountLine(_car.Id, 1))));
        Assert.Equal(SnapshotProblem.CurrencyMismatch, Problem(Snap(Date, new SnapshotAccountLine(_wallet.Id, 1, Try))));
    }

    [Fact]
    public void Every_figure_unit_needs_a_rate()
    {
        var snapshot = Snap(Date, new SnapshotAccountLine(_car.Id, 9000, Currency("EUR")));

        Assert.Equal(SnapshotProblem.RateMissing, Problem(snapshot));
        Assert.Equal(SnapshotProblem.RateMissing, Problem(Snap(Date) with { Lines = [Debt("Loan", 1)], Rates = RateTable.Empty }));
    }

    private static global::HomeCoffer.Domain.Monetary.Currency Currency(string code) =>
        global::HomeCoffer.Domain.Monetary.Currency.Parse(code);
}
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `dotnet test --project tests/HomeCoffer.Domain.Tests`
Expected: build FAIL — `SnapshotPrefill`, `SnapshotChecks`, `SnapshotProblem` do not exist.

- [ ] **Step 3: Write the implementation**

Create `src/HomeCoffer.Domain/Snapshots/SnapshotPrefill.cs`:

```csharp
using HomeCoffer.Domain.Assets;

namespace HomeCoffer.Domain.Snapshots;

/// <summary>What a new snapshot starts with, so the user only corrects what changed.</summary>
public static class SnapshotPrefill
{
    /// <summary>
    /// The figure of the latest snapshot before <paramref name="date"/> that counts the account. Never counted: metal and
    /// currency start from the quantity held on the date, valued kinds from their worth then (latest value record, else
    /// remaining cost), cash and bank from nothing (null).
    /// </summary>
    public static SnapshotAccountLine? Account(AssetState state, DateOnly date, IEnumerable<Snapshot> snapshots)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(snapshots);
        var asset = state.Asset;
        var previous = snapshots.Where(s => s.Date < date)
            .OrderByDescending(s => s.Date)
            .Select(s => s.Accounts.FirstOrDefault(l => l.Account == asset.Id))
            .FirstOrDefault(l => l is not null);
        if (previous is not null)
        {
            return previous;
        }

        if (asset.Kind.IsBalance())
        {
            return null;
        }

        var position = AssetLedger.Position(SnapshotRules.AsOf(state, date));
        if (!asset.Kind.IsValued())
        {
            return new SnapshotAccountLine(asset.Id, position.Quantity);
        }

        var worth = position.Worth;
        return new SnapshotAccountLine(asset.Id, worth.Amount, worth.Currency);
    }

    /// <summary>USD per unit, each from the latest snapshot before <paramref name="date"/> that has a rate for it.</summary>
    public static IReadOnlyDictionary<ValuationUnit, decimal> Rates(DateOnly date, IEnumerable<Snapshot> snapshots)
    {
        ArgumentNullException.ThrowIfNull(snapshots);
        var rates = new Dictionary<ValuationUnit, decimal>();
        foreach (var snapshot in snapshots.Where(s => s.Date < date).OrderBy(s => s.Date))
        {
            foreach (var (unit, rate) in snapshot.Rates.UsdPerUnit)
            {
                rates[unit] = rate;
            }
        }

        return rates;
    }
}
```

Create `src/HomeCoffer.Domain/Snapshots/SnapshotChecks.cs`:

```csharp
using HomeCoffer.Domain.Assets;

namespace HomeCoffer.Domain.Snapshots;

public enum SnapshotProblem
{
    /// <summary>Dated after today.</summary>
    InFuture,

    /// <summary>Another snapshot has this date.</summary>
    DateTaken,

    UnknownAccount,

    /// <summary>An account appears twice.</summary>
    DuplicateAccount,

    /// <summary>The account had not started or was closed on the snapshot date.</summary>
    NotEligible,

    /// <summary>A figure below zero on an account other than a bank account.</summary>
    Negative,

    /// <summary>A valued account without a currency, or another account with one.</summary>
    CurrencyMismatch,

    /// <summary>A unit used by a figure or a line has no rate.</summary>
    RateMissing,
}

/// <summary>The rules every saved snapshot keeps; the dialog and the store both run them.</summary>
public static class SnapshotChecks
{
    /// <summary>The first rule the snapshot breaks, or null. <paramref name="otherDates"/> are the dates of the other snapshots.</summary>
    public static SnapshotProblem? Problem(Snapshot snapshot, DateOnly today, IEnumerable<DateOnly> otherDates,
        IReadOnlyDictionary<AssetId, AssetState> accounts)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(otherDates);
        ArgumentNullException.ThrowIfNull(accounts);
        if (snapshot.Date > today)
        {
            return SnapshotProblem.InFuture;
        }

        if (otherDates.Contains(snapshot.Date))
        {
            return SnapshotProblem.DateTaken;
        }

        var seen = new HashSet<AssetId>();
        foreach (var line in snapshot.Accounts)
        {
            if (!accounts.TryGetValue(line.Account, out var state))
            {
                return SnapshotProblem.UnknownAccount;
            }

            if (!seen.Add(line.Account))
            {
                return SnapshotProblem.DuplicateAccount;
            }

            if (!SnapshotRules.IsEligible(state, snapshot.Date))
            {
                return SnapshotProblem.NotEligible;
            }

            var kind = state.Asset.Kind;
            if (line.Amount < 0 && kind != AssetKind.BankAccount)
            {
                return SnapshotProblem.Negative;
            }

            if (kind.IsValued() != (line.Currency is not null))
            {
                return SnapshotProblem.CurrencyMismatch;
            }
        }

        var assets = accounts.ToDictionary(p => p.Key, p => p.Value.Asset);
        return SnapshotRules.FigureUnits(assets, snapshot.Accounts, snapshot.Lines).Any(u => !snapshot.Rates.Has(u))
            ? SnapshotProblem.RateMissing
            : null;
    }
}

/// <summary>The store refuses a snapshot write; <see cref="Problem"/> says why, so the dialog can show the reason.</summary>
public sealed class SnapshotRefusedException : InvalidOperationException
{
    public SnapshotRefusedException()
    {
    }

    public SnapshotRefusedException(string message)
        : base(message)
    {
    }

    public SnapshotRefusedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public SnapshotRefusedException(SnapshotProblem problem, string message)
        : base(message) => Problem = problem;

    public SnapshotProblem Problem { get; }
}
```

- [ ] **Step 4: Run tests to verify they pass**

Run: `dotnet test --project tests/HomeCoffer.Domain.Tests`
Expected: PASS.

- [ ] **Step 5: Commit**

```bash
git add src/HomeCoffer.Domain/Snapshots tests/HomeCoffer.Domain.Tests/Snapshots
git commit -m "Prefill new snapshots and check the snapshot rules"
```

---

### Task 6: Schema version 6, unit settings, close and reopen

**Files:**
- Modify: `src/HomeCoffer.Data/Migrations.cs`
- Modify: `src/HomeCoffer.Data/BudgetStore.cs`
- Modify: `src/HomeCoffer.Data/BudgetStore.Assets.cs`
- Modify: `tests/HomeCoffer.Data.Tests/BudgetDatabaseTests.cs`, `tests/HomeCoffer.Data.Tests/MigrationTests.cs`
- Test: `tests/HomeCoffer.Data.Tests/UnitSettingsStorageTests.cs`
- Test: `tests/HomeCoffer.Data.Tests/BalanceAccountStorageTests.cs`

**Interfaces:**
- Consumes: `ValuationUnit` (Task 2); `Asset.CloseDate`, `AssetKinds.IsBalance`, `AssetProblem.NotTraded` (Task 1).
- Produces:
  - Migration 6: `asset_accounts.close_date`; tables `snapshots`, `snapshot_rates`, `snapshot_accounts` (with `seq`), `snapshot_lines`.
  - `BudgetStore.MainCurrency` (`Currency?`), `BudgetStore.ValuationUnits` (`IReadOnlyList<ValuationUnit>?`), `BudgetStore.SaveUnitSettings(Currency main, IReadOnlyList<ValuationUnit> units)` (one `SettingsChanged` row; throws `ArgumentException` when the units leave out the main currency or repeat a unit).
  - `LoadPeriodSettings` reads only its own two keys (other settings are text).
  - Asset rows store `close_date`; `UpdateAsset` keeps a balance account's close date.
  - `BudgetStore.CloseAsset(AssetId id, DateOnly date)` (`AssetClosed`; `InvalidOperationException` for a kind other than cash or bank or an already closed account; `AssetRefusedException(InFuture)` for a future date) and `BudgetStore.ReopenAsset(AssetId id)` (`AssetReopened`; nothing happens when the account is open).

- [ ] **Step 1: Write the failing tests**

In `tests/HomeCoffer.Data.Tests/BudgetDatabaseTests.cs` change `Assert.Equal(5, BudgetDatabase.LatestVersion);` to `Assert.Equal(6, …)` and `Assert.Equal(5L, database.Scalar("PRAGMA user_version;"));` to `6L`. In `tests/HomeCoffer.Data.Tests/MigrationTests.cs` change the four `Assert.Equal(5L, database.Scalar("PRAGMA user_version;"));` to `Assert.Equal(6L, …)`, and add before `private static void Exec`:

```csharp
    [Fact]
    public void Version_5_assets_survive_the_migration_to_version_6()
    {
        var gold = Guid.NewGuid();
        Directory.CreateDirectory(_folder);
        using (var raw = new SqliteConnection($"Data Source={DbPath};Pooling=False"))
        {
            raw.Open();
            Exec(raw, "PRAGMA foreign_keys = ON;");
            for (var i = 0; i < 5; i++)
            {
                Exec(raw, Migrations.Scripts[i]);
            }

            Exec(raw, "PRAGMA user_version = 5;");
            Exec(raw, $"""
                INSERT INTO asset_accounts (id, name, kind, held_currency, cost_currency, start_quantity, start_value, start_date, sort_order)
                VALUES ('{gold}', 'Gold', 'Metal', NULL, 'TRY', '20', '60000', '2025-06-01', 1);
                """);
        }

        using var database = BudgetDatabase.OpenFile(DbPath);
        var store = NewStore(database);

        Assert.Equal(6L, database.Scalar("PRAGMA user_version;"));
        var state = Assert.Single(store.LoadAssetStates());
        Assert.Equal(gold, state.Asset.Id.Value);
        Assert.Null(state.Asset.CloseDate);
        Assert.Equal(0L, database.Scalar("SELECT COUNT(*) FROM snapshots;"));
        Assert.Equal(0L, database.Scalar("SELECT COUNT(*) FROM pragma_foreign_key_check;"));
    }
```

Create `tests/HomeCoffer.Data.Tests/UnitSettingsStorageTests.cs`:

```csharp
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Snapshots;
using static HomeCoffer.Data.Tests.StoreFixture;

namespace HomeCoffer.Data.Tests;

public sealed class UnitSettingsStorageTests : IDisposable
{
    private readonly BudgetDatabase _database = BudgetDatabase.OpenInMemory();
    private readonly BudgetStore _store;

    public UnitSettingsStorageTests() => _store = NewStore(_database);

    public void Dispose() => _database.Dispose();

    [Fact]
    public void Unit_settings_are_empty_until_saved()
    {
        Assert.Null(_store.MainCurrency);
        Assert.Null(_store.ValuationUnits);
    }

    [Fact]
    public void Unit_settings_round_trip_in_one_change()
    {
        ValuationUnit[] units = [ValuationUnit.Of(Try), ValuationUnit.Usd, ValuationUnit.GoldGram];

        _store.SaveUnitSettings(Try, units);

        Assert.Equal(Try, _store.MainCurrency);
        Assert.Equal(units, _store.ValuationUnits);
        var log = Assert.Single(Log(_database));
        Assert.Equal("SettingsChanged", log.Kind);
        Assert.Contains("\"valuationUnits\":\"TRY,USD,XAU-g\"", log.Payload, StringComparison.Ordinal);
    }

    [Fact]
    public void The_main_currency_must_be_a_valuation_unit_and_units_cannot_repeat()
    {
        Assert.Throws<ArgumentException>(() => _store.SaveUnitSettings(Try, [ValuationUnit.Usd]));
        Assert.Throws<ArgumentException>(() => _store.SaveUnitSettings(Try, [ValuationUnit.Of(Try), ValuationUnit.Of(Try)]));
        Assert.Empty(Log(_database));
    }

    [Fact]
    public void Period_settings_still_load_next_to_text_settings()
    {
        _store.SavePeriodSettings(new PeriodSettings(25, 4));
        _store.SaveUnitSettings(Usd, [ValuationUnit.Usd]);

        var reopened = NewStore(_database);

        Assert.Equal(new PeriodSettings(25, 4), reopened.LoadPeriodSettings());
        Assert.Equal(Usd, reopened.MainCurrency);
    }
}
```

Create `tests/HomeCoffer.Data.Tests/BalanceAccountStorageTests.cs`:

```csharp
using HomeCoffer.Domain.Assets;
using static HomeCoffer.Data.Tests.StoreFixture;

namespace HomeCoffer.Data.Tests;

public sealed class BalanceAccountStorageTests : IDisposable
{
    private readonly BudgetDatabase _database = BudgetDatabase.OpenInMemory();
    private readonly BudgetStore _store;

    public BalanceAccountStorageTests() => _store = NewStore(_database);

    public void Dispose() => _database.Dispose();

    internal static Asset Wallet() => new(AssetId.New(), "Wallet", AssetKind.Cash, Try, Try);

    [Fact]
    public void A_cash_account_round_trips()
    {
        var wallet = Wallet();

        _store.AddAsset(wallet);

        Assert.Equal(wallet, Assert.Single(_store.LoadAssetStates()).Asset);
    }

    [Fact]
    public void A_cash_account_closes_and_reopens()
    {
        var wallet = Wallet();
        _store.AddAsset(wallet);

        _store.CloseAsset(wallet.Id, D(2026, 5, 31));

        Assert.Equal(D(2026, 5, 31), _store.LoadAssetState(wallet.Id).Asset.CloseDate);
        Assert.Equal("AssetClosed", Log(_database)[^1].Kind);
        Assert.Throws<InvalidOperationException>(() => _store.CloseAsset(wallet.Id, D(2026, 6, 1)));

        _store.ReopenAsset(wallet.Id);

        Assert.Null(_store.LoadAssetState(wallet.Id).Asset.CloseDate);
        Assert.Equal("AssetReopened", Log(_database)[^1].Kind);
        var rows = Log(_database).Count;
        _store.ReopenAsset(wallet.Id);
        Assert.Equal(rows, Log(_database).Count);
    }

    [Fact]
    public void Editing_a_closed_cash_account_keeps_its_close_date()
    {
        var wallet = Wallet();
        _store.AddAsset(wallet);
        _store.CloseAsset(wallet.Id, D(2026, 5, 31));

        _store.UpdateAsset(new Asset(wallet.Id, "Old wallet", AssetKind.Cash, Try, Try));

        var stored = _store.LoadAssetState(wallet.Id).Asset;
        Assert.Equal("Old wallet", stored.Name);
        Assert.Equal(D(2026, 5, 31), stored.CloseDate);
    }

    [Fact]
    public void Closing_is_refused_in_the_future_and_for_traded_kinds()
    {
        var wallet = Wallet();
        var gold = AssetStorageTests.Gold();
        _store.AddAsset(wallet);
        _store.AddAsset(gold);

        Assert.Equal(AssetProblem.InFuture, Assert.Throws<AssetRefusedException>(() => _store.CloseAsset(wallet.Id, D(2026, 7, 1))).Problem);
        Assert.Throws<InvalidOperationException>(() => _store.CloseAsset(gold.Id, D(2026, 5, 31)));
        Assert.Null(_store.LoadAssetState(wallet.Id).Asset.CloseDate);
    }

    [Fact]
    public void A_cash_account_takes_no_trades_or_values()
    {
        var wallet = Wallet();
        _store.AddAsset(wallet);

        var trade = Assert.Throws<AssetRefusedException>(() =>
            _store.AddTrade(new AssetTrade(Guid.NewGuid(), wallet.Id, TradeKind.Buy, D(2026, 1, 5), 1, TL(100))));
        var value = Assert.Throws<AssetRefusedException>(() =>
            _store.AddAssetValue(new AssetValue(Guid.NewGuid(), wallet.Id, D(2026, 1, 5), TL(100))));

        Assert.Equal(AssetProblem.NotTraded, trade.Problem);
        Assert.Equal(AssetProblem.NotTraded, value.Problem);
    }
}
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `dotnet test --project tests/HomeCoffer.Data.Tests`
Expected: build FAIL — `MainCurrency`, `SaveUnitSettings`, `CloseAsset`, `ReopenAsset` do not exist.

- [ ] **Step 3: Write the implementation**

In `src/HomeCoffer.Data/Migrations.cs` append a sixth script after the fifth (before `];`):

```csharp
        """
        ALTER TABLE asset_accounts ADD COLUMN close_date TEXT NULL;

        CREATE TABLE snapshots (
            id TEXT PRIMARY KEY NOT NULL,
            date TEXT NOT NULL UNIQUE);

        CREATE TABLE snapshot_rates (
            snapshot_id TEXT NOT NULL REFERENCES snapshots (id) ON DELETE CASCADE,
            unit TEXT NOT NULL,
            usd_per_unit TEXT NOT NULL,
            PRIMARY KEY (snapshot_id, unit));

        CREATE TABLE snapshot_accounts (
            snapshot_id TEXT NOT NULL REFERENCES snapshots (id) ON DELETE CASCADE,
            account_id TEXT NOT NULL REFERENCES asset_accounts (id),
            amount TEXT NOT NULL,
            currency TEXT NULL,
            seq INTEGER NOT NULL,
            PRIMARY KEY (snapshot_id, account_id));
        CREATE INDEX snapshot_accounts_by_account ON snapshot_accounts (account_id);

        CREATE TABLE snapshot_lines (
            id TEXT PRIMARY KEY NOT NULL,
            snapshot_id TEXT NOT NULL REFERENCES snapshots (id) ON DELETE CASCADE,
            side TEXT NOT NULL,
            source_kind TEXT NOT NULL,
            source_id TEXT NULL,
            name TEXT NULL,
            currency TEXT NOT NULL,
            amount TEXT NOT NULL,
            corrected INTEGER NOT NULL,
            seq INTEGER NOT NULL);
        CREATE INDEX snapshot_lines_by_snapshot ON snapshot_lines (snapshot_id, seq);
        """,
```

In `src/HomeCoffer.Data/BudgetStore.cs`:

- Add `using HomeCoffer.Domain.Snapshots;`.
- In `LoadPeriodSettings` change the query to `"SELECT key, value FROM settings WHERE key IN ('month_start_day', 'year_start_month');"`.
- Add after `SavePeriodSettings`:

```csharp
    /// <summary>The household's main currency; null until saved with <see cref="SaveUnitSettings"/>.</summary>
    public Currency? MainCurrency => ReadSetting("main_currency") is { } code ? Currency.Parse(code) : null;

    /// <summary>The units net worth is shown in, in order; null until saved with <see cref="SaveUnitSettings"/>.</summary>
    public IReadOnlyList<ValuationUnit>? ValuationUnits =>
        ReadSetting("valuation_units") is { } text ? text.Split(',').Select(ValuationUnit.Parse).ToArray() : null;

    /// <summary>Saves the main currency and the valuation units for the whole household, in one change.</summary>
    /// <exception cref="ArgumentException">The units leave out the main currency or repeat a unit.</exception>
    public void SaveUnitSettings(Currency main, IReadOnlyList<ValuationUnit> units)
    {
        ArgumentNullException.ThrowIfNull(units);
        if (!units.Contains(ValuationUnit.Of(main)) || units.Distinct().Count() != units.Count)
        {
            throw new ArgumentException("The valuation units include the main currency, and no unit twice.", nameof(units));
        }

        var codes = string.Join(',', units.Select(u => u.Code));
        var payload = Payload.Write(w =>
        {
            w.WriteString("mainCurrency", main.Code);
            w.WriteString("valuationUnits", codes);
        });
        Write("SettingsChanged", payload, transaction =>
        {
            SaveSetting(transaction, "main_currency", main.Code);
            SaveSetting(transaction, "valuation_units", codes);
        });
    }
```

- Replace the `SaveSetting` method with:

```csharp
    private void SaveSetting(SqliteTransaction transaction, string key, int value) =>
        SaveSetting(transaction, key, value.ToString(CultureInfo.InvariantCulture));

    private void SaveSetting(SqliteTransaction transaction, string key, string value)
    {
        using var command = _database.Command(
            "INSERT INTO settings (key, value) VALUES ($key, $value) ON CONFLICT (key) DO UPDATE SET value = excluded.value;",
            transaction);
        Add(command, "$key", key);
        Add(command, "$value", value);
        command.ExecuteNonQuery();
    }

    private string? ReadSetting(string key)
    {
        using var command = _database.Command("SELECT value FROM settings WHERE key = $key;");
        Add(command, "$key", key);
        return command.ExecuteScalar() as string;
    }
```

In `src/HomeCoffer.Data/BudgetStore.Assets.cs`:

- Change `AssetColumns` to `"id, name, kind, held_currency, cost_currency, start_quantity, start_value, start_date, close_date"`.
- In `AddAsset`'s insert change the values to `VALUES ($id, $name, $kind, $held, $cost, $quantity, $value, $date, $close, (SELECT COALESCE(MAX(sort_order), 0) + 1 FROM asset_accounts));`.
- In `BindAsset` add `Add(command, "$close", asset.CloseDate is { } close ? Codec.Date(close) : null);`.
- In `AssetPayload` add after the cost currency: `w.WriteString("closeDate", asset.CloseDate is { } close ? Codec.Date(close) : null);`.
- In `ReadAssets` build the asset with its close date:

```csharp
            var asset = new Asset(new AssetId(Guid.Parse(reader.GetString(0))), reader.GetString(1), Codec.ParseEnum<AssetKind>(reader.GetString(2)),
                Text(reader, 3) is { } held ? Currency.Parse(held) : null, Currency.Parse(reader.GetString(4)), start);
            assets.Add(Text(reader, 8) is { } close ? asset with { CloseDate = Codec.ParseDate(close) } : asset);
```

- In `UpdateAsset`, right after `var old = state.Asset;`, keep the stored close date (closing and reopening have their own methods):

```csharp
        asset = asset.Kind.IsBalance() ? asset with { CloseDate = old.CloseDate } : asset;
```

  and add `, close_date = $close` to its `UPDATE asset_accounts SET …` list.
- Add after `DeleteAsset`:

```csharp
    /// <summary>Closes a cash or bank account on <paramref name="date"/>; it moves to the closed list.</summary>
    /// <exception cref="KeyNotFoundException">No asset account has this id.</exception>
    /// <exception cref="InvalidOperationException">The account is not a cash or bank account, or is closed already.</exception>
    /// <exception cref="AssetRefusedException">The date is in the future.</exception>
    public void CloseAsset(AssetId id, DateOnly date)
    {
        var asset = LoadAssetState(id).Asset;
        if (!asset.Kind.IsBalance() || asset.CloseDate is not null)
        {
            throw new InvalidOperationException($"'{asset.Name}' is not an open cash or bank account.");
        }

        var closed = asset with { CloseDate = date };
        CheckHistory(AssetState.Of(closed, [], []));
        Write("AssetClosed", Payload.Write(w =>
        {
            w.WriteString("assetId", Codec.Id(id.Value));
            w.WriteString("closeDate", Codec.Date(date));
        }), transaction => SetCloseDate(transaction, id, date));
    }

    /// <summary>Reopens a closed cash or bank account; an open account stays as it is.</summary>
    /// <exception cref="KeyNotFoundException">No asset account has this id.</exception>
    public void ReopenAsset(AssetId id)
    {
        if (LoadAssetState(id).Asset.CloseDate is null)
        {
            return;
        }

        Write("AssetReopened", Payload.Write(w => w.WriteString("assetId", Codec.Id(id.Value))), transaction => SetCloseDate(transaction, id, null));
    }

    private void SetCloseDate(SqliteTransaction transaction, AssetId id, DateOnly? date)
    {
        using var command = _database.Command("UPDATE asset_accounts SET close_date = $close WHERE id = $id;", transaction);
        Add(command, "$id", Codec.Id(id.Value));
        Add(command, "$close", date is { } close ? Codec.Date(close) : null);
        command.ExecuteNonQuery();
    }
```

- In `CheckHistory`'s message switch add `AssetProblem.NotTraded => $"'{name}' is a cash or bank account: it has no purchases, sales or values.",`.

- [ ] **Step 4: Run tests to verify they pass**

Run: `dotnet test --project tests/HomeCoffer.Data.Tests`
Expected: PASS (all data tests, including the existing asset and migration tests).

- [ ] **Step 5: Commit**

```bash
git add src/HomeCoffer.Data tests/HomeCoffer.Data.Tests
git commit -m "Store schema version 6, unit settings and closing cash and bank accounts"
```

---

### Task 7: Snapshot storage and the rules that keep snapshots valid

**Files:**
- Create: `src/HomeCoffer.Data/BudgetStore.Snapshots.cs`
- Modify: `src/HomeCoffer.Data/BudgetStore.cs` (`IsEmpty`)
- Modify: `src/HomeCoffer.Data/BudgetStore.Assets.cs`
- Test: `tests/HomeCoffer.Data.Tests/SnapshotStorageTests.cs`

**Interfaces:**
- Consumes: `Snapshot`, `SnapshotAccountLine`, `SnapshotDebtLine`, `RateTable`, `SnapshotChecks`, `SnapshotRefusedException`, `SnapshotRules.IsEligible` (Tasks 2–5); `CloseAsset` (Task 6).
- Produces:
  - `BudgetStore.LoadSnapshots()` → `IReadOnlyList<Snapshot>` by date (lines in entry order).
  - `BudgetStore.AddSnapshot(Snapshot)`, `UpdateSnapshot(Snapshot)` (`KeyNotFoundException` when unknown), `DeleteSnapshot(SnapshotId)` (`KeyNotFoundException` when unknown) — `SnapshotAdded` / `SnapshotChanged` / `SnapshotDeleted`; refusals as `SnapshotRefusedException`.
  - `BudgetStore.CountDates(AssetId)` → `IReadOnlyList<DateOnly>` (dates of the snapshots that count the account, oldest first) and `BudgetStore.IsCounted(AssetId)`.
  - Asset writes refuse: deleting a counted account (`Counted`); changing a counted account's kind or held currency (`Counted`); a start, trade or close change that leaves a counting snapshot on a day the account was not eligible (`Invalidates`); closing a cash or bank account on or before the latest snapshot that counts it (`CloseBeforeSnapshot`).
  - `IsEmpty` also counts snapshots.

- [ ] **Step 1: Write the failing test**

Create `tests/HomeCoffer.Data.Tests/SnapshotStorageTests.cs`:

```csharp
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Snapshots;
using static HomeCoffer.Data.Tests.StoreFixture;

namespace HomeCoffer.Data.Tests;

public sealed class SnapshotStorageTests : IDisposable
{
    private static readonly ValuationUnit Lira = ValuationUnit.Of(Try);
    private readonly BudgetDatabase _database = BudgetDatabase.OpenInMemory();
    private readonly BudgetStore _store;
    private readonly Asset _wallet = BalanceAccountStorageTests.Wallet();
    private readonly Asset _car = new(AssetId.New(), "Car", AssetKind.Car, null, Try, new StartPosition(1, 500000, D(2025, 1, 1)));
    private readonly Asset _gold = AssetStorageTests.Gold(); // 20 g from 1 June 2025

    public SnapshotStorageTests()
    {
        _store = NewStore(_database);
        _store.AddAsset(_wallet);
        _store.AddAsset(_car);
        _store.AddAsset(_gold);
    }

    public void Dispose() => _database.Dispose();

    /// <summary>1 USD = 40 TRY, 1 g gold = 3,000 TRY.</summary>
    private static RateTable Rates() => RateTable.FromShown(Lira, new Dictionary<ValuationUnit, decimal>
    {
        [ValuationUnit.Usd] = 40m, [ValuationUnit.GoldGram] = 3000m,
    });

    private Snapshot Snapshot(DateOnly date, decimal wallet = 2000) => new(SnapshotId.New(), date, Rates(),
        [new SnapshotAccountLine(_wallet.Id, wallet), new SnapshotAccountLine(_car.Id, 9000, Usd), new SnapshotAccountLine(_gold.Id, 20)],
        [
            new SnapshotDebtLine(Guid.NewGuid(), DebtSide.Debt, DebtSource.Loan, Guid.NewGuid(), "Home loan", TL(250000), Corrected: true),
            new SnapshotDebtLine(Guid.NewGuid(), DebtSide.Debt, DebtSource.Overdue, null, null, TL(900)),
            new SnapshotDebtLine(Guid.NewGuid(), DebtSide.Receivable, DebtSource.PersonalDebt, Guid.NewGuid(), "Friend", TL(8000)),
        ]);

    private static void AssertSame(Snapshot expected, Snapshot actual)
    {
        Assert.Equal(expected.Id, actual.Id);
        Assert.Equal(expected.Date, actual.Date);
        Assert.Equal(expected.Rates, actual.Rates);
        Assert.Equal(expected.Accounts, actual.Accounts);
        Assert.Equal(expected.Lines, actual.Lines);
    }

    [Fact]
    public void A_snapshot_round_trips()
    {
        var snapshot = Snapshot(D(2026, 6, 1));

        _store.AddSnapshot(snapshot);

        AssertSame(snapshot, Assert.Single(_store.LoadSnapshots()));
        Assert.Equal("SnapshotAdded", Log(_database)[^1].Kind);
        Assert.Equal([D(2026, 6, 1)], _store.CountDates(_wallet.Id));
        Assert.True(_store.IsCounted(_gold.Id));
    }

    [Fact]
    public void Snapshots_load_by_date()
    {
        var later = Snapshot(D(2026, 6, 1));
        var earlier = Snapshot(D(2026, 5, 1));
        _store.AddSnapshot(later);
        _store.AddSnapshot(earlier);

        Assert.Equal([earlier.Id, later.Id], _store.LoadSnapshots().Select(s => s.Id));
    }

    [Fact]
    public void Updating_replaces_every_row()
    {
        var snapshot = Snapshot(D(2026, 6, 1));
        _store.AddSnapshot(snapshot);
        var changed = snapshot with { Date = D(2026, 5, 31), Accounts = [new SnapshotAccountLine(_wallet.Id, 2500)], Lines = [] };

        _store.UpdateSnapshot(changed);

        AssertSame(changed, Assert.Single(_store.LoadSnapshots()));
        Assert.Equal("SnapshotChanged", Log(_database)[^1].Kind);
        Assert.Equal(0L, _database.Scalar("SELECT COUNT(*) FROM snapshot_lines;"));
        Assert.Throws<KeyNotFoundException>(() => _store.UpdateSnapshot(Snapshot(D(2026, 4, 1))));
    }

    [Fact]
    public void Deleting_removes_the_rows_with_it()
    {
        var snapshot = Snapshot(D(2026, 6, 1));
        _store.AddSnapshot(snapshot);

        _store.DeleteSnapshot(snapshot.Id);

        Assert.Empty(_store.LoadSnapshots());
        Assert.Equal("SnapshotDeleted", Log(_database)[^1].Kind);
        Assert.Equal(0L, _database.Scalar("SELECT (SELECT COUNT(*) FROM snapshot_rates) + (SELECT COUNT(*) FROM snapshot_accounts) + (SELECT COUNT(*) FROM snapshot_lines);"));
        Assert.Throws<KeyNotFoundException>(() => _store.DeleteSnapshot(snapshot.Id));
    }

    [Fact]
    public void A_snapshot_breaking_a_rule_is_refused()
    {
        _store.AddSnapshot(Snapshot(D(2026, 6, 1)));

        SnapshotProblem Refused(Snapshot s) => Assert.Throws<SnapshotRefusedException>(() => _store.AddSnapshot(s)).Problem;

        Assert.Equal(SnapshotProblem.DateTaken, Refused(Snapshot(D(2026, 6, 1))));
        Assert.Equal(SnapshotProblem.InFuture, Refused(Snapshot(D(2026, 7, 1))));
        Assert.Equal(SnapshotProblem.RateMissing, Refused(Snapshot(D(2026, 5, 1)) with { Rates = RateTable.Empty }));
        Assert.Equal(SnapshotProblem.NotEligible, Refused(Snapshot(D(2025, 5, 1))));
        Assert.Single(_store.LoadSnapshots());
    }

    [Fact]
    public void A_counted_account_cannot_be_deleted_or_change_kind_or_currency()
    {
        _store.AddSnapshot(Snapshot(D(2026, 6, 1)));

        AssetProblem Refused(Action write) => Assert.Throws<AssetRefusedException>(write).Problem;

        Assert.Equal(AssetProblem.Counted, Refused(() => _store.DeleteAsset(_wallet.Id)));
        Assert.Equal(AssetProblem.Counted, Refused(() => _store.UpdateAsset(new Asset(_wallet.Id, "Wallet", AssetKind.Cash, Usd, Usd))));
        Assert.Equal(AssetProblem.Counted, Refused(() => _store.UpdateAsset(new Asset(_car.Id, "Car", AssetKind.Home, null, Try, _car.Start))));
        _store.UpdateAsset(new Asset(_wallet.Id, "Purse", AssetKind.Cash, Try, Try));
        Assert.Equal("Purse", _store.LoadAssetState(_wallet.Id).Asset.Name);
    }

    [Fact]
    public void A_change_that_leaves_a_snapshot_counting_an_account_outside_its_life_is_refused()
    {
        _store.AddSnapshot(Snapshot(D(2026, 6, 1)));

        AssetProblem Refused(Action write) => Assert.Throws<AssetRefusedException>(write).Problem;

        Assert.Equal(AssetProblem.Invalidates, Refused(() =>
            _store.AddTrade(new AssetTrade(Guid.NewGuid(), _gold.Id, TradeKind.Sell, D(2026, 5, 1), 20, TL(70000)))));
        Assert.Equal(AssetProblem.Invalidates, Refused(() =>
            _store.UpdateAsset(new Asset(_gold.Id, "Gold", AssetKind.Metal, null, Try, new StartPosition(20, 60000, D(2026, 6, 5))))));
        Assert.Equal(AssetProblem.CloseBeforeSnapshot, Refused(() => _store.CloseAsset(_wallet.Id, D(2026, 6, 1))));
        _store.CloseAsset(_wallet.Id, D(2026, 6, 2));
        Assert.Equal(D(2026, 6, 2), _store.LoadAssetState(_wallet.Id).Asset.CloseDate);
    }

    [Fact]
    public void A_snapshot_alone_makes_the_database_not_empty()
    {
        using var database = BudgetDatabase.OpenInMemory();
        var store = NewStore(database);

        store.AddSnapshot(new Snapshot(SnapshotId.New(), D(2026, 6, 1), RateTable.Empty, [], []));

        Assert.False(store.IsEmpty);
    }
}
```

- [ ] **Step 2: Run test to verify it fails**

Run: `dotnet test --project tests/HomeCoffer.Data.Tests`
Expected: build FAIL — `LoadSnapshots`, `AddSnapshot`, `CountDates` do not exist.

- [ ] **Step 3: Write the implementation**

Create `src/HomeCoffer.Data/BudgetStore.Snapshots.cs`:

```csharp
using System.Globalization;
using System.Text.Json;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Snapshots;
using Microsoft.Data.Sqlite;

namespace HomeCoffer.Data;

public sealed partial class BudgetStore
{
    /// <summary>Every snapshot by date, with its rates, account figures and lines in entry order.</summary>
    public IReadOnlyList<Snapshot> LoadSnapshots()
    {
        var heads = new List<(SnapshotId Id, DateOnly Date)>();
        ReadRows("SELECT id, date FROM snapshots ORDER BY date;",
            r => heads.Add((new SnapshotId(Guid.Parse(r.GetString(0))), Codec.ParseDate(r.GetString(1)))));
        if (heads.Count == 0)
        {
            return [];
        }

        var rates = new Dictionary<Guid, Dictionary<ValuationUnit, decimal>>();
        ReadRows("SELECT snapshot_id, unit, usd_per_unit FROM snapshot_rates;", r =>
        {
            var id = Guid.Parse(r.GetString(0));
            if (!rates.TryGetValue(id, out var table))
            {
                table = new Dictionary<ValuationUnit, decimal>();
                rates[id] = table;
            }

            table[ValuationUnit.Parse(r.GetString(1))] = Codec.ParseAmount(r.GetString(2));
        });

        var accounts = new Dictionary<Guid, List<SnapshotAccountLine>>();
        ReadRows("SELECT snapshot_id, account_id, amount, currency FROM snapshot_accounts ORDER BY seq;", r =>
            RowsOf(accounts, Guid.Parse(r.GetString(0))).Add(new SnapshotAccountLine(new AssetId(Guid.Parse(r.GetString(1))),
                Codec.ParseAmount(r.GetString(2)), Text(r, 3) is { } currency ? Currency.Parse(currency) : null)));

        var lines = new Dictionary<Guid, List<SnapshotDebtLine>>();
        ReadRows("SELECT snapshot_id, id, side, source_kind, source_id, name, currency, amount, corrected FROM snapshot_lines ORDER BY seq;", r =>
            RowsOf(lines, Guid.Parse(r.GetString(0))).Add(new SnapshotDebtLine(Guid.Parse(r.GetString(1)), Codec.ParseEnum<DebtSide>(r.GetString(2)),
                Codec.ParseEnum<DebtSource>(r.GetString(3)), Text(r, 4) is { } source ? Guid.Parse(source) : null, Text(r, 5),
                new Money(Codec.ParseAmount(r.GetString(7)), Currency.Parse(r.GetString(6))), r.GetInt64(8) == 1)));

        return heads.Select(h => new Snapshot(h.Id, h.Date,
                new RateTable(rates.TryGetValue(h.Id.Value, out var table) ? table : new Dictionary<ValuationUnit, decimal>()),
                accounts.TryGetValue(h.Id.Value, out var figures) ? figures : [],
                lines.TryGetValue(h.Id.Value, out var debts) ? debts : []))
            .ToArray();
    }

    /// <summary>The dates of the snapshots that count the account, oldest first.</summary>
    public IReadOnlyList<DateOnly> CountDates(AssetId id)
    {
        var dates = new List<DateOnly>();
        ReadRows("SELECT s.date FROM snapshot_accounts a JOIN snapshots s ON s.id = a.snapshot_id WHERE a.account_id = $id ORDER BY s.date;",
            r => dates.Add(Codec.ParseDate(r.GetString(0))), command => Add(command, "$id", Codec.Id(id.Value)));
        return dates;
    }

    public bool IsCounted(AssetId id) => CountDates(id).Count > 0;

    /// <exception cref="SnapshotRefusedException">The snapshot breaks a rule of <see cref="SnapshotChecks"/>.</exception>
    public void AddSnapshot(Snapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        CheckSnapshot(snapshot);
        Write("SnapshotAdded", SnapshotPayload(snapshot), transaction =>
        {
            using var command = _database.Command("INSERT INTO snapshots (id, date) VALUES ($id, $date);", transaction);
            Add(command, "$id", Codec.Id(snapshot.Id.Value));
            Add(command, "$date", Codec.Date(snapshot.Date));
            command.ExecuteNonQuery();
            InsertSnapshotRows(transaction, snapshot);
        });
    }

    /// <summary>Replaces a snapshot's date, rates, figures and lines.</summary>
    /// <exception cref="KeyNotFoundException">No snapshot has this id.</exception>
    /// <exception cref="SnapshotRefusedException">The snapshot breaks a rule of <see cref="SnapshotChecks"/>.</exception>
    public void UpdateSnapshot(Snapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        EnsureSnapshotExists(snapshot.Id);
        CheckSnapshot(snapshot);
        Write("SnapshotChanged", SnapshotPayload(snapshot), transaction =>
        {
            using (var command = _database.Command("UPDATE snapshots SET date = $date WHERE id = $id;", transaction))
            {
                Add(command, "$id", Codec.Id(snapshot.Id.Value));
                Add(command, "$date", Codec.Date(snapshot.Date));
                command.ExecuteNonQuery();
            }

            foreach (var table in new[] { "snapshot_rates", "snapshot_accounts", "snapshot_lines" })
            {
                using var delete = _database.Command($"DELETE FROM {table} WHERE snapshot_id = $id;", transaction);
                Add(delete, "$id", Codec.Id(snapshot.Id.Value));
                delete.ExecuteNonQuery();
            }

            InsertSnapshotRows(transaction, snapshot);
        });
    }

    /// <exception cref="KeyNotFoundException">No snapshot has this id.</exception>
    public void DeleteSnapshot(SnapshotId id)
    {
        EnsureSnapshotExists(id);
        Write("SnapshotDeleted", Payload.Write(w => w.WriteString("id", Codec.Id(id.Value))), transaction =>
        {
            using var command = _database.Command("DELETE FROM snapshots WHERE id = $id;", transaction); // rows cascade
            Add(command, "$id", Codec.Id(id.Value));
            command.ExecuteNonQuery();
        });
    }

    /// <exception cref="AssetRefusedException">A snapshot counting the account falls outside its life (<see cref="AssetProblem.Invalidates"/>).</exception>
    private void CheckCounted(AssetState state)
    {
        foreach (var date in CountDates(state.Asset.Id))
        {
            if (!SnapshotRules.IsEligible(state, date))
            {
                throw new AssetRefusedException(AssetProblem.Invalidates,
                    $"The snapshot of {Codec.Date(date)} counts '{state.Asset.Name}' on a day it would not have been held.");
            }
        }
    }

    private void CheckSnapshot(Snapshot snapshot)
    {
        var others = new List<DateOnly>();
        ReadRows("SELECT date FROM snapshots WHERE id <> $id;", r => others.Add(Codec.ParseDate(r.GetString(0))),
            command => Add(command, "$id", Codec.Id(snapshot.Id.Value)));
        var accounts = LoadAssetStates().ToDictionary(s => s.Asset.Id);
        if (SnapshotChecks.Problem(snapshot, Today, others, accounts) is not { } problem)
        {
            return;
        }

        throw new SnapshotRefusedException(problem, problem switch
        {
            SnapshotProblem.InFuture => "The snapshot is dated in the future.",
            SnapshotProblem.DateTaken => $"There is already a snapshot on {Codec.Date(snapshot.Date)}.",
            SnapshotProblem.UnknownAccount => "The snapshot counts an unknown account.",
            SnapshotProblem.DuplicateAccount => "The snapshot counts an account twice.",
            SnapshotProblem.NotEligible => "The snapshot counts an account that was not held on its date.",
            SnapshotProblem.Negative => "Only a bank balance can be negative.",
            SnapshotProblem.CurrencyMismatch => "Only investments, homes, cars and other valuables have a figure currency.",
            _ => "A rate is missing.",
        });
    }

    private void EnsureSnapshotExists(SnapshotId id)
    {
        using var command = _database.Command("SELECT EXISTS (SELECT 1 FROM snapshots WHERE id = $id);");
        Add(command, "$id", Codec.Id(id.Value));
        if (Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture) == 0)
        {
            throw new KeyNotFoundException($"No snapshot with id {id.Value}.");
        }
    }

    private void InsertSnapshotRows(SqliteTransaction transaction, Snapshot snapshot)
    {
        var id = Codec.Id(snapshot.Id.Value);
        foreach (var (unit, rate) in snapshot.Rates.UsdPerUnit)
        {
            using var command = _database.Command(
                "INSERT INTO snapshot_rates (snapshot_id, unit, usd_per_unit) VALUES ($snapshot, $unit, $rate);", transaction);
            Add(command, "$snapshot", id);
            Add(command, "$unit", unit.Code);
            Add(command, "$rate", Codec.Amount(rate));
            command.ExecuteNonQuery();
        }

        for (var i = 0; i < snapshot.Accounts.Count; i++)
        {
            var line = snapshot.Accounts[i];
            using var command = _database.Command(
                "INSERT INTO snapshot_accounts (snapshot_id, account_id, amount, currency, seq) VALUES ($snapshot, $account, $amount, $currency, $seq);",
                transaction);
            Add(command, "$snapshot", id);
            Add(command, "$account", Codec.Id(line.Account.Value));
            Add(command, "$amount", Codec.Amount(line.Amount));
            Add(command, "$currency", line.Currency?.Code);
            Add(command, "$seq", i + 1);
            command.ExecuteNonQuery();
        }

        for (var i = 0; i < snapshot.Lines.Count; i++)
        {
            var line = snapshot.Lines[i];
            using var command = _database.Command(
                """
                INSERT INTO snapshot_lines (id, snapshot_id, side, source_kind, source_id, name, currency, amount, corrected, seq)
                VALUES ($id, $snapshot, $side, $source, $sourceId, $name, $currency, $amount, $corrected, $seq);
                """, transaction);
            Add(command, "$id", Codec.Id(line.Id));
            Add(command, "$snapshot", id);
            Add(command, "$side", line.Side.ToString());
            Add(command, "$source", line.Source.ToString());
            Add(command, "$sourceId", line.SourceId is { } source ? Codec.Id(source) : null);
            Add(command, "$name", line.Name);
            Add(command, "$currency", line.Amount.Currency.Code);
            Add(command, "$amount", Codec.Amount(line.Amount.Amount));
            Add(command, "$corrected", line.Corrected ? 1 : 0);
            Add(command, "$seq", i + 1);
            command.ExecuteNonQuery();
        }
    }

    private static string SnapshotPayload(Snapshot snapshot) => Payload.Write(w =>
    {
        w.WriteString("id", Codec.Id(snapshot.Id.Value));
        w.WriteString("date", Codec.Date(snapshot.Date));
        w.WriteStartObject("rates");
        foreach (var (unit, rate) in snapshot.Rates.UsdPerUnit.OrderBy(p => p.Key.Code, StringComparer.Ordinal))
        {
            w.WriteString(unit.Code, Codec.Amount(rate));
        }

        w.WriteEndObject();
        w.WriteStartArray("accounts");
        foreach (var line in snapshot.Accounts)
        {
            w.WriteStartObject();
            w.WriteString("assetId", Codec.Id(line.Account.Value));
            w.WriteString("amount", Codec.Amount(line.Amount));
            w.WriteString("currency", line.Currency?.Code);
            w.WriteEndObject();
        }

        w.WriteEndArray();
        w.WriteStartArray("lines");
        foreach (var line in snapshot.Lines)
        {
            WriteDebtLine(w, line);
        }

        w.WriteEndArray();
    });

    private static void WriteDebtLine(Utf8JsonWriter w, SnapshotDebtLine line)
    {
        w.WriteStartObject();
        w.WriteString("id", Codec.Id(line.Id));
        w.WriteString("side", line.Side.ToString());
        w.WriteString("source", line.Source.ToString());
        w.WriteString("sourceId", line.SourceId is { } source ? Codec.Id(source) : null);
        w.WriteString("name", line.Name);
        w.WriteString("amount", Codec.Amount(line.Amount.Amount));
        w.WriteString("currency", line.Amount.Currency.Code);
        w.WriteBoolean("corrected", line.Corrected);
        w.WriteEndObject();
    }

    private static List<T> RowsOf<T>(Dictionary<Guid, List<T>> rows, Guid id)
    {
        if (!rows.TryGetValue(id, out var list))
        {
            list = [];
            rows[id] = list;
        }

        return list;
    }

    private void ReadRows(string sql, Action<SqliteDataReader> read, Action<SqliteCommand>? bind = null)
    {
        using var command = _database.Command(sql);
        bind?.Invoke(command);
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            read(reader);
        }
    }
}
```

In `src/HomeCoffer.Data/BudgetStore.cs` add `+ (SELECT COUNT(*) FROM snapshots)` to the `IsEmpty` query and say "no item, card, personal debt, loan, asset account or snapshot" in its summary.

In `src/HomeCoffer.Data/BudgetStore.Assets.cs`:

- Add `using HomeCoffer.Domain.Snapshots;`.
- In `UpdateAsset`, after the existing `Locked` check:

```csharp
        if ((asset.Kind != old.Kind || asset.HeldCurrency != old.HeldCurrency) && IsCounted(old.Id))
        {
            throw new AssetRefusedException(AssetProblem.Counted, $"A snapshot counts '{old.Name}'; its kind and currency cannot change.");
        }
```

  and after `CheckHistory(...)` add `CheckCounted(AssetState.Of(asset, state.Trades, state.Values));`.
- In `DeleteAsset`, after the `HasTrades` check:

```csharp
        if (IsCounted(id))
        {
            throw new AssetRefusedException(AssetProblem.Counted, $"A snapshot counts '{state.Asset.Name}'; it can only be closed.");
        }
```

- In `AddTrade`, `UpdateTrade` and `DeleteTrade`, build the new state once, check it, then check the snapshots. For `AddTrade`:

```csharp
        var changed = AssetState.Of(state.Asset, [.. state.Trades, trade], state.Values);
        CheckHistory(changed);
        CheckCounted(changed);
```

  (`UpdateTrade`: `state.Trades.Select(t => t.Id == trade.Id ? trade : t)`; `DeleteTrade`: `state.Trades.Where(t => t.Id != id)`.)
- In `CloseAsset`, after `CheckHistory(...)`:

```csharp
        if (CountDates(id) is { Count: > 0 } dates && date <= dates[^1])
        {
            throw new AssetRefusedException(AssetProblem.CloseBeforeSnapshot,
                $"The snapshot of {Codec.Date(dates[^1])} counts '{asset.Name}'; close it after that day.");
        }
```

- [ ] **Step 4: Run tests to verify they pass**

Run: `dotnet test --project tests/HomeCoffer.Data.Tests`
Expected: PASS.

- [ ] **Step 5: Commit**

```bash
git add src/HomeCoffer.Data tests/HomeCoffer.Data.Tests/SnapshotStorageTests.cs
git commit -m "Store snapshots and keep saved snapshots valid when accounts change"
```

---

### Task 8: Screen foundation — tab name, unit settings, cash and bank boxes, the Close dialog

**Files:**
- Create: `src/HomeCoffer.App/ViewModels/UnitSettings.cs`
- Create: `src/HomeCoffer.App/ViewModels/SnapshotData.cs`
- Create: `src/HomeCoffer.App/ViewModels/CloseAssetViewModel.cs`
- Modify: `src/HomeCoffer.App/Formatting/AssetText.cs`
- Modify: `src/HomeCoffer.App/ViewModels/AssetsViewModel.cs`
- Modify: `src/HomeCoffer.App/ViewModels/AssetBoxViewModel.cs`
- Modify: `src/HomeCoffer.App/ViewModels/AssetEditorViewModel.cs` (`AssetMessages` only)
- Modify: `src/HomeCoffer.App/Views/AssetsView.axaml`
- Modify: `src/HomeCoffer.App/Resources/Strings.resx`, `Strings.tr.resx`
- Create: `tests/HomeCoffer.App.Tests/SnapshotSeed.cs`
- Test: `tests/HomeCoffer.App.Tests/BalanceAccountScreenTests.cs`

**Interfaces:**
- Consumes: `Asset.CloseDate`, `AssetKinds.IsBalance`, `AssetLedger.Totals(positions, balances)` (Task 1); `ValuationUnit` (Task 2); `SnapshotRules.ValuesOf / LatestBalance` (Task 3); `SnapshotSources` (Task 4); `BudgetStore.MainCurrency / ValuationUnits / CloseAsset` (Task 6); `LoadSnapshots / CountDates` (Task 7).
- Produces:
  - `UnitSettings.Main(BudgetStore)` → `Currency` (stored, else `CurrencyCatalog.DefaultFor` of every currency in use); `UnitSettings.Units(BudgetStore, Currency main)` → `IReadOnlyList<ValuationUnit>` (stored, else main, USD, grams of gold, without repeats); `UnitSettings.IsSaved(BudgetStore)`.
  - `SnapshotData.Sources(BudgetStore)` → `SnapshotSources` (every loan state, card, statement, debt state, item, and every realized cell).
  - `AssetsViewModel.Snapshots` (`IReadOnlyList<Snapshot>`, loaded by `Refresh`), `AssetsViewModel.CloseAsset(AssetId)`.
  - `AssetBoxViewModel(AssetState, AssetPosition, (Money Balance, DateOnly Date)? balance, AssetsViewModel)` with `IsBalance`, `IsTraded`, nullable `CostText`, `CloseCommand`, `CloseLabel`.
  - `CloseAssetViewModel(BudgetStore, AssetsViewModel, AssetId)` with `Title`, `Hint`, `Date`, `DateError`, `SaveError`, `CanSave`, `SaveCommand`, `CancelCommand`.
  - `AssetMessages.For` covers `NotTraded`, `Counted`, `Invalidates`, `CloseBeforeSnapshot`.
  - Test helper `SnapshotSeed` (`Lira`, `Rates()`, `AddWallet`, `AddBank`, `Count`).

- [ ] **Step 1: Add the strings**

Append to `Strings.resx` and `Strings.tr.resx` (same one-line format), and change two existing values:

| Name | English | Turkish |
|---|---|---|
| `Nav_Assets` (change) | Net worth history | Varlık Geçmişi |
| `Assets_Title` (change) | Net worth history | Varlık Geçmişi |
| `AssetKind_Cash` | Cash | Nakit |
| `AssetKind_BankAccount` | Bank account | Banka hesabı |
| `AssetGroup_CashAndBank` | CASH AND BANK | NAKİT VE BANKA |
| `Asset_Balance` | Balance: {0} ({1}) | Bakiye: {0} ({1}) |
| `Asset_NotCounted` | Not counted yet | Henüz sayılmadı |
| `Asset_Close` | Close | Kapat |
| `Asset_ClosedOn` | Closed on {0} | {0} tarihinde kapandı |
| `Asset_NotTraded` | Cash and bank accounts have no purchases, sales or values. | Nakit ve banka hesaplarının alışı, satışı ya da değeri olmaz. |
| `Asset_Counted` | A snapshot counts this account: its kind and currency cannot change and it cannot be deleted. | Bir sayım bu hesabı sayıyor: türü ve para birimi değişemez, silinemez. |
| `Asset_Invalidates` | A saved snapshot counts this account on a day it would no longer have been held. | Kayıtlı bir sayım bu hesabı, artık elde olmayacağı bir günde sayıyor. |
| `Asset_CloseBeforeSnapshot` | A snapshot counts this account on or after that day; pick a later date. | Bir sayım bu hesabı o gün ya da sonrasında sayıyor; daha sonraki bir tarih seçin. |
| `CloseAsset_Title` | Close {0} | {0} hesabını kapat |
| `CloseAsset_Hint` | Last counted on {0}. | En son {0} tarihinde sayıldı. |

- [ ] **Step 2: Write the failing tests**

Create `tests/HomeCoffer.App.Tests/SnapshotSeed.cs`:

```csharp
using HomeCoffer.Data;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Snapshots;

namespace HomeCoffer.App.Tests;

/// <summary>Cash and bank accounts and snapshots for the App tests; rates are 1 USD = 40 TRY and 1 g gold = 3,000 TRY.</summary>
internal static class SnapshotSeed
{
    public static readonly Currency Lira = Currency.Parse("TRY");

    public static RateTable Rates() => RateTable.FromShown(ValuationUnit.Of(Lira), new Dictionary<ValuationUnit, decimal>
    {
        [ValuationUnit.Usd] = 40m, [ValuationUnit.GoldGram] = 3000m,
    });

    public static Asset AddWallet(BudgetStore store, string name = "Wallet")
    {
        var wallet = new Asset(AssetId.New(), name, AssetKind.Cash, Lira, Lira);
        store.AddAsset(wallet);
        return wallet;
    }

    public static Asset AddBank(BudgetStore store, string name = "Bank account")
    {
        var bank = new Asset(AssetId.New(), name, AssetKind.BankAccount, Lira, Lira);
        store.AddAsset(bank);
        return bank;
    }

    public static Snapshot Count(BudgetStore store, DateOnly date, params SnapshotAccountLine[] accounts)
    {
        var snapshot = new Snapshot(SnapshotId.New(), date, Rates(), accounts, []);
        store.AddSnapshot(snapshot);
        return snapshot;
    }
}
```

Create `tests/HomeCoffer.App.Tests/BalanceAccountScreenTests.cs`:

```csharp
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
```

- [ ] **Step 3: Run tests to verify they fail**

Run: `dotnet test --project tests/HomeCoffer.App.Tests`
Expected: build FAIL — `CloseAssetViewModel`, `UnitSettings`, `IsBalance` do not exist.

- [ ] **Step 4: Write the implementation**

Create `src/HomeCoffer.App/ViewModels/UnitSettings.cs`:

```csharp
using HomeCoffer.App.Formatting;
using HomeCoffer.Data;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Snapshots;

namespace HomeCoffer.App.ViewModels;

/// <summary>The household's main currency and valuation units: stored, or computed until the first save (reading writes nothing).</summary>
internal static class UnitSettings
{
    public static bool IsSaved(BudgetStore store) => store.MainCurrency is not null && store.ValuationUnits is not null;

    public static Currency Main(BudgetStore store) => store.MainCurrency ?? CurrencyCatalog.DefaultFor(CurrenciesInUse(store));

    public static IReadOnlyList<ValuationUnit> Units(BudgetStore store, Currency main) =>
        store.ValuationUnits ?? new[] { ValuationUnit.Of(main), ValuationUnit.Usd, ValuationUnit.GoldGram }.Distinct().ToArray();

    /// <summary>The currencies of items, cards, personal debts, loans and asset accounts.</summary>
    public static IEnumerable<Currency> CurrenciesInUse(BudgetStore store) =>
        store.LoadItems().Select(i => i.Currency).Concat(store.LoadCards().Select(c => c.Currency))
            .Concat(store.LoadDebts().Select(d => d.Currency)).Concat(store.LoadLoans().Select(l => l.Currency))
            .Concat(store.LoadAssetStates().Select(s => s.Asset.CostCurrency));
}
```

Create `src/HomeCoffer.App/ViewModels/SnapshotData.cs`:

```csharp
using HomeCoffer.Data;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Snapshots;

namespace HomeCoffer.App.ViewModels;

/// <summary>Loads what a snapshot's debt and receivable lines are computed from.</summary>
internal static class SnapshotData
{
    public static SnapshotSources Sources(BudgetStore store) => new(store.LoadLoanStates(), store.LoadCards(), store.LoadStatements(),
        store.LoadDebtStates(), store.LoadItems(), store.LoadRecords(new BudgetMonth(1, 1), new BudgetMonth(9999, 12)));
}
```

In `src/HomeCoffer.App/Formatting/AssetText.cs` add `AssetKind.Cash => Strings.AssetKind_Cash,` and `AssetKind.BankAccount => Strings.AssetKind_BankAccount,` to `Kind`, and `AssetKind.Cash or AssetKind.BankAccount => Strings.AssetGroup_CashAndBank,` to `Group`.

In `AssetMessages.For(AssetField, AssetProblem)` (`AssetEditorViewModel.cs`) add before the `_ =>` arm:

```csharp
        AssetProblem.NotTraded => Strings.Asset_NotTraded,
        AssetProblem.Counted => Strings.Asset_Counted,
        AssetProblem.Invalidates => Strings.Asset_Invalidates,
        AssetProblem.CloseBeforeSnapshot => Strings.Asset_CloseBeforeSnapshot,
```

Create `src/HomeCoffer.App/ViewModels/CloseAssetViewModel.cs`:

```csharp
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Data;
using HomeCoffer.Domain.Assets;

namespace HomeCoffer.App.ViewModels;

/// <summary>Closes a cash or bank account on a date; it then moves to the closed list. Returns to the screen.</summary>
public sealed partial class CloseAssetViewModel : ObservableObject
{
    private readonly BudgetStore _store;
    private readonly AssetsViewModel _screen;
    private readonly AssetId _id;
    private readonly DateOnly? _lastCount;

    public CloseAssetViewModel(BudgetStore store, AssetsViewModel screen, AssetId id)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _screen = screen ?? throw new ArgumentNullException(nameof(screen));
        _id = id;
        Title = DisplayText.Format(Strings.CloseAsset_Title, store.LoadAssetState(id).Asset.Name);
        var dates = store.CountDates(id);
        _lastCount = dates.Count > 0 ? dates[^1] : null;
        Hint = _lastCount is { } last ? DisplayText.Format(Strings.CloseAsset_Hint, DisplayText.Date(last)) : null;
        Date = screen.Today.ToDateTime(TimeOnly.MinValue);
    }

    public string Title { get; }

    /// <summary>"Last counted on 01.06.2026."; null when no snapshot counts the account.</summary>
    public string? Hint { get; }

    [ObservableProperty]
    public partial DateTime? Date { get; set; }

    [ObservableProperty]
    public partial string? DateError { get; private set; }

    [ObservableProperty]
    public partial string? SaveError { get; private set; }

    [ObservableProperty]
    public partial bool CanSave { get; private set; }

    partial void OnDateChanged(DateTime? value) => Update();

    [RelayCommand]
    private void Save()
    {
        Update();
        if (!CanSave || Date is not { } date)
        {
            return;
        }

        try
        {
            _store.CloseAsset(_id, DateOnly.FromDateTime(date));
            _screen.CloseDialog(changed: true);
        }
        catch (AssetRefusedException refusal)
        {
            SaveError = AssetMessages.For(refusal);
        }
        catch (InvalidOperationException)
        {
            SaveError = Strings.Editor_SaveFailed;
        }
    }

    [RelayCommand]
    private void Cancel() => _screen.CloseDialog();

    private void Update()
    {
        SaveError = null;
        var date = Date is { } d ? DateOnly.FromDateTime(d) : (DateOnly?)null;
        DateError = date is not { } day ? Strings.CardEditor_Required
            : day > _screen.Today ? Strings.Asset_InFuture
            : _lastCount is { } last && day <= last ? Strings.Asset_CloseBeforeSnapshot
            : null;
        CanSave = DateError is null;
    }
}
```

In `src/HomeCoffer.App/ViewModels/AssetBoxViewModel.cs`:

- Change the constructor to `AssetBoxViewModel(AssetState state, AssetPosition position, (Money Balance, DateOnly Date)? balance, AssetsViewModel screen)` and, at its start after the null checks, add `IsBalance = state.Asset.Kind.IsBalance();`.
- Set `ValueText` with:

```csharp
        ValueText = IsBalance
            ? balance is { } b
                ? DisplayText.Format(Strings.Asset_Balance, DisplayText.AmountWithCurrency(b.Balance), DisplayText.Date(b.Date))
                : Strings.Asset_NotCounted
            : position.CurrentValue is { } value
                ? DisplayText.Format(Strings.Asset_Value, DisplayText.AmountWithCurrency(value.Amount), DisplayText.Date(value.Date))
                : Strings.Asset_NoValue;
```

- Set `CostText = IsBalance ? null : DisplayText.Format(Strings.Asset_Cost, …)` and make the property `public string? CostText { get; }`.
- Add `CloseCommand = new RelayCommand(() => screen.CloseAsset(asset.Id));` and `CloseLabel = DisplayText.Format(Strings.Loan_ActionLabel, Strings.Asset_Close, asset.Name);`.
- Add the properties:

```csharp
    /// <summary>A cash or bank account: a balance, Edit and Close, no trades.</summary>
    public bool IsBalance { get; }

    public bool IsTraded => !IsBalance;

    public IRelayCommand CloseCommand { get; }

    public string CloseLabel { get; }
```

- In `ClosedAssetRowViewModel`, set the text by kind:

```csharp
        Text = state.Asset.Kind.IsBalance()
            ? DisplayText.Format(Strings.Asset_ClosedOn, DisplayText.Date(closedOn))
            : DisplayText.Format(Strings.Asset_Closed, DisplayText.Date(closedOn), AssetText.WithSign(position.Realized));
```

  and update its summary to "One sold-off or closed account in the collapsed "Closed assets" list.".

In `src/HomeCoffer.App/ViewModels/AssetsViewModel.cs`:

- Add `using HomeCoffer.Domain.Monetary;` and `using HomeCoffer.Domain.Snapshots;`; change the class summary to "The Net worth history screen: snapshots, totals per currency, open accounts grouped by kind, and the closed ones.".
- Add:

```csharp
    /// <summary>Every snapshot by date, as loaded by the last <see cref="Refresh"/>.</summary>
    public IReadOnlyList<Snapshot> Snapshots { get; private set; } = [];

    internal void CloseAsset(AssetId asset) => Dialog = new CloseAssetViewModel(_store, this, asset);
```

- Replace the body of `Refresh` with:

```csharp
        Groups.Clear();
        ClosedAssets.Clear();
        Snapshots = _store.LoadSnapshots();
        var positions = new List<AssetPosition>();
        var balances = new List<Money>();
        var open = new List<AssetBoxViewModel>();
        foreach (var stored in _store.LoadAssetStates())
        {
            // Snapshot figures of valued accounts count as value records; on the same date the snapshot wins (it comes last).
            var asset = stored.Asset;
            var state = AssetState.Of(asset, stored.Trades, [.. stored.Values, .. SnapshotRules.ValuesOf(asset, Snapshots)]);
            var position = AssetLedger.Position(state);
            positions.Add(position);
            if (position.IsClosed)
            {
                ClosedAssets.Add(new ClosedAssetRowViewModel(state, position, this));
                continue;
            }

            var balance = SnapshotRules.LatestBalance(asset, Snapshots);
            if (balance is { } b)
            {
                balances.Add(b.Balance);
            }

            open.Add(new AssetBoxViewModel(state, position, balance, this));
        }

        // Cash and bank come first, then the kind order; home and car share a group; boxes keep the order added.
        foreach (var group in open.GroupBy(b => b.Kind switch { AssetKind.Car => AssetKind.Home, AssetKind.BankAccount => AssetKind.Cash, var k => k })
                     .OrderBy(g => g.Key == AssetKind.Cash ? -1 : (int)g.Key))
        {
            Groups.Add(new AssetGroupViewModel(AssetText.Group(group.Key), group.ToArray()));
        }

        var totals = AssetLedger.Totals(positions, balances);
        TotalText = totals.Count > 0
            ? DisplayText.Format(Strings.Assets_Total, string.Join(" · ", totals.Select(DisplayText.AmountWithCurrency)))
            : null;
        HasNoAssets = open.Count == 0;
        HasClosedAssets = ClosedAssets.Count > 0;
        ClosedAssetsText = DisplayText.Format(Strings.Assets_Closed, ClosedAssets.Count);
```

In `src/HomeCoffer.App/Views/AssetsView.axaml`, in the `AssetBox` template:

- Give the purchase, sale and value buttons `IsVisible="{Binding IsTraded}"`, and add after them, before the Edit button:

```xml
              <Button Content="{x:Static res:Strings.Asset_Close}" Command="{Binding CloseCommand}" IsVisible="{Binding IsBalance}"
                      Margin="8,0,0,6" AutomationProperties.Name="{Binding CloseLabel}" />
```

- Give the `CostText` line `IsVisible="{Binding CostText, Converter={x:Static ObjectConverters.IsNotNull}}"`.

Add a dialog template inside `ContentControl.DataTemplates`, before the `TradeEditorViewModel` one:

```xml
        <DataTemplate DataType="vm:CloseAssetViewModel">
          <Border Background="#73111827">
            <Border Background="White" CornerRadius="14" MaxWidth="420" Margin="16" Padding="20" VerticalAlignment="Center" BoxShadow="0 20 50 0 #40000000">
              <StackPanel Spacing="14">
                <Grid ColumnDefinitions="*,Auto">
                  <TextBlock Text="{Binding Title}" FontSize="18" FontWeight="Bold" Foreground="#111827" TextWrapping="Wrap" />
                  <Button Grid.Column="1" Content="✕" Width="44" Height="44" Background="Transparent" Command="{Binding CancelCommand}"
                          AutomationProperties.Name="{x:Static res:Strings.Modal_Close}" HotKey="Escape" />
                </Grid>
                <TextBlock Classes="caption" Text="{Binding Hint}" IsVisible="{Binding Hint, Converter={x:Static ObjectConverters.IsNotNull}}" />
                <StackPanel Spacing="4">
                  <TextBlock Classes="fieldLabel" Text="{x:Static res:Strings.Modal_Date}" />
                  <CalendarDatePicker SelectedDate="{Binding Date}" HorizontalAlignment="Stretch" AutomationProperties.Name="{x:Static res:Strings.Modal_Date}" />
                  <TextBlock Classes="fieldError" Text="{Binding DateError}" IsVisible="{Binding DateError, Converter={x:Static ObjectConverters.IsNotNull}}" />
                </StackPanel>
                <TextBlock Classes="fieldError" Text="{Binding SaveError}" IsVisible="{Binding SaveError, Converter={x:Static ObjectConverters.IsNotNull}}" />
                <StackPanel Orientation="Horizontal" Spacing="8" HorizontalAlignment="Right">
                  <Button Content="{x:Static res:Strings.Editor_Cancel}" Command="{Binding CancelCommand}" />
                  <Button Content="{x:Static res:Strings.Asset_Close}" Command="{Binding SaveCommand}" IsEnabled="{Binding CanSave}"
                          Background="#1E3A5F" Foreground="White" FontWeight="SemiBold" IsDefault="True" />
                </StackPanel>
              </StackPanel>
            </Border>
          </Border>
        </DataTemplate>
```

- [ ] **Step 5: Run tests to verify they pass**

Run: `dotnet build HomeCoffer.slnx && dotnet test --project tests/HomeCoffer.App.Tests`
Expected: PASS (existing asset screen tests too: trade-based boxes are unchanged).

- [ ] **Step 6: Commit**

```bash
git add src/HomeCoffer.App tests/HomeCoffer.App.Tests
git commit -m "Show cash and bank accounts with their counted balance and close them"
```

---

### Task 9: The account dialog — cash and bank kinds, counted locks, Close and Reopen

**Files:**
- Modify: `src/HomeCoffer.App/ViewModels/AssetEditorViewModel.cs`
- Modify: `src/HomeCoffer.App/Views/AssetsView.axaml` (the `AssetEditorViewModel` template)
- Modify: `src/HomeCoffer.App/Resources/Strings.resx`, `Strings.tr.resx`
- Modify: `tests/HomeCoffer.App.Tests/AssetEditorTests.cs` (rename `IsCurrencyKind` → `HasHeldCurrency`)
- Test: `tests/HomeCoffer.App.Tests/BalanceAccountEditorTests.cs`

**Interfaces:**
- Consumes: `AssetKinds.IsBalance / HoldsCurrency` (Task 1); `BudgetStore.IsCounted`, `ReopenAsset` (Tasks 6–7); `AssetsViewModel.CloseAsset` (Task 8); `SnapshotSeed` (Task 8).
- Produces on `AssetEditorViewModel`: `HasHeldCurrency` (replaces `IsCurrencyKind`: currency, cash and bank), `IsBalanceKind`, `IsTradedKind`, `IsCounted`, `LockedText`, `DeleteBlockedText`, `ShowsClose`, `ShowsReopen`, `CloseCommand`, `ReopenCommand`. Kinds are listed cash, bank account, then the existing order.

- [ ] **Step 1: Add the strings**

| Name | English | Turkish |
|---|---|---|
| `AssetEditor_CountedLocked` | A snapshot counts it, so the kind and currency cannot be changed. | Bir sayım bu hesabı sayıyor; türü ve para birimi değiştirilemez. |
| `AssetEditor_CountedDeleteBlocked` | A snapshot counts this account, so it cannot be deleted. | Bir sayım bu hesabı sayıyor; silinemez. |
| `AssetEditor_Reopen` | Reopen | Yeniden aç |

- [ ] **Step 2: Write the failing test**

In `tests/HomeCoffer.App.Tests/AssetEditorTests.cs` replace `editor.IsCurrencyKind` with `editor.HasHeldCurrency` (two places).

Create `tests/HomeCoffer.App.Tests/BalanceAccountEditorTests.cs`:

```csharp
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
```

- [ ] **Step 3: Run tests to verify they fail**

Run: `dotnet test --project tests/HomeCoffer.App.Tests`
Expected: build FAIL — `HasHeldCurrency`, `IsBalanceKind`, `ShowsClose` do not exist.

- [ ] **Step 4: Write the implementation**

In `src/HomeCoffer.App/ViewModels/AssetEditorViewModel.cs`:

- Update the class summary: "Add or edit an asset account. Kind and currencies lock once it has a trade or a snapshot counts it; the start position can change while the stored history stays valid. Cash and bank accounts have only a name and a currency, and are closed (or reopened) instead of deleted once counted. Editing lists the trades and values; each can be edited (in its own dialog, which returns here) or deleted."
- List the kinds with cash and bank first:

```csharp
        KindOptions = Enum.GetValues<AssetKind>().OrderBy(k => k.IsBalance() ? 0 : 1)
            .Select(k => new AssetKindOption(k, AssetText.Kind(k))).ToArray();
```

- Replace `IsCurrencyKind` and `HasQuantity` with:

```csharp
    /// <summary>The kind holds one currency (currency, cash and bank accounts).</summary>
    public bool HasHeldCurrency => SelectedKind.Kind.HoldsCurrency();

    /// <summary>A cash or bank account: only name and currency.</summary>
    public bool IsBalanceKind => SelectedKind.Kind.IsBalance();

    /// <summary>The kind has a cost currency, a start position, trades and values.</summary>
    public bool IsTradedKind => !IsBalanceKind;

    /// <summary>The kind counts a quantity (metal, currency, investment).</summary>
    public bool HasQuantity => SelectedKind.Kind.HasQuantity();
```

  and in `OnPropertyChanged` raise them all when `SelectedKind` changes:

```csharp
        if (e.PropertyName == nameof(SelectedKind))
        {
            OnPropertyChanged(nameof(HasHeldCurrency));
            OnPropertyChanged(nameof(IsBalanceKind));
            OnPropertyChanged(nameof(IsTradedKind));
            OnPropertyChanged(nameof(HasQuantity));
        }
```

- Add the observable properties:

```csharp
    /// <summary>A snapshot counts the account.</summary>
    [ObservableProperty]
    public partial bool IsCounted { get; private set; }

    [ObservableProperty]
    public partial string LockedText { get; private set; } = "";

    [ObservableProperty]
    public partial string DeleteBlockedText { get; private set; } = "";

    /// <summary>An open, counted cash or bank account: Close replaces Delete.</summary>
    [ObservableProperty]
    public partial bool ShowsClose { get; private set; }

    /// <summary>A closed cash or bank account.</summary>
    [ObservableProperty]
    public partial bool ShowsReopen { get; private set; }
```

- In `RefreshHistory`, replace the three lock lines with:

```csharp
        var asset = state.Asset;
        IsCounted = _store.IsCounted(id);
        IsLocked = state.HasTrades || IsCounted;
        LockedText = state.HasTrades ? Strings.AssetEditor_Locked : Strings.AssetEditor_CountedLocked;
        CanDelete = !IsLocked;
        DeleteBlockedText = state.HasTrades ? Strings.AssetEditor_DeleteBlocked : Strings.AssetEditor_CountedDeleteBlocked;
        ShowsDeleteBlocked = !CanDelete && !asset.Kind.IsBalance();
        ShowsClose = asset.Kind.IsBalance() && asset.CloseDate is null && IsCounted;
        ShowsReopen = asset.Kind.IsBalance() && asset.CloseDate is not null;
```

- Add the commands:

```csharp
    [RelayCommand]
    private void Close()
    {
        if (_id is { } id)
        {
            _screen.CloseAsset(id);
        }
    }

    [RelayCommand]
    private void Reopen()
    {
        if (_id is not { } id)
        {
            return;
        }

        try
        {
            _store.ReopenAsset(id);
            _screen.CloseDialog(changed: true);
        }
        catch (InvalidOperationException)
        {
            SaveError = Strings.Editor_SaveFailed;
        }
    }
```

- In `Update`, build the draft by kind (a cash or bank account's cost currency is its held currency, and it has no start):

```csharp
        var balance = IsBalanceKind;
        quantityBad &= HasQuantity;
        valueBad &= !balance;
        var draft = new AssetDraft
        {
            Name = NameText,
            Kind = SelectedKind.Kind,
            HeldCurrency = HasHeldCurrency ? held : null,
            CostCurrency = (balance ? held : cost) ?? CurrencyCatalog.DefaultFor([]),
            StartQuantity = HasQuantity ? quantity : null,
            StartValue = balance ? null : value,
            StartDate = !balance && StartDate is { } date ? DateOnly.FromDateTime(date) : null,
        };
```

  replace `IsCurrencyKind` with `HasHeldCurrency` in the `HeldCurrencyError` line, and use `CostCurrencyError = !balance && cost is null ? Strings.Editor_CurrencyUnknown : null;` and `var valid = errors.Count == 0 && (balance || cost is not null) && !quantityBad && !valueBad;`. (Remove the old `quantityBad &= HasQuantity;` line, now above.)

- In `HistoryProblem`, lock kind and held currency also when counted:

```csharp
        var kindOrHeldChanged = draft.Kind != state.Asset.Kind || draft.HeldCurrency != state.Asset.HeldCurrency;
        if ((state.HasTrades && (kindOrHeldChanged || draft.CostCurrency != state.Asset.CostCurrency)) || (IsCounted && kindOrHeldChanged))
        {
            return AssetProblem.Locked;
        }
```

  For a stored cash or bank account, check the draft with the stored close date, since `ToAsset` gives none: replace the last line with

```csharp
        var asset = draft.ToAsset(state.Asset.Id);
        asset = asset.Kind.IsBalance() ? asset with { CloseDate = state.Asset.CloseDate } : asset;
        return AssetLedger.Problem(AssetState.Of(asset, state.Trades, state.Values), _screen.Today);
```

In `src/HomeCoffer.App/Views/AssetsView.axaml`, in the `AssetEditorViewModel` template:

- The held-currency panel: `IsVisible="{Binding HasHeldCurrency}"`.
- The cost-currency panel: add `IsVisible="{Binding IsTradedKind}"`.
- The locked hint: `Text="{Binding LockedText}"`.
- Wrap the start label and the start grid in `<StackPanel Spacing="14" IsVisible="{Binding IsTradedKind}"> … </StackPanel>`, and give the history panel `IsVisible="{Binding HasHistory}"` an outer condition by wrapping it in `<StackPanel IsVisible="{Binding IsTradedKind}"> … </StackPanel>`.
- The delete-blocked text: `Text="{Binding DeleteBlockedText}"`.
- After the delete-blocked `TextBlock`, add:

```xml
                      <Button Content="{x:Static res:Strings.Asset_Close}" Command="{Binding CloseCommand}" IsVisible="{Binding ShowsClose}" />
                      <Button Content="{x:Static res:Strings.AssetEditor_Reopen}" Command="{Binding ReopenCommand}" IsVisible="{Binding ShowsReopen}" />
```

- [ ] **Step 5: Run tests to verify they pass**

Run: `dotnet build HomeCoffer.slnx && dotnet test --project tests/HomeCoffer.App.Tests`
Expected: PASS (all asset editor tests included).

- [ ] **Step 6: Commit**

```bash
git add src/HomeCoffer.App tests/HomeCoffer.App.Tests
git commit -m "Add cash and bank accounts to the account dialog with close and reopen"
```

---

### Task 10: The snapshots table and a snapshot's details

**Files:**
- Create: `src/HomeCoffer.App/Formatting/SnapshotText.cs`
- Create: `src/HomeCoffer.App/ViewModels/SnapshotRowViewModel.cs`
- Modify: `src/HomeCoffer.App/ViewModels/AssetsViewModel.cs`
- Modify: `src/HomeCoffer.App/Views/AssetsView.axaml`
- Modify: `src/HomeCoffer.App/Resources/Strings.resx`, `Strings.tr.resx`
- Test: `tests/HomeCoffer.App.Tests/SnapshotTableTests.cs`

**Interfaces:**
- Consumes: `Snapshot`, `SnapshotValuation.In`, `SnapshotTotals`, `SnapshotRules.Warnings / UnitOf`, `Subtotal`, `SnapshotProblem` (Tasks 3–5); `RateTable.ShownIn / RateOf` (Task 2); `UnitSettings` (Task 8).
- Produces:
  - `SnapshotText.Unit(ValuationUnit)`, `Amount(decimal, ValuationUnit)`, `Rate(ValuationUnit unit, ValuationUnit main, RateTable)`, `Figure(Asset, SnapshotAccountLine)`, `LineName(SnapshotDebtLine)`, `SubtotalName(Subtotal)`, `Problem(SnapshotProblem)`, `Totals(IEnumerable<SnapshotTotals?>, Func<SnapshotTotals, decimal>)`.
  - `SnapshotRowViewModel` (`Id`, `DateText`, `Cells`, `IsOpen`, `ToggleCommand`, `OpenLabel`, `TotalLines`, `AccountLines`, `DebtLines`, `ReceivableLines`, `RateLines`, `WarningLines`, `HasWarnings`, `ConfirmingDelete`, `DeleteCommand`, `ConfirmDeleteCommand`, `CancelDeleteCommand`); `SnapshotTotalLine(string Label, string Values)`.
  - On `AssetsViewModel`: `MainUnit`, `Units`, `UnitHeaders`, `SnapshotRows`, `HasNoSnapshots`, `DeleteSnapshot(SnapshotId)`.

- [ ] **Step 1: Add the strings**

| Name | English | Turkish |
|---|---|---|
| `Snapshots_Title` | Snapshots | Sayımlar |
| `Snapshots_None` | No snapshots yet. | Henüz sayım yok. |
| `Snapshots_Date` | Date | Tarih |
| `Snapshots_Missing` | — | — |
| `Snapshot_OpenLabel` | Open the snapshot of {0} | {0} sayımını aç |
| `Unit_GoldGrams` | g gold | gr altın |
| `Unit_GoldAmount` | {0} g gold | {0} gr altın |
| `Snapshot_Rate` | 1 {0} = {1} {2} | 1 {0} = {1} {2} |
| `Snapshot_Line` | {0}: {1} | {0}: {1} |
| `Snapshot_Overdue` | Overdue payments | Geciken ödemeler |
| `Snapshot_Corrected` | {0} (corrected by hand) | {0} (elle düzeltildi) |
| `Subtotal_MoneyAssets` | Money assets | Para varlıkları |
| `Subtotal_Investments` | Investments | Yatırımlar |
| `Subtotal_Valuables` | Valuables | Değerli varlıklar |
| `Subtotal_Receivables` | Receivables | Alacaklar |
| `Snapshot_TotalAssets` | Total assets | Toplam varlık |
| `Snapshot_TotalDebt` | Total debt | Toplam borç |
| `Snapshot_NetWorth` | Net worth | Net varlık |
| `Snapshot_Accounts` | Accounts | Hesaplar |
| `Snapshot_Debts` | Debts | Borçlar |
| `Snapshot_Rates` | Rates | Kurlar |
| `Snapshot_Warnings` | Differences from purchases and sales | Alım satımlarla farklar |
| `Snapshot_Warning` | {0}: purchases and sales say {1}, this snapshot says {2} | {0}: alım satımlara göre {1}, bu sayımda {2} |
| `Snapshot_Delete` | Delete snapshot | Sayımı sil |
| `Snapshot_DeleteConfirm` | Delete this snapshot? | Bu sayım silinsin mi? |
| `Snapshot_DateTaken` | There is already a snapshot on this date. | Bu tarihte zaten bir sayım var. |
| `Snapshot_NotEligible` | An account was not held on this date. | Bir hesap bu tarihte elde değildi. |
| `Snapshot_Negative` | Only a bank balance can be negative. | Yalnızca banka bakiyesi eksi olabilir. |
| `Snapshot_RateRequired` | Rate required | Kur gerekli |
| `Snapshot_Changed` | The accounts changed meanwhile. Close the dialog and try again. | Hesaplar bu arada değişti. Pencereyi kapatıp yeniden deneyin. |

- [ ] **Step 2: Write the failing test**

Create `tests/HomeCoffer.App.Tests/SnapshotTableTests.cs`:

```csharp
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
```

- [ ] **Step 3: Run test to verify it fails**

Run: `dotnet test --project tests/HomeCoffer.App.Tests`
Expected: build FAIL — `SnapshotText`, `SnapshotRows`, `UnitHeaders` do not exist.

- [ ] **Step 4: Write the implementation**

Create `src/HomeCoffer.App/Formatting/SnapshotText.cs`:

```csharp
using HomeCoffer.App.Resources;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Snapshots;

namespace HomeCoffer.App.Formatting;

/// <summary>Display text for snapshots: units, amounts in a unit, rates, figures, lines and refusal reasons.</summary>
public static class SnapshotText
{
    /// <summary>"TRY", "USD" or "g gold".</summary>
    public static string Unit(ValuationUnit unit) => unit.IsGoldGram ? Strings.Unit_GoldGrams : unit.Code;

    /// <summary>"40,000 TRY" or "13.33 g gold".</summary>
    public static string Amount(decimal amount, ValuationUnit unit) => unit.IsGoldGram
        ? DisplayText.Format(Strings.Unit_GoldAmount, AssetText.Number(Math.Round(amount, 2)))
        : DisplayText.AmountWithCurrency(new Money(amount, unit.AsCurrency));

    /// <summary>"1 USD = 40 TRY"; in USD when the snapshot has no rate for the main currency.</summary>
    public static string Rate(ValuationUnit unit, ValuationUnit main, RateTable rates)
    {
        ArgumentNullException.ThrowIfNull(rates);
        var (value, shownIn) = rates.ShownIn(unit, main) is { } shown ? (shown, main) : (rates.RateOf(unit) ?? 0m, ValuationUnit.Usd);
        return DisplayText.Format(Strings.Snapshot_Rate, Unit(unit), AssetText.Number(value), Unit(shownIn));
    }

    /// <summary>"25 g" for metal and currency accounts (their quantity), else the amount in its unit.</summary>
    public static string Figure(Asset asset, SnapshotAccountLine line)
    {
        ArgumentNullException.ThrowIfNull(asset);
        ArgumentNullException.ThrowIfNull(line);
        return asset.Kind is AssetKind.Metal or AssetKind.Currency
            ? AssetText.Quantity(asset, line.Amount)
            : Amount(line.Amount, SnapshotRules.UnitOf(asset, line));
    }

    public static string LineName(SnapshotDebtLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return line.Source == DebtSource.Overdue ? Strings.Snapshot_Overdue : line.Name ?? "";
    }

    public static string SubtotalName(Subtotal subtotal) => subtotal switch
    {
        Subtotal.MoneyAssets => Strings.Subtotal_MoneyAssets,
        Subtotal.Investments => Strings.Subtotal_Investments,
        Subtotal.Valuables => Strings.Subtotal_Valuables,
        _ => Strings.Subtotal_Receivables,
    };

    public static string Problem(SnapshotProblem problem) => problem switch
    {
        SnapshotProblem.InFuture => Strings.Asset_InFuture,
        SnapshotProblem.DateTaken => Strings.Snapshot_DateTaken,
        SnapshotProblem.NotEligible => Strings.Snapshot_NotEligible,
        SnapshotProblem.Negative => Strings.Snapshot_Negative,
        SnapshotProblem.RateMissing => Strings.Snapshot_RateRequired,
        _ => Strings.Snapshot_Changed,
    };

    /// <summary>One figure of the totals in every unit: "56,000 TRY · 1,400 USD · 18.67 g gold"; "—" for a unit without a rate.</summary>
    public static string Totals(IEnumerable<SnapshotTotals?> totals, Func<SnapshotTotals, decimal> figure)
    {
        ArgumentNullException.ThrowIfNull(totals);
        ArgumentNullException.ThrowIfNull(figure);
        return string.Join(" · ", totals.Select(t => t is null ? Strings.Snapshots_Missing : Amount(figure(t), t.Unit)));
    }
}
```

Create `src/HomeCoffer.App/ViewModels/SnapshotRowViewModel.cs`:

```csharp
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Snapshots;

namespace HomeCoffer.App.ViewModels;

/// <summary>A label and its value in every valuation unit.</summary>
public sealed record SnapshotTotalLine(string Label, string Values);

/// <summary>One snapshot in the table: its net worth per unit; opened, everything it counted.</summary>
public sealed partial class SnapshotRowViewModel : ObservableObject
{
    private readonly AssetsViewModel _screen;

    public SnapshotRowViewModel(Snapshot snapshot, IReadOnlyList<ValuationUnit> units, ValuationUnit main,
        IReadOnlyDictionary<AssetId, AssetState> states, AssetsViewModel screen)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(units);
        ArgumentNullException.ThrowIfNull(states);
        _screen = screen ?? throw new ArgumentNullException(nameof(screen));
        Id = snapshot.Id;
        DateText = DisplayText.Date(snapshot.Date);
        OpenLabel = DisplayText.Format(Strings.Snapshot_OpenLabel, DateText);
        var assets = states.ToDictionary(p => p.Key, p => p.Value.Asset);
        var totals = units.Select(u => SnapshotValuation.In(snapshot, u, assets)).ToArray();
        Cells = totals.Select(t => t is null ? Strings.Snapshots_Missing : SnapshotText.Amount(t.NetWorth, t.Unit)).ToArray();
        TotalLines =
        [
            new(Strings.Snapshot_TotalAssets, SnapshotText.Totals(totals, t => t.TotalAssets)),
            new(SnapshotText.SubtotalName(Subtotal.MoneyAssets), SnapshotText.Totals(totals, t => t.MoneyAssets)),
            new(SnapshotText.SubtotalName(Subtotal.Investments), SnapshotText.Totals(totals, t => t.Investments)),
            new(SnapshotText.SubtotalName(Subtotal.Valuables), SnapshotText.Totals(totals, t => t.Valuables)),
            new(SnapshotText.SubtotalName(Subtotal.Receivables), SnapshotText.Totals(totals, t => t.Receivables)),
            new(Strings.Snapshot_TotalDebt, SnapshotText.Totals(totals, t => t.TotalDebt)),
            new(Strings.Snapshot_NetWorth, SnapshotText.Totals(totals, t => t.NetWorth)),
        ];
        AccountLines = snapshot.Accounts
            .Select(l => DisplayText.Format(Strings.Snapshot_Line, assets[l.Account].Name, SnapshotText.Figure(assets[l.Account], l)))
            .ToArray();
        DebtLines = Lines(snapshot, DebtSide.Debt);
        ReceivableLines = Lines(snapshot, DebtSide.Receivable);
        RateLines = snapshot.Rates.UsdPerUnit.Keys.Append(ValuationUnit.Usd)
            .Where(u => u != main && (u != ValuationUnit.Usd || snapshot.Rates.Has(main)))
            .OrderBy(u => u.Code, StringComparer.Ordinal)
            .Select(u => SnapshotText.Rate(u, main, snapshot.Rates))
            .ToArray();
        WarningLines = SnapshotRules.Warnings(snapshot.Date, snapshot.Accounts, states)
            .Select(w => DisplayText.Format(Strings.Snapshot_Warning, assets[w.Account].Name,
                AssetText.Quantity(assets[w.Account], w.Held), AssetText.Quantity(assets[w.Account], w.Counted)))
            .ToArray();
    }

    public SnapshotId Id { get; }

    public string DateText { get; }

    public string OpenLabel { get; }

    /// <summary>The net worth in each valuation unit, in the table's column order.</summary>
    public IReadOnlyList<string> Cells { get; }

    public IReadOnlyList<SnapshotTotalLine> TotalLines { get; }

    public IReadOnlyList<string> AccountLines { get; }

    public IReadOnlyList<string> DebtLines { get; }

    public IReadOnlyList<string> ReceivableLines { get; }

    public IReadOnlyList<string> RateLines { get; }

    public IReadOnlyList<string> WarningLines { get; }

    public bool HasWarnings => WarningLines.Count > 0;

    [ObservableProperty]
    public partial bool IsOpen { get; private set; }

    [ObservableProperty]
    public partial bool ConfirmingDelete { get; private set; }

    [RelayCommand]
    private void Toggle() => IsOpen = !IsOpen;

    [RelayCommand]
    private void Delete() => ConfirmingDelete = true;

    [RelayCommand]
    private void CancelDelete() => ConfirmingDelete = false;

    [RelayCommand]
    private void ConfirmDelete() => _screen.DeleteSnapshot(Id);

    private static string[] Lines(Snapshot snapshot, DebtSide side) => snapshot.Lines.Where(l => l.Side == side)
        .Select(l =>
        {
            var text = DisplayText.Format(Strings.Snapshot_Line, SnapshotText.LineName(l), SnapshotText.Amount(l.Amount.Amount, ValuationUnit.Of(l.Amount.Currency)));
            return l.Corrected ? DisplayText.Format(Strings.Snapshot_Corrected, text) : text;
        })
        .ToArray();
}
```

In `src/HomeCoffer.App/ViewModels/AssetsViewModel.cs`:

- Add the members:

```csharp
    /// <summary>The main currency as a unit; rates are shown in it.</summary>
    public ValuationUnit MainUnit { get; private set; } = ValuationUnit.Usd;

    /// <summary>The valuation units: the table's columns.</summary>
    public IReadOnlyList<ValuationUnit> Units { get; private set; } = [];

    public ObservableCollection<string> UnitHeaders { get; } = [];

    /// <summary>Newest first.</summary>
    public ObservableCollection<SnapshotRowViewModel> SnapshotRows { get; } = [];

    [ObservableProperty]
    public partial bool HasNoSnapshots { get; private set; }

    internal void DeleteSnapshot(SnapshotId id)
    {
        try
        {
            _store.DeleteSnapshot(id);
        }
        catch (KeyNotFoundException)
        {
            // Already gone: the refresh below shows the table as stored.
        }

        Refresh();
    }
```

- In `Refresh`, load the states once (`var states = _store.LoadAssetStates();`, loop over `states`) and, at the end, fill the table:

```csharp
        var main = UnitSettings.Main(_store);
        MainUnit = ValuationUnit.Of(main);
        Units = UnitSettings.Units(_store, main);
        UnitHeaders.Clear();
        foreach (var unit in Units)
        {
            UnitHeaders.Add(SnapshotText.Unit(unit));
        }

        var byId = states.ToDictionary(s => s.Asset.Id);
        SnapshotRows.Clear();
        foreach (var snapshot in Snapshots.OrderByDescending(s => s.Date))
        {
            SnapshotRows.Add(new SnapshotRowViewModel(snapshot, Units, MainUnit, byId, this));
        }

        HasNoSnapshots = Snapshots.Count == 0;
```

In `src/HomeCoffer.App/Views/AssetsView.axaml`:

- Add a template to `UserControl.Resources`:

```xml
    <DataTemplate x:Key="TextLine" x:DataType="x:String">
      <TextBlock Text="{Binding}" FontSize="13" TextWrapping="Wrap" />
    </DataTemplate>
```

- At the top of the scrolled `StackPanel` (before the `TotalText` line) add the snapshots section:

```xml
          <TextBlock Text="{x:Static res:Strings.Snapshots_Title}" FontSize="12" FontWeight="Bold" LetterSpacing="1" Foreground="#1E3A5F" />
          <TextBlock Text="{x:Static res:Strings.Snapshots_None}" IsVisible="{Binding HasNoSnapshots}" Foreground="#4B5563" />
          <Border Background="White" BorderBrush="#E5E7EB" BorderThickness="1" CornerRadius="10" Padding="12" IsVisible="{Binding !HasNoSnapshots}">
            <StackPanel Spacing="4">
              <StackPanel Orientation="Horizontal">
                <TextBlock Text="{x:Static res:Strings.Snapshots_Date}" Width="140" Classes="fieldLabel" />
                <ItemsControl ItemsSource="{Binding UnitHeaders}">
                  <ItemsControl.ItemsPanel><ItemsPanelTemplate><StackPanel Orientation="Horizontal" /></ItemsPanelTemplate></ItemsControl.ItemsPanel>
                  <ItemsControl.ItemTemplate>
                    <DataTemplate x:DataType="x:String"><TextBlock Text="{Binding}" Width="170" TextAlignment="Right" Classes="fieldLabel" /></DataTemplate>
                  </ItemsControl.ItemTemplate>
                </ItemsControl>
              </StackPanel>
              <ItemsControl ItemsSource="{Binding SnapshotRows}">
                <ItemsControl.ItemTemplate>
                  <DataTemplate x:DataType="vm:SnapshotRowViewModel">
                    <StackPanel>
                      <Button Command="{Binding ToggleCommand}" Background="Transparent" Padding="0,6" HorizontalAlignment="Stretch"
                              AutomationProperties.Name="{Binding OpenLabel}">
                        <StackPanel Orientation="Horizontal">
                          <TextBlock Text="{Binding DateText}" Width="140" FontWeight="SemiBold" />
                          <ItemsControl ItemsSource="{Binding Cells}">
                            <ItemsControl.ItemsPanel><ItemsPanelTemplate><StackPanel Orientation="Horizontal" /></ItemsPanelTemplate></ItemsControl.ItemsPanel>
                            <ItemsControl.ItemTemplate>
                              <DataTemplate x:DataType="x:String"><TextBlock Text="{Binding}" Width="170" TextAlignment="Right" /></DataTemplate>
                            </ItemsControl.ItemTemplate>
                          </ItemsControl>
                        </StackPanel>
                      </Button>
                      <Border IsVisible="{Binding IsOpen}" Background="#F9FAFB" CornerRadius="8" Padding="12" Margin="0,0,0,8">
                        <StackPanel Spacing="6">
                          <ItemsControl ItemsSource="{Binding TotalLines}">
                            <ItemsControl.ItemTemplate>
                              <DataTemplate x:DataType="vm:SnapshotTotalLine">
                                <Grid ColumnDefinitions="160,*">
                                  <TextBlock Text="{Binding Label}" FontSize="13" FontWeight="SemiBold" />
                                  <TextBlock Grid.Column="1" Text="{Binding Values}" FontSize="13" TextWrapping="Wrap" />
                                </Grid>
                              </DataTemplate>
                            </ItemsControl.ItemTemplate>
                          </ItemsControl>
                          <TextBlock Classes="fieldLabel" Text="{x:Static res:Strings.Snapshot_Accounts}" />
                          <ItemsControl ItemsSource="{Binding AccountLines}" ItemTemplate="{StaticResource TextLine}" />
                          <TextBlock Classes="fieldLabel" Text="{x:Static res:Strings.Snapshot_Debts}" />
                          <ItemsControl ItemsSource="{Binding DebtLines}" ItemTemplate="{StaticResource TextLine}" />
                          <TextBlock Classes="fieldLabel" Text="{x:Static res:Strings.Subtotal_Receivables}" />
                          <ItemsControl ItemsSource="{Binding ReceivableLines}" ItemTemplate="{StaticResource TextLine}" />
                          <TextBlock Classes="fieldLabel" Text="{x:Static res:Strings.Snapshot_Rates}" />
                          <ItemsControl ItemsSource="{Binding RateLines}" ItemTemplate="{StaticResource TextLine}" />
                          <TextBlock Classes="fieldLabel" Text="{x:Static res:Strings.Snapshot_Warnings}" IsVisible="{Binding HasWarnings}" />
                          <ItemsControl ItemsSource="{Binding WarningLines}" ItemTemplate="{StaticResource TextLine}" IsVisible="{Binding HasWarnings}" />
                          <StackPanel Orientation="Horizontal" Spacing="8">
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

  The account groups follow directly under the table.

- [ ] **Step 5: Run tests to verify they pass**

Run: `dotnet build HomeCoffer.slnx && dotnet test --project tests/HomeCoffer.App.Tests`
Expected: PASS.

- [ ] **Step 6: Commit**

```bash
git add src/HomeCoffer.App tests/HomeCoffer.App.Tests/SnapshotTableTests.cs
git commit -m "Show the snapshots table with each snapshot's details and delete"
```

---

### Task 11: The snapshot dialog

**Files:**
- Create: `src/HomeCoffer.App/ViewModels/SnapshotEditorViewModel.cs`
- Modify: `src/HomeCoffer.App/ViewModels/AssetsViewModel.cs`
- Modify: `src/HomeCoffer.App/ViewModels/SnapshotRowViewModel.cs`
- Modify: `src/HomeCoffer.App/Views/AssetsView.axaml`
- Modify: `src/HomeCoffer.App/Resources/Strings.resx`, `Strings.tr.resx`
- Test: `tests/HomeCoffer.App.Tests/SnapshotEditorTests.cs`

**Interfaces:**
- Consumes: `SnapshotRules.IsEligible / SubtotalOf / UnitOf / ShownUnits / Warnings`, `SnapshotValuation.In` (Task 3); `SnapshotDebts.Compute / Merge`, `SnapshotDebtLine.Key` (Tasks 3–4); `SnapshotPrefill.Account / Rates`, `SnapshotChecks.Problem`, `SnapshotRefusedException` (Task 5); `BudgetStore.AddSnapshot / UpdateSnapshot / SaveUnitSettings` (Tasks 6–7); `UnitSettings`, `SnapshotData` (Task 8); `SnapshotText` (Task 10).
- Produces:
  - `SnapshotEditorViewModel.ForNew(BudgetStore, AssetsViewModel)`, `ForExisting(BudgetStore, AssetsViewModel, SnapshotId)`; properties `Title`, `IsNew`, `Date`, `DateError`, `Groups` (`SnapshotFieldGroup(string Title, IReadOnlyList<SnapshotAccountFieldViewModel> Fields)`), `Debts`, `Receivables`, `HasNoDebts`, `HasNoReceivables`, `Rates`, `PreviewText`, `SaveError`, `CanSave`, `SaveCommand`, `CancelCommand`.
  - `SnapshotAccountFieldViewModel` (`Account`, `Name`, `UnitText`, `IsValued`, `CurrencyChoices`, `AmountText`, `CurrencyText`, `AmountError`, `CurrencyError`, `WarningText`).
  - `SnapshotLineFieldViewModel` (`Name`, `UnitText`, `AmountText`, `AmountError`, `IsCorrected`, `CanGoBack`, `BackToComputedCommand`).
  - `SnapshotRateFieldViewModel` (`Unit`, `Label`, `MainText`, `Text`, `Error`).
  - `AssetsViewModel.NewSnapshotCommand`, `AssetsViewModel.EditSnapshot(SnapshotId)`, `SnapshotRowViewModel.EditCommand`.

- [ ] **Step 1: Add the strings**

| Name | English | Turkish |
|---|---|---|
| `Snapshots_New` | + New snapshot | + Yeni sayım |
| `Snapshots_First` | Take the first snapshot | İlk sayımı yap |
| `SnapshotEditor_TitleNew` | New snapshot | Yeni sayım |
| `SnapshotEditor_TitleEdit` | Edit snapshot | Sayımı düzenle |
| `SnapshotEditor_RateLabel` | 1 {0} = | 1 {0} = |
| `SnapshotEditor_Preview` | Net worth: {0} | Net varlık: {0} |
| `SnapshotEditor_BackToComputed` | ↺ Back to computed | ↺ Hesaplanana dön |
| `SnapshotEditor_Corrected` | corrected by hand | elle düzeltildi |
| `SnapshotEditor_Warning` | Purchases and sales say {0}, this snapshot says {1} | Alım satımlara göre {0}, bu sayımda {1} |
| `SnapshotEditor_NoLines` | None | Yok |
| `Unit_Grams` | g | gr |

- [ ] **Step 2: Write the failing test**

Create `tests/HomeCoffer.App.Tests/SnapshotEditorTests.cs`:

```csharp
using System.Globalization;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.App.ViewModels;
using HomeCoffer.Domain.Assets;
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
        Assert.Equal(Strings.Unit_Grams, Field(editor, _gold).UnitText);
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
}
```

- [ ] **Step 3: Run test to verify it fails**

Run: `dotnet test --project tests/HomeCoffer.App.Tests`
Expected: build FAIL — `SnapshotEditorViewModel` and `NewSnapshotCommand` do not exist.

- [ ] **Step 4: Write the implementation**

Create `src/HomeCoffer.App/ViewModels/SnapshotEditorViewModel.cs`:

```csharp
using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Data;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Snapshots;

namespace HomeCoffer.App.ViewModels;

/// <summary>The account fields of one subtotal in the snapshot dialog.</summary>
public sealed record SnapshotFieldGroup(string Title, IReadOnlyList<SnapshotAccountFieldViewModel> Fields);

/// <summary>One account's figure: a balance, grams, a quantity of currency, or an amount in a chosen currency.</summary>
public sealed partial class SnapshotAccountFieldViewModel : ObservableObject
{
    private readonly IReadOnlyList<CurrencyOption> _currencies;
    private readonly Action _changed;

    internal SnapshotAccountFieldViewModel(AssetState state, SnapshotAccountLine? line, IReadOnlyList<CurrencyOption> currencies, Action changed)
    {
        State = state;
        _currencies = currencies;
        _changed = changed;
        var asset = state.Asset;
        Name = asset.Name;
        IsValued = asset.Kind.IsValued();
        UnitText = asset.Kind == AssetKind.Metal ? Strings.Unit_Grams : asset.Kind.HoldsCurrency() ? asset.HeldCurrency!.Value.Code : "";
        CurrencyChoices = currencies.Select(c => c.Display).ToArray();
        AmountText = line?.Amount.ToString(CultureInfo.CurrentCulture) ?? "";
        var currency = line?.Currency ?? asset.CostCurrency;
        CurrencyText = currencies.FirstOrDefault(c => c.Currency == currency)?.Display ?? currency.Code;
    }

    internal AssetState State { get; }

    public AssetId Account => State.Asset.Id;

    public string Name { get; }

    /// <summary>"g", the held currency, or empty for valued kinds (they choose a currency).</summary>
    public string UnitText { get; }

    /// <summary>Investment, home, car or other: an amount in a chosen currency.</summary>
    public bool IsValued { get; }

    public IReadOnlyList<string> CurrencyChoices { get; }

    [ObservableProperty]
    public partial string AmountText { get; set; } = "";

    [ObservableProperty]
    public partial string CurrencyText { get; set; } = "";

    [ObservableProperty]
    public partial string? AmountError { get; private set; }

    [ObservableProperty]
    public partial string? CurrencyError { get; private set; }

    /// <summary>"Purchases and sales say 20 g, this snapshot says 22 g"; null when they agree.</summary>
    [ObservableProperty]
    public partial string? WarningText { get; internal set; }

    /// <summary>The unit of the figure; null while a valued account's currency is unknown.</summary>
    internal ValuationUnit? Unit => IsValued
        ? CurrencyCatalog.Find(_currencies, CurrencyText)?.Currency is { } currency ? ValuationUnit.Of(currency) : null
        : SnapshotRules.UnitOf(State.Asset, new SnapshotAccountLine(Account, 0));

    partial void OnAmountTextChanged(string value) => _changed();

    partial void OnCurrencyTextChanged(string value) => _changed();

    /// <summary>The figure as a line, or null with the errors shown.</summary>
    internal SnapshotAccountLine? Parse()
    {
        var amount = InputNumber.ParseDecimal(AmountText, out var bad);
        var currency = IsValued ? CurrencyCatalog.Find(_currencies, CurrencyText)?.Currency : null;
        AmountError = bad ? InputNumber.ErrorFor(AmountText, Strings.CardEditor_NotANumber)
            : amount is not { } value ? Strings.CardEditor_Required
            : value < 0 && State.Asset.Kind != AssetKind.BankAccount ? Strings.Snapshot_Negative
            : null;
        CurrencyError = IsValued && currency is null ? Strings.Editor_CurrencyUnknown : null;
        return AmountError is null && CurrencyError is null ? new SnapshotAccountLine(Account, amount!.Value, currency) : null;
    }
}

/// <summary>A debt or receivable line; typing marks it corrected, "Back to computed" restores the computed amount.</summary>
public sealed partial class SnapshotLineFieldViewModel : ObservableObject
{
    private readonly Money? _computed;
    private readonly Action _changed;
    private bool _quiet = true;

    internal SnapshotLineFieldViewModel(SnapshotDebtLine line, Money? computed, Action changed)
    {
        Line = line;
        _computed = computed;
        _changed = changed;
        Name = SnapshotText.LineName(line);
        UnitText = line.Amount.Currency.Code;
        AmountText = Text(line.Amount.Amount);
        IsCorrected = line.Corrected;
        _quiet = false;
    }

    internal SnapshotDebtLine Line { get; }

    public string Name { get; }

    public string UnitText { get; }

    [ObservableProperty]
    public partial string AmountText { get; set; } = "";

    [ObservableProperty]
    public partial string? AmountError { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanGoBack))]
    public partial bool IsCorrected { get; private set; }

    /// <summary>Corrected, and the line's source still computes an amount on this date.</summary>
    public bool CanGoBack => IsCorrected && _computed is not null;

    partial void OnAmountTextChanged(string value)
    {
        if (!_quiet)
        {
            IsCorrected = true;
        }

        _changed();
    }

    [RelayCommand]
    private void BackToComputed()
    {
        if (_computed is not { } computed)
        {
            return;
        }

        _quiet = true;
        AmountText = Text(computed.Amount);
        IsCorrected = false;
        _quiet = false;
        _changed();
    }

    /// <summary>The line with the typed amount, or null with the error shown.</summary>
    internal SnapshotDebtLine? Parse()
    {
        var amount = InputNumber.ParseDecimal(AmountText, out var bad);
        AmountError = bad ? InputNumber.ErrorFor(AmountText, Strings.CardEditor_NotANumber)
            : amount is not { } value ? Strings.CardEditor_Required
            : value < 0 ? Strings.CardEditor_NotNegative
            : null;
        return AmountError is null
            ? Line with { Amount = new Money(amount!.Value, Line.Amount.Currency), Corrected = IsCorrected }
            : null;
    }

    private static string Text(decimal amount) => amount.ToString(CultureInfo.CurrentCulture);
}

/// <summary>"1 USD = [40] TRY": one rate, shown in the main currency.</summary>
public sealed partial class SnapshotRateFieldViewModel : ObservableObject
{
    private readonly Action _changed;

    internal SnapshotRateFieldViewModel(ValuationUnit unit, ValuationUnit main, string text, Action changed)
    {
        Unit = unit;
        Label = DisplayText.Format(Strings.SnapshotEditor_RateLabel, SnapshotText.Unit(unit));
        MainText = SnapshotText.Unit(main);
        _changed = changed;
        Text = text;
    }

    public ValuationUnit Unit { get; }

    public string Label { get; }

    public string MainText { get; }

    [ObservableProperty]
    public partial string Text { get; set; } = "";

    [ObservableProperty]
    public partial string? Error { get; private set; }

    partial void OnTextChanged(string value) => _changed();

    internal decimal? Parse()
    {
        var rate = InputNumber.ParseDecimal(Text, out var bad);
        Error = bad ? InputNumber.ErrorFor(Text, Strings.CardEditor_NotANumber)
            : rate is not { } value ? Strings.Snapshot_RateRequired
            : value <= 0 ? Strings.CardEditor_Positive
            : null;
        return Error is null ? rate : null;
    }
}

/// <summary>
/// Take or edit a snapshot: the date, a figure for every account held on it, the debt and receivable lines, and the
/// rates. Changing the date recounts the eligible accounts (typed figures stay) and the lines that were not corrected.
/// </summary>
public sealed partial class SnapshotEditorViewModel : ObservableObject
{
    private readonly BudgetStore _store;
    private readonly AssetsViewModel _screen;
    private readonly Snapshot? _existing;
    private readonly SnapshotId _id;
    private readonly IReadOnlyList<AssetState> _states;
    private readonly IReadOnlyDictionary<AssetId, AssetState> _byId;
    private readonly IReadOnlyList<Snapshot> _others;
    private readonly SnapshotSources _sources;
    private readonly Currency _main;
    private readonly ValuationUnit _mainUnit;
    private readonly IReadOnlyList<ValuationUnit> _units;
    private readonly IReadOnlyList<CurrencyOption> _currencies;
    private bool _ready;
    private DateOnly _builtFor;
    private Snapshot? _snapshot;

    private SnapshotEditorViewModel(BudgetStore store, AssetsViewModel screen, Snapshot? existing)
    {
        _store = store;
        _screen = screen;
        _existing = existing;
        _id = existing?.Id ?? SnapshotId.New();
        _states = store.LoadAssetStates();
        _byId = _states.ToDictionary(s => s.Asset.Id);
        _others = store.LoadSnapshots().Where(s => s.Id != _id).ToArray();
        _sources = SnapshotData.Sources(store);
        _main = UnitSettings.Main(store);
        _mainUnit = ValuationUnit.Of(_main);
        _units = UnitSettings.Units(store, _main);
        _currencies = CurrencyCatalog.Options(UnitSettings.CurrenciesInUse(store));
        IsNew = existing is null;
        Title = IsNew ? Strings.SnapshotEditor_TitleNew : Strings.SnapshotEditor_TitleEdit;
        _builtFor = existing?.Date ?? screen.Today;
        Date = _builtFor.ToDateTime(TimeOnly.MinValue);
        BuildAccounts(existing?.Accounts ?? []);
        BuildLines(existing?.Lines ?? Compute(_builtFor));
        _ready = true;
        Update();
    }

    public static SnapshotEditorViewModel ForNew(BudgetStore store, AssetsViewModel screen)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(screen);
        return new SnapshotEditorViewModel(store, screen, null);
    }

    /// <exception cref="InvalidOperationException">No snapshot has this id.</exception>
    public static SnapshotEditorViewModel ForExisting(BudgetStore store, AssetsViewModel screen, SnapshotId id)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(screen);
        return new SnapshotEditorViewModel(store, screen, store.LoadSnapshots().Single(s => s.Id == id));
    }

    public string Title { get; }

    public bool IsNew { get; }

    public ObservableCollection<SnapshotFieldGroup> Groups { get; } = [];

    public ObservableCollection<SnapshotLineFieldViewModel> Debts { get; } = [];

    public ObservableCollection<SnapshotLineFieldViewModel> Receivables { get; } = [];

    public ObservableCollection<SnapshotRateFieldViewModel> Rates { get; } = [];

    [ObservableProperty]
    public partial DateTime? Date { get; set; }

    [ObservableProperty]
    public partial string? DateError { get; private set; }

    [ObservableProperty]
    public partial bool HasNoDebts { get; private set; }

    [ObservableProperty]
    public partial bool HasNoReceivables { get; private set; }

    /// <summary>"Net worth: 56,000 TRY · 1,400 USD · 18.67 g gold" while the form is valid.</summary>
    [ObservableProperty]
    public partial string? PreviewText { get; private set; }

    [ObservableProperty]
    public partial string? SaveError { get; private set; }

    [ObservableProperty]
    public partial bool CanSave { get; private set; }

    partial void OnDateChanged(DateTime? value) => Update();

    [RelayCommand]
    private void Save()
    {
        Update();
        if (!CanSave || _snapshot is not { } snapshot)
        {
            return;
        }

        try
        {
            if (!UnitSettings.IsSaved(_store))
            {
                _store.SaveUnitSettings(_main, _units);
            }

            if (_existing is null)
            {
                _store.AddSnapshot(snapshot);
            }
            else
            {
                _store.UpdateSnapshot(snapshot);
            }

            _screen.CloseDialog(changed: true);
        }
        catch (SnapshotRefusedException refusal)
        {
            SaveError = SnapshotText.Problem(refusal.Problem);
        }
        catch (Exception error) when (error is InvalidOperationException or ArgumentException or KeyNotFoundException)
        {
            SaveError = Strings.Editor_SaveFailed;
        }
    }

    [RelayCommand]
    private void Cancel() => _screen.CloseDialog();

    private IReadOnlyList<SnapshotDebtLine> Compute(DateOnly date) => SnapshotDebts.Compute(_sources, date, _store.Calendar);

    /// <summary>One field per account held on the date; a field already shown keeps what was typed.</summary>
    private void BuildAccounts(IReadOnlyList<SnapshotAccountLine> given)
    {
        var kept = Groups.SelectMany(g => g.Fields).ToDictionary(f => f.Account);
        var fields = _states.Where(s => SnapshotRules.IsEligible(s, _builtFor))
            .Select(s => kept.GetValueOrDefault(s.Asset.Id) ?? new SnapshotAccountFieldViewModel(s,
                given.FirstOrDefault(l => l.Account == s.Asset.Id) ?? SnapshotPrefill.Account(s, _builtFor, _others), _currencies, Update))
            .ToArray();
        Groups.Clear();
        foreach (var group in fields.GroupBy(f => SnapshotRules.SubtotalOf(f.State.Asset.Kind)).OrderBy(g => g.Key))
        {
            Groups.Add(new SnapshotFieldGroup(SnapshotText.SubtotalName(group.Key), group.ToArray()));
        }
    }

    private void BuildLines(IReadOnlyList<SnapshotDebtLine> lines)
    {
        var computed = Compute(_builtFor).ToDictionary(l => l.Key);
        Debts.Clear();
        Receivables.Clear();
        foreach (var line in lines)
        {
            var field = new SnapshotLineFieldViewModel(line, computed.GetValueOrDefault(line.Key)?.Amount, Update);
            (line.Side == DebtSide.Debt ? Debts : Receivables).Add(field);
        }

        HasNoDebts = Debts.Count == 0;
        HasNoReceivables = Receivables.Count == 0;
    }

    /// <summary>A rate field per unit the dialog needs; typed rates stay, new ones start from the last known rate.</summary>
    private void BuildRates(IEnumerable<SnapshotAccountFieldViewModel> fields, IEnumerable<SnapshotLineFieldViewModel> lines)
    {
        var figureUnits = fields.Select(f => f.Unit).Where(u => u is not null).Select(u => u!.Value)
            .Concat(lines.Select(l => ValuationUnit.Of(l.Line.Amount.Currency)));
        var wanted = SnapshotRules.ShownUnits(_mainUnit, _units, figureUnits);
        if (wanted.SequenceEqual(Rates.Select(r => r.Unit)))
        {
            return;
        }

        var typed = Rates.ToDictionary(r => r.Unit, r => r.Text);
        var prefill = new RateTable(SnapshotPrefill.Rates(_builtFor, _others));
        Rates.Clear();
        foreach (var unit in wanted)
        {
            var text = typed.TryGetValue(unit, out var kept)
                ? kept
                : (_existing?.Rates.ShownIn(unit, _mainUnit) ?? prefill.ShownIn(unit, _mainUnit))?.ToString(CultureInfo.CurrentCulture) ?? "";
            Rates.Add(new SnapshotRateFieldViewModel(unit, _mainUnit, text, Update));
        }
    }

    private void Update()
    {
        if (!_ready)
        {
            return;
        }

        // Rebuilding sets field texts, which call back here: hold those calls until this pass ends.
        _ready = false;
        try
        {
            Validate();
        }
        finally
        {
            _ready = true;
        }
    }

    private void Validate()
    {
        SaveError = null;
        PreviewText = null;
        _snapshot = null;
        CanSave = false;
        if (Date is not { } picked)
        {
            DateError = Strings.CardEditor_Required;
            return;
        }

        var date = DateOnly.FromDateTime(picked);
        if (date != _builtFor)
        {
            var current = Debts.Concat(Receivables).Select(f => f.Parse() ?? f.Line).ToArray();
            _builtFor = date;
            BuildAccounts([]);
            BuildLines(SnapshotDebts.Merge(current, Compute(date)));
        }

        DateError = date > _screen.Today ? Strings.Asset_InFuture
            : _others.Any(s => s.Date == date) ? Strings.Snapshot_DateTaken
            : null;
        var fields = Groups.SelectMany(g => g.Fields).ToArray();
        var accounts = fields.Select(f => f.Parse()).ToArray();
        for (var i = 0; i < fields.Length; i++)
        {
            fields[i].WarningText = accounts[i] is { } line && SnapshotRules.Warnings(date, [line], _byId) is [var warning]
                ? DisplayText.Format(Strings.SnapshotEditor_Warning, AssetText.Quantity(fields[i].State.Asset, warning.Held),
                    AssetText.Quantity(fields[i].State.Asset, warning.Counted))
                : null;
        }

        var lineFields = Debts.Concat(Receivables).ToArray();
        var lines = lineFields.Select(f => f.Parse()).ToArray();
        BuildRates(fields, lineFields);
        var shown = Rates.Select(r => (r.Unit, Rate: r.Parse())).ToArray();
        if (DateError is not null || accounts.Any(a => a is null) || lines.Any(l => l is null) || shown.Any(r => r.Rate is null))
        {
            return;
        }

        var snapshot = new Snapshot(_id, date, RateTable.FromShown(_mainUnit, shown.ToDictionary(r => r.Unit, r => r.Rate!.Value)),
            accounts.Select(a => a!).ToArray(), lines.Select(l => l!).ToArray());
        if (SnapshotChecks.Problem(snapshot, _screen.Today, _others.Select(s => s.Date), _byId) is { } problem)
        {
            SaveError = SnapshotText.Problem(problem);
            return;
        }

        var assets = _byId.ToDictionary(p => p.Key, p => p.Value.Asset);
        PreviewText = DisplayText.Format(Strings.SnapshotEditor_Preview,
            SnapshotText.Totals(_units.Select(u => SnapshotValuation.In(snapshot, u, assets)), t => t.NetWorth));
        _snapshot = snapshot;
        CanSave = true;
    }
}
```

In `src/HomeCoffer.App/ViewModels/AssetsViewModel.cs` add:

```csharp
    [RelayCommand]
    private void NewSnapshot() => Dialog = SnapshotEditorViewModel.ForNew(_store, this);

    internal void EditSnapshot(SnapshotId snapshot) => Dialog = SnapshotEditorViewModel.ForExisting(_store, this, snapshot);
```

In `src/HomeCoffer.App/ViewModels/SnapshotRowViewModel.cs` add:

```csharp
    [RelayCommand]
    private void Edit() => _screen.EditSnapshot(Id);
```

In `src/HomeCoffer.App/Views/AssetsView.axaml`:

- Replace the `Snapshots_Title` `TextBlock` with a header row:

```xml
          <Grid ColumnDefinitions="*,Auto">
            <TextBlock Text="{x:Static res:Strings.Snapshots_Title}" FontSize="12" FontWeight="Bold" LetterSpacing="1" Foreground="#1E3A5F"
                       VerticalAlignment="Center" />
            <Button Grid.Column="1" Content="{x:Static res:Strings.Snapshots_New}" Command="{Binding NewSnapshotCommand}"
                    Background="#1E3A5F" Foreground="White" FontWeight="SemiBold" />
          </Grid>
```

- Replace the `Snapshots_None` `TextBlock` with:

```xml
          <StackPanel Orientation="Horizontal" Spacing="12" IsVisible="{Binding HasNoSnapshots}">
            <TextBlock Text="{x:Static res:Strings.Snapshots_None}" Foreground="#4B5563" VerticalAlignment="Center" />
            <Button Content="{x:Static res:Strings.Snapshots_First}" Command="{Binding NewSnapshotCommand}" />
          </StackPanel>
```

- In the row details, put an Edit button before the Delete button:

```xml
                            <Button Content="{x:Static res:Strings.Card_Edit}" Command="{Binding EditCommand}" />
```

- Add the dialog template inside `ContentControl.DataTemplates`, first:

```xml
        <DataTemplate DataType="vm:SnapshotEditorViewModel">
          <Border Background="#73111827">
            <Border Background="White" CornerRadius="14" MaxWidth="820" Margin="16" Padding="20" VerticalAlignment="Center"
                    BoxShadow="0 20 50 0 #40000000">
              <DockPanel MaxHeight="880">
                <Grid DockPanel.Dock="Top" ColumnDefinitions="*,Auto" Margin="0,0,0,12">
                  <TextBlock Text="{Binding Title}" FontSize="18" FontWeight="Bold" Foreground="#111827" />
                  <Button Grid.Column="1" Content="✕" Width="44" Height="44" Background="Transparent" Command="{Binding CancelCommand}"
                          AutomationProperties.Name="{x:Static res:Strings.Modal_Close}" HotKey="Escape" />
                </Grid>
                <StackPanel DockPanel.Dock="Bottom" Spacing="8" Margin="0,12,0,0">
                  <TextBlock Text="{Binding PreviewText}" FontWeight="SemiBold" TextWrapping="Wrap"
                             IsVisible="{Binding PreviewText, Converter={x:Static ObjectConverters.IsNotNull}}" />
                  <TextBlock Classes="fieldError" Text="{Binding SaveError}" IsVisible="{Binding SaveError, Converter={x:Static ObjectConverters.IsNotNull}}" />
                  <StackPanel Orientation="Horizontal" Spacing="8" HorizontalAlignment="Right">
                    <Button Content="{x:Static res:Strings.Editor_Cancel}" Command="{Binding CancelCommand}" />
                    <Button Content="{x:Static res:Strings.Editor_Save}" Command="{Binding SaveCommand}" IsEnabled="{Binding CanSave}"
                            Background="#1E3A5F" Foreground="White" FontWeight="SemiBold" IsDefault="True" />
                  </StackPanel>
                </StackPanel>
                <ScrollViewer>
                  <StackPanel Spacing="14" Margin="0,0,12,0">
                    <StackPanel Spacing="4" MaxWidth="260" HorizontalAlignment="Left">
                      <TextBlock Classes="fieldLabel" Text="{x:Static res:Strings.Modal_Date}" />
                      <CalendarDatePicker SelectedDate="{Binding Date}" HorizontalAlignment="Stretch" AutomationProperties.Name="{x:Static res:Strings.Modal_Date}" />
                      <TextBlock Classes="fieldError" Text="{Binding DateError}" IsVisible="{Binding DateError, Converter={x:Static ObjectConverters.IsNotNull}}" />
                    </StackPanel>

                    <ItemsControl ItemsSource="{Binding Groups}">
                      <ItemsControl.ItemsPanel><ItemsPanelTemplate><StackPanel Spacing="12" /></ItemsPanelTemplate></ItemsControl.ItemsPanel>
                      <ItemsControl.ItemTemplate>
                        <DataTemplate x:DataType="vm:SnapshotFieldGroup">
                          <StackPanel Spacing="6">
                            <TextBlock Text="{Binding Title}" Classes="fieldLabel" />
                            <ItemsControl ItemsSource="{Binding Fields}">
                              <ItemsControl.ItemTemplate>
                                <DataTemplate x:DataType="vm:SnapshotAccountFieldViewModel">
                                  <StackPanel Spacing="2" Margin="0,0,0,6">
                                    <Grid ColumnDefinitions="200,160,Auto,180" ColumnSpacing="8">
                                      <TextBlock Text="{Binding Name}" VerticalAlignment="Center" TextWrapping="Wrap" />
                                      <TextBox Grid.Column="1" Text="{Binding AmountText}" AutomationProperties.Name="{Binding Name}" />
                                      <TextBlock Grid.Column="2" Text="{Binding UnitText}" VerticalAlignment="Center" Classes="caption" />
                                      <AutoCompleteBox Grid.Column="3" Text="{Binding CurrencyText}" ItemsSource="{Binding CurrencyChoices}" FilterMode="Contains"
                                                       IsVisible="{Binding IsValued}" AutomationProperties.Name="{x:Static res:Strings.Editor_Currency}" />
                                    </Grid>
                                    <TextBlock Classes="fieldError" Text="{Binding AmountError}" IsVisible="{Binding AmountError, Converter={x:Static ObjectConverters.IsNotNull}}" />
                                    <TextBlock Classes="fieldError" Text="{Binding CurrencyError}" IsVisible="{Binding CurrencyError, Converter={x:Static ObjectConverters.IsNotNull}}" />
                                    <TextBlock Classes="caption" Text="{Binding WarningText}" Foreground="#B45309"
                                               IsVisible="{Binding WarningText, Converter={x:Static ObjectConverters.IsNotNull}}" />
                                  </StackPanel>
                                </DataTemplate>
                              </ItemsControl.ItemTemplate>
                            </ItemsControl>
                          </StackPanel>
                        </DataTemplate>
                      </ItemsControl.ItemTemplate>
                    </ItemsControl>

                    <TextBlock Classes="fieldLabel" Text="{x:Static res:Strings.Snapshot_Debts}" />
                    <TextBlock Classes="caption" Text="{x:Static res:Strings.SnapshotEditor_NoLines}" IsVisible="{Binding HasNoDebts}" />
                    <ItemsControl ItemsSource="{Binding Debts}" ItemTemplate="{StaticResource SnapshotLineField}" />
                    <TextBlock Classes="fieldLabel" Text="{x:Static res:Strings.Subtotal_Receivables}" />
                    <TextBlock Classes="caption" Text="{x:Static res:Strings.SnapshotEditor_NoLines}" IsVisible="{Binding HasNoReceivables}" />
                    <ItemsControl ItemsSource="{Binding Receivables}" ItemTemplate="{StaticResource SnapshotLineField}" />

                    <TextBlock Classes="fieldLabel" Text="{x:Static res:Strings.Snapshot_Rates}" />
                    <ItemsControl ItemsSource="{Binding Rates}">
                      <ItemsControl.ItemTemplate>
                        <DataTemplate x:DataType="vm:SnapshotRateFieldViewModel">
                          <StackPanel Spacing="2" Margin="0,0,0,6">
                            <StackPanel Orientation="Horizontal" Spacing="8">
                              <TextBlock Text="{Binding Label}" Width="110" VerticalAlignment="Center" />
                              <TextBox Text="{Binding Text}" Width="160" AutomationProperties.Name="{Binding Label}" />
                              <TextBlock Text="{Binding MainText}" VerticalAlignment="Center" />
                            </StackPanel>
                            <TextBlock Classes="fieldError" Text="{Binding Error}" IsVisible="{Binding Error, Converter={x:Static ObjectConverters.IsNotNull}}" />
                          </StackPanel>
                        </DataTemplate>
                      </ItemsControl.ItemTemplate>
                    </ItemsControl>
                  </StackPanel>
                </ScrollViewer>
              </DockPanel>
            </Border>
          </Border>
        </DataTemplate>
```

- Add the line template to `UserControl.Resources`:

```xml
    <DataTemplate x:Key="SnapshotLineField" x:DataType="vm:SnapshotLineFieldViewModel">
      <StackPanel Spacing="2" Margin="0,0,0,6">
        <Grid ColumnDefinitions="200,160,Auto,*" ColumnSpacing="8">
          <TextBlock Text="{Binding Name}" VerticalAlignment="Center" TextWrapping="Wrap" />
          <TextBox Grid.Column="1" Text="{Binding AmountText}" AutomationProperties.Name="{Binding Name}" />
          <TextBlock Grid.Column="2" Text="{Binding UnitText}" VerticalAlignment="Center" Classes="caption" />
          <StackPanel Grid.Column="3" Orientation="Horizontal" Spacing="8" IsVisible="{Binding IsCorrected}">
            <TextBlock Text="{x:Static res:Strings.SnapshotEditor_Corrected}" Classes="caption" VerticalAlignment="Center" />
            <Button Content="{x:Static res:Strings.SnapshotEditor_BackToComputed}" Command="{Binding BackToComputedCommand}"
                    IsVisible="{Binding CanGoBack}" Background="Transparent" Foreground="#1E3A5F" />
          </StackPanel>
        </Grid>
        <TextBlock Classes="fieldError" Text="{Binding AmountError}" IsVisible="{Binding AmountError, Converter={x:Static ObjectConverters.IsNotNull}}" />
      </StackPanel>
    </DataTemplate>
```

- [ ] **Step 5: Run tests to verify they pass**

Run: `dotnet build HomeCoffer.slnx && dotnet test --project tests/HomeCoffer.App.Tests`
Expected: PASS.

- [ ] **Step 6: Commit**

```bash
git add src/HomeCoffer.App tests/HomeCoffer.App.Tests/SnapshotEditorTests.cs
git commit -m "Take and edit snapshots in one dialog with computed lines and rates"
```

---

### Task 12: The Units dialog

**Files:**
- Create: `src/HomeCoffer.App/ViewModels/UnitsEditorViewModel.cs`
- Modify: `src/HomeCoffer.App/ViewModels/AssetsViewModel.cs`
- Modify: `src/HomeCoffer.App/Views/AssetsView.axaml`
- Modify: `src/HomeCoffer.App/Resources/Strings.resx`, `Strings.tr.resx`
- Test: `tests/HomeCoffer.App.Tests/UnitsEditorTests.cs`

**Interfaces:**
- Consumes: `BudgetStore.SaveUnitSettings` (Task 6); `UnitSettings` (Task 8); `SnapshotText.Unit` (Task 10).
- Produces: `UnitsEditorViewModel(BudgetStore, AssetsViewModel)` with `CurrencyChoices`, `AddChoices`, `MainCurrencyText`, `MainCurrencyError`, `Units` (`UnitRowViewModel(ValuationUnit Unit, string Text, bool CanRemove, IRelayCommand RemoveCommand, string RemoveLabel)`), `AddText`, `AddError`, `AddCommand`, `SaveError`, `CanSave`, `SaveCommand`, `CancelCommand`; `AssetsViewModel.EditUnitsCommand`.

- [ ] **Step 1: Add the strings**

| Name | English | Turkish |
|---|---|---|
| `Snapshots_Units` | Units… | Birimler… |
| `UnitsEditor_Title` | Units | Birimler |
| `UnitsEditor_Main` | Main currency | Ana para birimi |
| `UnitsEditor_MainHint` | Rates are shown and entered in the main currency. | Kurlar ana para biriminde gösterilir ve girilir. |
| `UnitsEditor_Units` | Net worth is shown in | Net varlık şu birimlerde gösterilir |
| `UnitsEditor_Add` | Add | Ekle |
| `UnitsEditor_AddLabel` | Unit to add | Eklenecek birim |
| `UnitsEditor_Remove` | Remove | Kaldır |
| `UnitsEditor_RemoveLabel` | Remove {0} | {0} birimini kaldır |
| `Unit_GoldGramsChoice` | Grams of gold | Gram altın |

- [ ] **Step 2: Write the failing test**

Create `tests/HomeCoffer.App.Tests/UnitsEditorTests.cs`:

```csharp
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
        Assert.Equal(["TRY", "USD", Strings.Unit_GoldGrams], editor.Units.Select(u => u.Text));
        Assert.Equal([false, true, true], editor.Units.Select(u => u.CanRemove));
        Assert.Equal(Strings.Unit_GoldGramsChoice, editor.AddChoices[0]);
        Assert.True(editor.CanSave);
    }

    [Fact]
    public void Units_are_added_and_removed_then_saved_for_the_household()
    {
        var editor = Open();

        editor.Units.Single(u => u.Unit == ValuationUnit.Usd).RemoveCommand.Execute(null);
        editor.AddText = Display("EUR");
        editor.AddCommand.Execute(null);
        editor.AddText = Strings.Unit_GoldGramsChoice;
        editor.AddCommand.Execute(null);
        editor.AddText = "nothing";
        editor.AddCommand.Execute(null);
        Assert.Equal(Strings.Editor_CurrencyUnknown, editor.AddError);

        editor.SaveCommand.Execute(null);

        Assert.Null(_screen.Dialog);
        Assert.Equal(Try, Store.MainCurrency);
        Assert.Equal([ValuationUnit.Of(Try), ValuationUnit.GoldGram, ValuationUnit.Parse("EUR")], Store.ValuationUnits);
        Assert.Equal(["TRY", Strings.Unit_GoldGrams, "EUR"], _screen.UnitHeaders);
    }

    [Fact]
    public void A_new_main_currency_joins_the_list_and_the_old_one_becomes_removable()
    {
        var editor = Open();
        editor.Units.Single(u => u.Unit == ValuationUnit.Usd).RemoveCommand.Execute(null);

        editor.MainCurrencyText = Display("USD");

        Assert.Equal(["USD", "TRY", Strings.Unit_GoldGrams], editor.Units.Select(u => u.Text));
        Assert.Equal([false, true, true], editor.Units.Select(u => u.CanRemove));
        editor.MainCurrencyText = "nothing";
        Assert.Equal(Strings.Editor_CurrencyUnknown, editor.MainCurrencyError);
        Assert.False(editor.CanSave);
    }
}
```

- [ ] **Step 3: Run test to verify it fails**

Run: `dotnet test --project tests/HomeCoffer.App.Tests`
Expected: build FAIL — `UnitsEditorViewModel` and `EditUnitsCommand` do not exist.

- [ ] **Step 4: Write the implementation**

Create `src/HomeCoffer.App/ViewModels/UnitsEditorViewModel.cs`:

```csharp
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Data;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Snapshots;

namespace HomeCoffer.App.ViewModels;

/// <summary>One valuation unit in the Units dialog; the main currency cannot be removed.</summary>
public sealed record UnitRowViewModel(ValuationUnit Unit, string Text, bool CanRemove, IRelayCommand RemoveCommand, string RemoveLabel);

/// <summary>The household's main currency and the units net worth is shown in. A new main currency joins the list.</summary>
public sealed partial class UnitsEditorViewModel : ObservableObject
{
    private readonly BudgetStore _store;
    private readonly AssetsViewModel _screen;
    private readonly IReadOnlyList<CurrencyOption> _currencies;
    private readonly List<ValuationUnit> _units;
    private readonly bool _ready;
    private Currency? _main;

    public UnitsEditorViewModel(BudgetStore store, AssetsViewModel screen)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _screen = screen ?? throw new ArgumentNullException(nameof(screen));
        _currencies = CurrencyCatalog.Options(UnitSettings.CurrenciesInUse(store));
        var main = UnitSettings.Main(store);
        _units = [.. UnitSettings.Units(store, main)];
        CurrencyChoices = _currencies.Select(c => c.Display).ToArray();
        AddChoices = [Strings.Unit_GoldGramsChoice, .. CurrencyChoices];
        MainCurrencyText = _currencies.FirstOrDefault(c => c.Currency == main)?.Display ?? main.Code;
        _ready = true;
        Update();
    }

    public IReadOnlyList<string> CurrencyChoices { get; }

    /// <summary>Grams of gold, then every currency.</summary>
    public IReadOnlyList<string> AddChoices { get; }

    public ObservableCollection<UnitRowViewModel> Units { get; } = [];

    [ObservableProperty]
    public partial string MainCurrencyText { get; set; } = "";

    [ObservableProperty]
    public partial string? MainCurrencyError { get; private set; }

    [ObservableProperty]
    public partial string AddText { get; set; } = "";

    [ObservableProperty]
    public partial string? AddError { get; private set; }

    [ObservableProperty]
    public partial string? SaveError { get; private set; }

    [ObservableProperty]
    public partial bool CanSave { get; private set; }

    partial void OnMainCurrencyTextChanged(string value) => Update();

    partial void OnAddTextChanged(string value) => AddError = null;

    [RelayCommand]
    private void Add()
    {
        var unit = AddText.Trim() == Strings.Unit_GoldGramsChoice ? ValuationUnit.GoldGram
            : CurrencyCatalog.Find(_currencies, AddText)?.Currency is { } currency ? ValuationUnit.Of(currency)
            : (ValuationUnit?)null;
        if (unit is not { } added)
        {
            AddError = Strings.Editor_CurrencyUnknown;
            return;
        }

        if (!_units.Contains(added))
        {
            _units.Add(added);
        }

        AddText = "";
        Update();
    }

    [RelayCommand]
    private void Save()
    {
        if (!CanSave || _main is not { } main)
        {
            return;
        }

        try
        {
            _store.SaveUnitSettings(main, _units);
            _screen.CloseDialog(changed: true);
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException)
        {
            SaveError = Strings.Editor_SaveFailed;
        }
    }

    [RelayCommand]
    private void Cancel() => _screen.CloseDialog();

    private void Remove(ValuationUnit unit)
    {
        _units.Remove(unit);
        Update();
    }

    private void Update()
    {
        if (!_ready)
        {
            return;
        }

        _main = CurrencyCatalog.Find(_currencies, MainCurrencyText)?.Currency;
        MainCurrencyError = _main is null ? Strings.Editor_CurrencyUnknown : null;
        var main = _main is { } m ? ValuationUnit.Of(m) : (ValuationUnit?)null;
        if (main is { } chosen && !_units.Contains(chosen))
        {
            _units.Insert(0, chosen);
        }

        Units.Clear();
        foreach (var unit in _units)
        {
            var text = SnapshotText.Unit(unit);
            Units.Add(new UnitRowViewModel(unit, text, unit != main, new RelayCommand(() => Remove(unit)),
                DisplayText.Format(Strings.UnitsEditor_RemoveLabel, text)));
        }

        CanSave = _main is not null;
    }
}
```

In `src/HomeCoffer.App/ViewModels/AssetsViewModel.cs` add:

```csharp
    [RelayCommand]
    private void EditUnits() => Dialog = new UnitsEditorViewModel(_store, this);
```

In `src/HomeCoffer.App/Views/AssetsView.axaml`:

- In the snapshots header row, put the two buttons in a horizontal `StackPanel` in column 1, the Units button first:

```xml
            <StackPanel Grid.Column="1" Orientation="Horizontal" Spacing="8">
              <Button Content="{x:Static res:Strings.Snapshots_Units}" Command="{Binding EditUnitsCommand}" />
              <Button Content="{x:Static res:Strings.Snapshots_New}" Command="{Binding NewSnapshotCommand}"
                      Background="#1E3A5F" Foreground="White" FontWeight="SemiBold" />
            </StackPanel>
```

- Add the dialog template inside `ContentControl.DataTemplates`:

```xml
        <DataTemplate DataType="vm:UnitsEditorViewModel">
          <Border Background="#73111827">
            <Border Background="White" CornerRadius="14" MaxWidth="480" Margin="16" Padding="20" VerticalAlignment="Center" BoxShadow="0 20 50 0 #40000000">
              <StackPanel Spacing="14">
                <Grid ColumnDefinitions="*,Auto">
                  <TextBlock Text="{x:Static res:Strings.UnitsEditor_Title}" FontSize="18" FontWeight="Bold" Foreground="#111827" />
                  <Button Grid.Column="1" Content="✕" Width="44" Height="44" Background="Transparent" Command="{Binding CancelCommand}"
                          AutomationProperties.Name="{x:Static res:Strings.Modal_Close}" HotKey="Escape" />
                </Grid>
                <StackPanel Spacing="4">
                  <TextBlock Classes="fieldLabel" Text="{x:Static res:Strings.UnitsEditor_Main}" />
                  <AutoCompleteBox Text="{Binding MainCurrencyText}" ItemsSource="{Binding CurrencyChoices}" FilterMode="Contains"
                                   AutomationProperties.Name="{x:Static res:Strings.UnitsEditor_Main}" AttachedToVisualTree="OnFirstFieldAttached" />
                  <TextBlock Classes="caption" Text="{x:Static res:Strings.UnitsEditor_MainHint}" TextWrapping="Wrap" />
                  <TextBlock Classes="fieldError" Text="{Binding MainCurrencyError}" IsVisible="{Binding MainCurrencyError, Converter={x:Static ObjectConverters.IsNotNull}}" />
                </StackPanel>
                <StackPanel Spacing="4">
                  <TextBlock Classes="fieldLabel" Text="{x:Static res:Strings.UnitsEditor_Units}" />
                  <ItemsControl ItemsSource="{Binding Units}">
                    <ItemsControl.ItemTemplate>
                      <DataTemplate x:DataType="vm:UnitRowViewModel">
                        <Grid ColumnDefinitions="*,Auto" Margin="0,0,0,4">
                          <TextBlock Text="{Binding Text}" VerticalAlignment="Center" />
                          <Button Grid.Column="1" Content="{x:Static res:Strings.UnitsEditor_Remove}" Command="{Binding RemoveCommand}"
                                  IsVisible="{Binding CanRemove}" AutomationProperties.Name="{Binding RemoveLabel}"
                                  Foreground="#B91C1C" Background="Transparent" />
                        </Grid>
                      </DataTemplate>
                    </ItemsControl.ItemTemplate>
                  </ItemsControl>
                  <Grid ColumnDefinitions="*,Auto" ColumnSpacing="8">
                    <AutoCompleteBox Text="{Binding AddText}" ItemsSource="{Binding AddChoices}" FilterMode="Contains"
                                     AutomationProperties.Name="{x:Static res:Strings.UnitsEditor_AddLabel}" />
                    <Button Grid.Column="1" Content="{x:Static res:Strings.UnitsEditor_Add}" Command="{Binding AddCommand}" />
                  </Grid>
                  <TextBlock Classes="fieldError" Text="{Binding AddError}" IsVisible="{Binding AddError, Converter={x:Static ObjectConverters.IsNotNull}}" />
                </StackPanel>
                <TextBlock Classes="fieldError" Text="{Binding SaveError}" IsVisible="{Binding SaveError, Converter={x:Static ObjectConverters.IsNotNull}}" />
                <StackPanel Orientation="Horizontal" Spacing="8" HorizontalAlignment="Right">
                  <Button Content="{x:Static res:Strings.Editor_Cancel}" Command="{Binding CancelCommand}" />
                  <Button Content="{x:Static res:Strings.Editor_Save}" Command="{Binding SaveCommand}" IsEnabled="{Binding CanSave}"
                          Background="#1E3A5F" Foreground="White" FontWeight="SemiBold" IsDefault="True" />
                </StackPanel>
              </StackPanel>
            </Border>
          </Border>
        </DataTemplate>
```

- [ ] **Step 5: Run tests to verify they pass**

Run: `dotnet build HomeCoffer.slnx && dotnet test --project tests/HomeCoffer.App.Tests`
Expected: PASS.

- [ ] **Step 6: Commit**

```bash
git add src/HomeCoffer.App tests/HomeCoffer.App.Tests/UnitsEditorTests.cs
git commit -m "Choose the main currency and the valuation units"
```

---

### Task 13: Demo data, spec deviations, full verification and the manual checklist

**Files:**
- Modify: `src/HomeCoffer.App/Demo/DemoData.cs`
- Modify: `tests/HomeCoffer.App.Tests/DemoDataTests.cs`
- Modify: `docs/superpowers/specs/2026-12-04-asset-snapshots-design.md`

**Interfaces:**
- Consumes: everything above; `SnapshotData.Sources`, `SnapshotPrefill.Account`, `SnapshotDebts.Compute`, `RateTable.FromShown`, `BudgetStore.SaveUnitSettings / AddSnapshot`.
- Produces: the demo seeds a wallet, a bank account, unit settings (TRY, USD, grams of gold) and two snapshots.

- [ ] **Step 1: Write the failing test**

In `tests/HomeCoffer.App.Tests/DemoDataTests.cs`:

- Add `using HomeCoffer.Domain.Snapshots;`.
- In `The_demo_budget_has_a_gold_account_with_a_purchase_and_a_value`, replace `var state = Assert.Single(store.LoadAssetStates());` with `var state = Assert.Single(store.LoadAssetStates(), s => s.Asset.Kind == AssetKind.Metal);` and drop the now-redundant `Assert.Equal(AssetKind.Metal, state.Asset.Kind);`.
- Add:

```csharp
    [Fact]
    public void The_demo_budget_has_cash_a_bank_account_and_two_snapshots()
    {
        using var database = BudgetDatabase.OpenInMemory();
        var today = new DateOnly(2026, 6, 10);
        var store = new BudgetStore(database, TimeProvider.System);

        DemoData.Seed(store, today);

        var lira = Currency.Parse("TRY");
        var balances = store.LoadAssetStates().Where(s => s.Asset.Kind.IsBalance()).Select(s => s.Asset).ToArray();
        Assert.Equal([AssetKind.Cash, AssetKind.BankAccount], balances.Select(a => a.Kind));
        Assert.All(balances, a => Assert.Equal(lira, a.HeldCurrency));
        Assert.Equal(lira, store.MainCurrency);
        Assert.Equal([ValuationUnit.Of(lira), ValuationUnit.Usd, ValuationUnit.GoldGram], store.ValuationUnits);

        var month = store.Calendar.MonthOf(today);
        var snapshots = store.LoadSnapshots();
        Assert.Equal([store.Calendar.RangeOf(month.Previous()).Start, store.Calendar.RangeOf(month).Start], snapshots.Select(s => s.Date));
        Assert.All(snapshots, s =>
        {
            Assert.Equal(3, s.Accounts.Count);
            Assert.Contains(s.Lines, l => l.Source == DebtSource.Loan);
            Assert.NotNull(SnapshotValuation.In(s, ValuationUnit.Usd, store.LoadAssetStates().ToDictionary(a => a.Asset.Id, a => a.Asset)));
        });
    }
```

- [ ] **Step 2: Run test to verify it fails**

Run: `dotnet test --project tests/HomeCoffer.App.Tests`
Expected: FAIL — the demo has no cash account, settings or snapshots.

- [ ] **Step 3: Write the implementation**

In `src/HomeCoffer.App/Demo/DemoData.cs`:

- Add `using HomeCoffer.App.ViewModels;` and `using HomeCoffer.Domain.Snapshots;`.
- Extend the class summary's sentence with: "a wallet and a bank account are counted, with the gold, in two snapshots (first day of last month and of this month)."
- Append to the end of `Seed`:

```csharp
        // A wallet and a bank account, counted with the gold in two snapshots; debt lines are computed, rates are fictional.
        var wallet = new Asset(AssetId.New(), N("Wallet", "Cüzdan"), AssetKind.Cash, lira, lira);
        var bank = new Asset(AssetId.New(), N("Bank account", "Banka hesabı"), AssetKind.BankAccount, lira, lira);
        store.AddAsset(wallet);
        store.AddAsset(bank);
        var tryUnit = ValuationUnit.Of(lira);
        store.SaveUnitSettings(lira, [tryUnit, ValuationUnit.Usd, ValuationUnit.GoldGram]);
        var sources = SnapshotData.Sources(store);
        var goldState = store.LoadAssetState(gold.Id);
        void AddSnapshot(BudgetMonth month, decimal cash, decimal balance, decimal usd, decimal goldGram)
        {
            var date = calendar.RangeOf(month).Start;
            var goldLine = SnapshotPrefill.Account(goldState, date, [])!;
            var rates = RateTable.FromShown(tryUnit, new Dictionary<ValuationUnit, decimal>
            {
                [ValuationUnit.Usd] = usd, [ValuationUnit.GoldGram] = goldGram,
            });
            store.AddSnapshot(new Snapshot(SnapshotId.New(), date, rates,
                [new SnapshotAccountLine(wallet.Id, cash), new SnapshotAccountLine(bank.Id, balance), goldLine],
                SnapshotDebts.Compute(sources, date, calendar)));
        }

        AddSnapshot(current.Previous(), 3500, 42000, 40, 3000);
        AddSnapshot(current, 4200, 45500, 41, 3100);
```

  (`current` is the existing local for the current budget month.)

- [ ] **Step 4: Run tests to verify they pass**

Run: `dotnet test --project tests/HomeCoffer.App.Tests`
Expected: PASS.

- [ ] **Step 5: Write the agreed deviations into the spec**

In `docs/superpowers/specs/2026-12-04-asset-snapshots-design.md`:

- In "Main currency", replace "When missing, it is set on first use to `CurrencyCatalog.DefaultFor(currencies in use)` and saved." (it spans two lines) with "When missing, it is computed as `CurrencyCatalog.DefaultFor(currencies in use)`; it is saved, with the valuation units, the first time a snapshot or the Units dialog is saved (opening a screen writes nothing)."
- In "Architecture → Domain", replace the `SnapshotEligibility` and `SnapshotDraft` bullets with "`SnapshotRules` — subtotals, units, which accounts a snapshot dated D counts, quantity on a date, snapshot figures as value records and balances, quantity warnings." and "`SnapshotChecks` — the rules every saved snapshot keeps (`SnapshotProblem`), run by both the dialog and the store; the dialog parses its own fields."
- In "Architecture → Storage", replace "`MainCurrency` / `SaveMainCurrency`, `ValuationUnits` / `SaveValuationUnits`" with "`MainCurrency`, `ValuationUnits`, `SaveUnitSettings` (one `SettingsChanged` row), `CountDates`, `IsCounted`".
- Append a section before "Out of scope":

```markdown
## Decisions made while planning

- The store requires a rate for every unit the snapshot's figures use; the dialog also asks for the valuation units and the
  main currency. An older snapshot without a rate for a unit added later shows "—" in that column.
- A card's line is its latest statement of a month up to the snapshot's month, minus the payments of that month dated on
  or before the snapshot (a later statement already includes an unpaid earlier one).
- The overdue-payments lines cover the expense item cells of the snapshot date's budget year.
- A personal debt or receivable counts from its start month (it has no start date). Lines that compute to 0 are left out.
- A cash or bank account's close date must be after the latest snapshot that counts it.
- The balances of open cash and bank accounts (latest snapshot) join the per-currency total at the top of the screen.
- A trade-based account's kind and held currency also lock once a snapshot counts it.
- Rates shown in the main currency are rounded to 8 decimals.
- The Close dialog returns to the screen, also when opened from the account dialog.
```

- [ ] **Step 6: Run the full verification**

Run: `dotnet build HomeCoffer.slnx && dotnet test --solution HomeCoffer.slnx`
Expected: build with 0 warnings, every test project PASS. Fix anything that fails before committing.

Then search for leftovers: `grep -rn "TODO\|TBD\|IsCurrencyKind" src tests` (excluding `bin`/`obj`) must print nothing.

- [ ] **Step 7: Commit**

```bash
git add src/HomeCoffer.App/Demo/DemoData.cs tests/HomeCoffer.App.Tests/DemoDataTests.cs docs/superpowers/specs/2026-12-04-asset-snapshots-design.md
git commit -m "Seed demo snapshots and record the planning decisions in the spec"
```

- [ ] **Step 8: Hand over the manual checklist**

Do not run the app. Put this checklist in the pull request description for the user, who runs it:

1. Back up `~/.local/share/HomeCoffer/homecoffer.db` first: the first start migrates it to version 6.
2. Start the app; the third tab reads "Net worth history" ("Varlık Geçmişi" in Turkish) and Ctrl+3 opens it.
3. With no snapshot: "No snapshots yet." and "Take the first snapshot" show; existing accounts are unchanged.
4. Units…: the main currency is your most used currency; remove and add units; save; the table's columns follow.
5. Add a "Cash" and a "Bank account" account: only name and currency are asked; they appear first under "Cash and bank" as "Not counted yet".
6. New snapshot: every held account has a field, gold in grams, valued accounts with a currency; loans, cards, personal records and overdue payments are listed; rates are asked as "1 USD = … TRY". Type a wrong gold quantity and see the warning; clear a rate and see "Rate required"; type over a debt line, change the date, and see it kept with "↺ Back to computed".
7. Save: a row appears with net worth in every unit; open it (click or Enter) and check totals, figures, lines, rates; Edit and Delete work (Delete asks first).
8. The cash and bank boxes show the counted balance and date; the top total includes them. A home, car or investment counted in the snapshot shows that figure as its value when newer than its value records.
9. Close the bank account on a day before the snapshot: refused with the reason; close it after: it moves to the closed list with its date; open it and Reopen.
10. Try to delete a counted account or change its currency: refused with the reason.
11. Esc cancels and Enter saves in every new dialog; decimal commas work in Turkish.

---

## Execution notes

- Tasks run in order; each ends green and committed. Tasks 1–5 touch only the domain, 6–7 only storage, 8–13 the app.
- If an earlier task's interface turns out to need a change, change it in that task's files, fix its tests, and note the change in the commit message.
