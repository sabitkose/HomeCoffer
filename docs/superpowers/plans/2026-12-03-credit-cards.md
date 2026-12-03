# Credit Cards Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Users define credit cards on a new Debts screen, enter each month's statement there, and pay statements
from a new CARD PAYMENTS section of the payment tracking grid that never enters the income/expense totals.

**Architecture:** Cards are a domain entity of their own (`HomeCoffer.Domain.Cards`). Realized cells are stored
by a shared `LineId` (item or card), so cards reuse `CellRecord`, sub-entries, realize and undo. A pure
`CardPlan` computes each month's plan (statement, else estimate plus carry-over); `CardEvaluator` turns it into a
`CardCell`; `CardRows` builds the section next to the unchanged `PaymentGrid`. Storage moves to schema version 2
(new `cards` and `card_statements` tables; `cell_records`/`sub_entries` rebuilt with `line_id`). The app gets a
shell with a top screen switcher, a Debts screen with card boxes and two dialogs, and the card section in the grid.

**Tech Stack:** .NET 10, C# (field-backed `init` accessors as in `Item`), Avalonia 11 with compiled bindings,
CommunityToolkit.Mvvm source generators, Microsoft.Data.Sqlite (hand-written SQL), xunit v3 on
Microsoft.Testing.Platform.

**Spec:** `docs/superpowers/specs/2026-12-03-credit-cards-design.md`

## Global Constraints

- Everything in the repository is in English (code, comments, commit messages, docs). UI strings go in
  `src/HomeCoffer.App/Resources/Strings.resx` (English) **and** `Strings.tr.resx` (Turkish), same key in both.
- MIT-compatible dependencies only; this plan adds no package.
- Amounts are `decimal` in `Money`; never `double`. Database amounts are invariant-culture text (`Codec.Amount`).
- Every store write is one transaction with exactly one `change_log` row (use the existing `Write(kind, payload, apply)`).
- Never edit migration script 1; add script 2.
- Commits use the repository's configured noreply e-mail. End every commit message with:
  `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`
- Build must stay free of warnings: `TreatWarningsAsErrors` is on in `Directory.Build.props`, so any warning fails the build.
- Run the whole suite with `dotnet test --solution HomeCoffer.slnx` from the repository root. One class:
  `dotnet test --project tests/<Project> --filter-class "<Namespace>.<Class>"`.
- Card payments never enter Income / Expense / Difference totals and have no potential amount.
- Deviations from the spec agreed while planning (apply them, and update the spec in Task 11):
  - `CellEvaluator` is not split; `CardEvaluator` repeats its two-line overdue rule. `PaymentGrid` is unchanged;
    the card section is built by a separate `CardRows.Build`. `CardCell` is its own record, not a `CellView` subtype.
  - Close card / Delete live in the card dialog (like Delete in the item dialog), not on the card box.
  - The demo card is named "Credit card" / "Kredi kartı" (no real bank product names in the repository).

---

## File map

| File | Responsibility |
|---|---|
| `src/HomeCoffer.Domain/Tracking/LineId.cs` (new) | Identity of a line that owns cells (item or card) |
| `src/HomeCoffer.Domain/Tracking/CellRecord.cs` | Keyed by `LineId`; new `Start` factory |
| `src/HomeCoffer.Domain/Tracking/PaymentGrid.cs` | Record lookup by `LineId` |
| `src/HomeCoffer.Domain/Cards/CardId.cs` (new) | Card identity, converts to `LineId` |
| `src/HomeCoffer.Domain/Cards/Card.cs` (new) | Card fields, due date of a month, start month rule |
| `src/HomeCoffer.Domain/Cards/Statement.cs` (new) | A card's statement for one month |
| `src/HomeCoffer.Domain/Cards/CardPlan.cs` (new) | Monthly plan, carry-over, statement month choice |
| `src/HomeCoffer.Domain/Cards/CardCell.cs` (new) | Card cell view + `CardEvaluator` |
| `src/HomeCoffer.Domain/Cards/CardRows.cs` (new) | CARD PAYMENTS rows of a budget year |
| `src/HomeCoffer.Domain/Cards/CardDraft.cs` (new) | Card dialog values and validation |
| `src/HomeCoffer.Data/Migrations.cs` | Script 2 |
| `src/HomeCoffer.Data/BudgetStore.Records.cs` | `line_id`, records of a month range, item-or-card entries |
| `src/HomeCoffer.Data/BudgetStore.Cards.cs` (new) | Card and statement reads/writes |
| `src/HomeCoffer.Data/Payload.cs` | `WriteNumberOrNull` made internal |
| `src/HomeCoffer.App/ViewModels/CardCellDetailsViewModel.cs` (new) | Card cell dialog |
| `src/HomeCoffer.App/ViewModels/CellViewModel.cs`, `LineRowViewModel.cs`, `PaymentTrackingViewModel.cs` | Card section |
| `src/HomeCoffer.App/ViewModels/DebtsViewModel.cs` (new) | Debts screen, card boxes |
| `src/HomeCoffer.App/ViewModels/CardEditorViewModel.cs` (new) | Add/edit/close/delete card dialog |
| `src/HomeCoffer.App/ViewModels/StatementEditorViewModel.cs` (new) | Update statement dialog |
| `src/HomeCoffer.App/ViewModels/ShellViewModel.cs` (new) | Screen switcher |
| `src/HomeCoffer.App/Views/DebtsView.axaml(.cs)` (new) | Debts screen |
| `src/HomeCoffer.App/Views/PaymentTrackingView.axaml` | Card section, card cell dialog |
| `src/HomeCoffer.App/Views/MainWindow.axaml(.cs)` | Shell, Ctrl+1/Ctrl+2 |
| `src/HomeCoffer.App/Demo/DemoData.cs` | Demo card |
| `src/HomeCoffer.App/Formatting/InputNumber.cs` (new) | Shared culture-aware number parsing for dialogs |

---

### Task 1: Key cell records by line

**Files:**
- Create: `src/HomeCoffer.Domain/Tracking/LineId.cs`
- Modify: `src/HomeCoffer.Domain/Tracking/CellRecord.cs`
- Modify: `src/HomeCoffer.Domain/Tracking/PaymentGrid.cs:45-50`
- Modify: `src/HomeCoffer.Data/BudgetStore.Records.cs` (`RecordOf`, `ReadRecords`, `UndoRealization`, `AddEntry` signatures)
- Modify: `src/HomeCoffer.Data/BudgetStore.cs` (`HasRealizedCells`)
- Test: `tests/HomeCoffer.Domain.Tests/Tracking/CellRecordTests.cs`, `tests/HomeCoffer.Data.Tests/RecordStorageTests.cs:93`

**Interfaces:**
- Produces: `public readonly record struct LineId(Guid Value)` with `implicit operator LineId(ItemId)`;
  `CellRecord.Line` (replaces `CellRecord.ItemId`); `CellRecord.Start(LineId line, Currency currency, BudgetMonth month, Money? plannedNow, SubEntry first)`;
  `CellRecord.Restore(LineId line, …)`; store methods `RecordOf(LineId, BudgetMonth)`, `AddEntry(LineId, BudgetMonth, Money, DateOnly)`,
  `UndoRealization(LineId, BudgetMonth)`, `HasRealizedCells(LineId)`. Existing callers passing an `ItemId` keep compiling through the implicit conversion.

- [ ] **Step 1: Write the failing tests**

In `tests/HomeCoffer.Domain.Tests/Tracking/CellRecordTests.cs`, change the first test's assertion and add two tests:

```csharp
        Assert.Equal((LineId)itemId, record.Line);
```

```csharp
    [Fact]
    public void Starting_a_record_freezes_the_given_plan_and_keeps_the_first_entry()
    {
        var line = new LineId(Guid.NewGuid());

        var record = CellRecord.Start(line, Try, M(2026, 6), TL(12000), new SubEntry(TL(5000), D(2026, 6, 15)));

        Assert.Equal(line, record.Line);
        Assert.Equal(TL(12000), record.PlannedAtRealization);
        Assert.Equal(TL(5000), record.Actual);
    }

    [Fact]
    public void Starting_a_record_with_a_plan_in_another_currency_is_refused() =>
        Assert.Throws<ArgumentException>(() =>
            CellRecord.Start(new LineId(Guid.NewGuid()), Try, M(2026, 6), Dollars(10), new SubEntry(TL(100), D(2026, 6, 2))));
```

In `tests/HomeCoffer.Data.Tests/RecordStorageTests.cs` (`Records_of_a_year_are_only_those_in_its_months`):

```csharp
        Assert.Equal(
            new[] { ((LineId)_rent.Id, M(2026, 1)), ((LineId)_market.Id, M(2026, 12)) }.OrderBy(x => x.Item2),
            records.Select(r => (r.Line, r.Month)).OrderBy(x => x.Month));
```

- [ ] **Step 2: Run to verify they fail**

Run: `dotnet test --solution HomeCoffer.slnx`
Expected: build fails: `LineId` and `CellRecord.Line` / `CellRecord.Start` do not exist.

- [ ] **Step 3: Implement**

`src/HomeCoffer.Domain/Tracking/LineId.cs`:

```csharp
namespace HomeCoffer.Domain.Tracking;

/// <summary>
/// The identity of a grid line that owns cells: an item or a card. Realized cells are stored by line, so items and
/// cards share the cell record rules (entries, frozen plan, undo).
/// </summary>
public readonly record struct LineId(Guid Value)
{
    public static implicit operator LineId(ItemId id) => new(id.Value);
}
```

`CellRecord.cs` — replace the `ItemId` member and factories (keep `AddSubEntry`, `Actual`, `SubEntries` as they are):

```csharp
    private CellRecord(LineId line, Currency currency, BudgetMonth month, Money? plannedAtRealization)
    {
        Line = line;
        Currency = currency;
        Month = month;
        PlannedAtRealization = plannedAtRealization;
    }

    /// <summary>The item or card this cell belongs to.</summary>
    public LineId Line { get; }
```

```csharp
    /// <summary>Realizes an item cell with its first sub-entry; the cell counts as realized from now on.</summary>
    public static CellRecord WithSubEntry(Item item, BudgetMonth month, SubEntry first, PeriodCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(item);
        return Start(item.Id, item.Currency, month, CellEvaluator.CurrentPlan(item, month, calendar).Planned, first);
    }

    /// <summary>Realizes a cell of any line with its first sub-entry, freezing <paramref name="plannedNow"/>.</summary>
    public static CellRecord Start(LineId line, Currency currency, BudgetMonth month, Money? plannedNow, SubEntry first)
    {
        ArgumentNullException.ThrowIfNull(first);
        if (plannedNow is { } plan && plan.Currency != currency)
        {
            throw new ArgumentException($"The plan must be in {currency}.", nameof(plannedNow));
        }

        var record = new CellRecord(line, currency, month, plannedNow);
        record.AddSubEntry(first);
        return record;
    }
```

In `Restore`, rename the first parameter to `LineId line` and pass it to the constructor. Update the class summary's
"(item × budget month)" to "(line × budget month)".

`PaymentGrid.cs` lines 45-50:

```csharp
        var recordsByCell = records.ToDictionary(r => (r.Line, r.Month));
        var months = year.Months;
        var itemCells = items.ToDictionary(
            i => i.Id,
            i => (IReadOnlyList<CellView>)months
                .Select(m => CellEvaluator.Evaluate(i, m, recordsByCell.GetValueOrDefault(((LineId)i.Id, m)), today, calendar))
                .ToArray());
```

`BudgetStore.Records.cs`: change parameter types only (SQL stays on `item_id` until Task 4):
`RecordOf(LineId line, BudgetMonth month)` binding `Codec.Id(line.Value)`; `AddEntry(LineId line, …)` with
`var item = LoadItem(new ItemId(line.Value));` and every `itemId.Value` → `line.Value`; `UndoRealization(LineId line, …)`
likewise; in `ReadRecords` build `new LineId(Guid.Parse(first.Item))`.
`BudgetStore.cs`: `public bool HasRealizedCells(LineId id)` binding `Codec.Id(id.Value)`.

- [ ] **Step 4: Run all tests**

Run: `dotnet test --solution HomeCoffer.slnx`
Expected: all pass (176 existing + 2 new).

- [ ] **Step 5: Commit**

```bash
git add -A src tests
git commit -m "Key realized cells by line instead of item

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Task 2: Cards, statements and the monthly card plan

**Files:**
- Create: `src/HomeCoffer.Domain/Cards/CardId.cs`, `Card.cs`, `Statement.cs`, `CardPlan.cs`
- Test: `tests/HomeCoffer.Domain.Tests/Cards/CardFixture.cs`, `CardTests.cs`, `CardPlanTests.cs`

**Interfaces:**
- Consumes: `LineId`, `CellRecord.Start` (Task 1).
- Produces:
  - `CardId(Guid Value)` with `New()` and `implicit operator LineId(CardId)`.
  - `enum InterestPeriod { Monthly, Yearly }`.
  - `Card(CardId Id, string Name, Currency Currency, int DueDay, Money EstimatedStatement, BudgetMonth StartMonth)` with
    init properties `int? ClosingDay`, `Money? CreditLimit`, `Money? FutureInstallments`, `decimal? InterestRate`,
    `InterestPeriod InterestPeriod`, `BudgetMonth? ClosedMonth`; methods `bool IsActiveIn(BudgetMonth)`,
    `DateOnly DueDateIn(BudgetMonth, PeriodCalendar)`, `static BudgetMonth StartMonthFor(int dueDay, DateOnly today, PeriodCalendar)`.
  - `Statement(CardId Card, BudgetMonth Month, Money Amount, Money? Minimum = null)`.
  - `CardMonthPlan(Money Amount, Money CarryOver, Money? Minimum)`.
  - `CardPlan.PlanOf(Card, BudgetMonth, Statement?, CellRecord? previous) : CardMonthPlan?`,
    `CardPlan.SuggestedStatementMonth(Card, BudgetMonth current, Func<BudgetMonth, bool> isRealized) : BudgetMonth`,
    `CardPlan.StatementMonths(Card, BudgetMonth current, Func<BudgetMonth, bool> isRealized) : IReadOnlyList<BudgetMonth>`.

- [ ] **Step 1: Write the fixture and failing tests**

`tests/HomeCoffer.Domain.Tests/Cards/CardFixture.cs`:

```csharp
using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Tracking;
using MoneyValue = HomeCoffer.Domain.Monetary.Money;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Cards;

/// <summary>A TRY card due on the 15th, estimated at 12,000 a month, started January 2026.</summary>
internal static class CardFixture
{
    public static Card NewCard(int dueDay = 15, BudgetMonth? start = null) =>
        new(CardId.New(), "Card", Try, dueDay, TL(12000), start ?? M(2026, 1));

    /// <summary>A realized card cell: paid <paramref name="paid"/> against the frozen plan <paramref name="plan"/>.</summary>
    public static CellRecord Paid(Card card, BudgetMonth month, MoneyValue paid, MoneyValue? plan) =>
        CellRecord.Start(card.Id, card.Currency, month, plan, new SubEntry(paid, new DateOnly(month.Year, month.Month, 1)));
}
```

`tests/HomeCoffer.Domain.Tests/Cards/CardTests.cs`:

```csharp
using HomeCoffer.Domain.Cards;
using static HomeCoffer.Domain.Tests.Cards.CardFixture;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Cards;

public class CardTests
{
    [Fact]
    public void Due_day_31_falls_on_the_last_day_of_a_short_month()
    {
        var card = NewCard(dueDay: 31);

        Assert.Equal(D(2026, 2, 28), card.DueDateIn(M(2026, 2), Calendar));
        Assert.Equal(D(2026, 3, 31), card.DueDateIn(M(2026, 3), Calendar));
    }

    [Fact]
    public void A_card_starts_in_this_month_while_its_due_date_is_still_ahead()
    {
        Assert.Equal(M(2026, 12), Card.StartMonthFor(15, D(2026, 12, 3), Calendar));
        Assert.Equal(M(2026, 12), Card.StartMonthFor(15, D(2026, 12, 15), Calendar));
        Assert.Equal(M(2027, 1), Card.StartMonthFor(15, D(2026, 12, 20), Calendar));
    }

    [Fact]
    public void A_card_is_active_from_its_start_month_through_its_closed_month()
    {
        var card = NewCard(start: M(2026, 3)) with { ClosedMonth = M(2026, 8) };

        Assert.False(card.IsActiveIn(M(2026, 2)));
        Assert.True(card.IsActiveIn(M(2026, 3)));
        Assert.True(card.IsActiveIn(M(2026, 8)));
        Assert.False(card.IsActiveIn(M(2026, 9)));
    }

    [Fact]
    public void Invalid_card_values_are_refused()
    {
        Assert.Throws<ArgumentException>(() => new Card(CardId.New(), " ", Try, 15, TL(1), M(2026, 1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Card(CardId.New(), "Card", Try, 32, TL(1), M(2026, 1)));
        Assert.Throws<ArgumentException>(() => new Card(CardId.New(), "Card", Try, 15, TL(0), M(2026, 1)));
        Assert.Throws<ArgumentException>(() => new Card(CardId.New(), "Card", Try, 15, Dollars(10), M(2026, 1)));
        Assert.Throws<ArgumentException>(() => NewCard() with { CreditLimit = TL(0) });
        Assert.Throws<ArgumentException>(() => NewCard() with { FutureInstallments = TL(-1) });
        Assert.Throws<ArgumentOutOfRangeException>(() => NewCard() with { ClosingDay = 0 });
        Assert.Throws<ArgumentOutOfRangeException>(() => NewCard() with { InterestRate = -1m });
    }

    [Fact]
    public void A_statement_needs_a_positive_amount_and_a_minimum_not_above_it()
    {
        var card = NewCard();

        Assert.Throws<ArgumentException>(() => new Statement(card.Id, M(2026, 6), TL(0)));
        Assert.Throws<ArgumentException>(() => new Statement(card.Id, M(2026, 6), TL(100), TL(101)));
        Assert.Throws<ArgumentException>(() => new Statement(card.Id, M(2026, 6), TL(100), TL(0)));
        Assert.Throws<ArgumentException>(() => new Statement(card.Id, M(2026, 6), TL(100), Dollars(10)));
        Assert.Equal(TL(100), new Statement(card.Id, M(2026, 6), TL(100), TL(100)).Minimum);
    }
}
```

`tests/HomeCoffer.Domain.Tests/Cards/CardPlanTests.cs`:

```csharp
using HomeCoffer.Domain.Cards;
using static HomeCoffer.Domain.Tests.Cards.CardFixture;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Cards;

public class CardPlanTests
{
    private static readonly Card Bonus = NewCard();

    [Fact]
    public void No_plan_before_the_start_month_or_after_the_closed_month()
    {
        var closed = Bonus with { ClosedMonth = M(2026, 6) };

        Assert.Null(CardPlan.PlanOf(Bonus, M(2025, 12), null, null));
        Assert.NotNull(CardPlan.PlanOf(closed, M(2026, 6), null, null));
        Assert.Null(CardPlan.PlanOf(closed, M(2026, 7), null, null));
    }

    [Fact]
    public void A_month_with_a_statement_plans_the_statement_and_its_minimum()
    {
        var plan = CardPlan.PlanOf(Bonus, M(2026, 6), new Statement(Bonus.Id, M(2026, 6), TL(14500), TL(4350)), null)!;

        Assert.Equal(TL(14500), plan.Amount);
        Assert.Equal(TL(4350), plan.Minimum);
        Assert.True(plan.CarryOver.IsZero);
    }

    [Fact]
    public void A_month_without_a_statement_plans_the_estimate()
    {
        var plan = CardPlan.PlanOf(Bonus, M(2026, 7), null, null)!;

        Assert.Equal(TL(12000), plan.Amount);
        Assert.Null(plan.Minimum);
        Assert.True(plan.CarryOver.IsZero);
    }

    [Fact]
    public void A_partial_payment_carries_the_unpaid_part_into_the_next_month()
    {
        var june = Paid(Bonus, M(2026, 6), TL(5000), plan: TL(14500));

        var plan = CardPlan.PlanOf(Bonus, M(2026, 7), null, june)!;

        Assert.Equal(TL(9500), plan.CarryOver);
        Assert.Equal(TL(21500), plan.Amount);
    }

    [Fact]
    public void An_actual_statement_replaces_the_carry_over()
    {
        var june = Paid(Bonus, M(2026, 6), TL(5000), plan: TL(14500));

        var plan = CardPlan.PlanOf(Bonus, M(2026, 7), new Statement(Bonus.Id, M(2026, 7), TL(23000)), june)!;

        Assert.Equal(TL(23000), plan.Amount);
        Assert.True(plan.CarryOver.IsZero);
    }

    [Fact]
    public void Paying_in_full_or_more_carries_nothing()
    {
        Assert.True(CardPlan.PlanOf(Bonus, M(2026, 7), null, Paid(Bonus, M(2026, 6), TL(14500), TL(14500)))!.CarryOver.IsZero);
        Assert.True(CardPlan.PlanOf(Bonus, M(2026, 7), null, Paid(Bonus, M(2026, 6), TL(15000), TL(14500)))!.CarryOver.IsZero);
    }

    [Fact]
    public void An_unpaid_previous_month_carries_nothing()
    {
        Assert.True(CardPlan.PlanOf(Bonus, M(2026, 7), null, previous: null)!.CarryOver.IsZero);
    }

    [Fact]
    public void A_previous_record_without_a_plan_carries_nothing()
    {
        Assert.True(CardPlan.PlanOf(Bonus, M(2026, 7), null, Paid(Bonus, M(2026, 6), TL(100), plan: null))!.CarryOver.IsZero);
    }

    [Fact]
    public void December_carries_into_january()
    {
        var december = Paid(Bonus, M(2026, 12), TL(2000), plan: TL(12000));

        Assert.Equal(TL(10000), CardPlan.PlanOf(Bonus, M(2027, 1), null, december)!.CarryOver);
    }

    [Fact]
    public void The_suggested_statement_month_is_the_first_unpaid_month_from_now()
    {
        Assert.Equal(M(2026, 12), CardPlan.SuggestedStatementMonth(Bonus, M(2026, 12), _ => false));
        Assert.Equal(M(2027, 1), CardPlan.SuggestedStatementMonth(Bonus, M(2026, 12), m => m == M(2026, 12)));
        Assert.Equal(M(2027, 3), CardPlan.SuggestedStatementMonth(NewCard(start: M(2027, 3)), M(2026, 12), _ => false));
    }

    [Fact]
    public void Statement_months_are_the_unpaid_active_months_of_the_next_year()
    {
        var closed = Bonus with { ClosedMonth = M(2027, 2) };

        var months = CardPlan.StatementMonths(closed, M(2026, 12), m => m == M(2027, 1));

        Assert.Equal(new[] { M(2026, 12), M(2027, 2) }, months);
        Assert.Equal(13, CardPlan.StatementMonths(Bonus, M(2026, 12), _ => false).Count);
    }
}
```

- [ ] **Step 2: Run to verify they fail**

Run: `dotnet test --project tests/HomeCoffer.Domain.Tests`
Expected: build fails, `HomeCoffer.Domain.Cards` does not exist.

- [ ] **Step 3: Implement**

`src/HomeCoffer.Domain/Cards/CardId.cs`:

```csharp
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.Domain.Cards;

public readonly record struct CardId(Guid Value)
{
    public static CardId New() => new(Guid.NewGuid());

    public static implicit operator LineId(CardId id) => new(id.Value);
}
```

`src/HomeCoffer.Domain/Cards/Card.cs`:

```csharp
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Scheduling;

namespace HomeCoffer.Domain.Cards;

/// <summary>The period an informational interest rate is quoted for.</summary>
public enum InterestPeriod
{
    Monthly,
    Yearly,
}

/// <summary>
/// A credit card. Its statement payments appear in the CARD PAYMENTS section: one cell per budget month from
/// <see cref="StartMonth"/> through <see cref="ClosedMonth"/>, due on <see cref="DueDay"/>. Card payments are not
/// expenses (the purchases already are), so they never enter the totals.
/// </summary>
public sealed record Card
{
    public Card(CardId Id, string Name, Currency Currency, int DueDay, Money EstimatedStatement, BudgetMonth StartMonth)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(Name);
        ArgumentOutOfRangeException.ThrowIfLessThan(DueDay, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(DueDay, 31);
        if (EstimatedStatement.Currency != Currency || EstimatedStatement.Amount <= 0)
        {
            throw new ArgumentException($"The estimated statement must be a positive amount in {Currency}.", nameof(EstimatedStatement));
        }

        this.Id = Id;
        this.Name = Name;
        this.Currency = Currency;
        this.DueDay = DueDay;
        this.EstimatedStatement = EstimatedStatement;
        this.StartMonth = StartMonth;
    }

    public CardId Id { get; init; }

    public string Name { get; init; }

    public Currency Currency { get; init; }

    /// <summary>Day of month (1–31) the statement is due; the last day in shorter months.</summary>
    public int DueDay { get; init; }

    /// <summary>The plan of months without an actual statement.</summary>
    public Money EstimatedStatement { get; init; }

    /// <summary>The first month with a card cell; earlier months get no row.</summary>
    public BudgetMonth StartMonth { get; init; }

    /// <summary>Statement closing day (1–31). Stored only; used later for "spent with this card".</summary>
    public int? ClosingDay
    {
        get;
        init => field = value is < 1 or > 31 ? throw new ArgumentOutOfRangeException(nameof(ClosingDay)) : value;
    }

    public Money? CreditLimit
    {
        get;
        init => field = value is { } limit && (limit.Currency != Currency || limit.Amount <= 0)
            ? throw new ArgumentException($"The limit must be a positive amount in {Currency}.", nameof(CreditLimit))
            : value;
    }

    /// <summary>Instalments not on any statement yet.</summary>
    public Money? FutureInstallments
    {
        get;
        init => field = value is { } future && (future.Currency != Currency || future.Amount < 0)
            ? throw new ArgumentException($"Future instalments must be zero or more in {Currency}.", nameof(FutureInstallments))
            : value;
    }

    /// <summary>Informational interest rate in percent; never used in a calculation.</summary>
    public decimal? InterestRate
    {
        get;
        init => field = value is < 0 ? throw new ArgumentOutOfRangeException(nameof(InterestRate)) : value;
    }

    public InterestPeriod InterestPeriod { get; init; }

    /// <summary>The last month with a card cell, once the card is closed.</summary>
    public BudgetMonth? ClosedMonth { get; init; }

    public bool IsClosed => ClosedMonth is not null;

    public bool IsActiveIn(BudgetMonth month) => month >= StartMonth && (ClosedMonth is not { } closed || month <= closed);

    public DateOnly DueDateIn(BudgetMonth month, PeriodCalendar calendar) => DueDate(DueDay, month, calendar);

    /// <summary>The budget month of the first due date on or after <paramref name="today"/>.</summary>
    public static BudgetMonth StartMonthFor(int dueDay, DateOnly today, PeriodCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(calendar);
        var month = calendar.MonthOf(today);
        return DueDate(dueDay, month, calendar) >= today ? month : month.Next();
    }

    // Uses the item schedule rule so cards and items agree on due dates (short months, custom month start days).
    private static DateOnly DueDate(int dueDay, BudgetMonth month, PeriodCalendar calendar) =>
        Schedule.MonthBased(Frequency.Monthly, month, dueDay, ScheduleEnd.AfterOccurrences(1))
            .OccurrencesIn(calendar, calendar.YearOf(month))
            .Single()
            .DueDate!.Value;
}
```

`src/HomeCoffer.Domain/Cards/Statement.cs`:

```csharp
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;

namespace HomeCoffer.Domain.Cards;

/// <summary>A card's actual statement for the budget month its due date falls in.</summary>
public sealed record Statement
{
    public Statement(CardId Card, BudgetMonth Month, Money Amount, Money? Minimum = null)
    {
        if (Amount.Amount <= 0)
        {
            throw new ArgumentException("A statement must be positive.", nameof(Amount));
        }

        if (Minimum is { } minimum && (minimum.Currency != Amount.Currency || minimum.Amount <= 0 || minimum.Amount > Amount.Amount))
        {
            throw new ArgumentException("The minimum payment must be positive and not above the statement.", nameof(Minimum));
        }

        this.Card = Card;
        this.Month = Month;
        this.Amount = Amount;
        this.Minimum = Minimum;
    }

    public CardId Card { get; init; }

    public BudgetMonth Month { get; init; }

    public Money Amount { get; init; }

    public Money? Minimum { get; init; }
}
```

`src/HomeCoffer.Domain/Cards/CardPlan.cs`:

```csharp
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.Domain.Cards;

/// <summary>A card month's plan; <see cref="CarryOver"/> is already included in <see cref="Amount"/>.</summary>
public sealed record CardMonthPlan(Money Amount, Money CarryOver, Money? Minimum);

/// <summary>The planning rules of card statement payments.</summary>
public static class CardPlan
{
    /// <summary>How far ahead a statement may be entered.</summary>
    public const int StatementMonthsAhead = 12;

    /// <summary>
    /// The plan of a card month: the statement if one was entered; otherwise the estimate plus what was left unpaid
    /// last month (only when last month was realized below its frozen plan). Null outside the card's active months.
    /// Carry-over is never stored, so correcting last month's payment changes it.
    /// </summary>
    public static CardMonthPlan? PlanOf(Card card, BudgetMonth month, Statement? statement, CellRecord? previous)
    {
        ArgumentNullException.ThrowIfNull(card);
        if (!card.IsActiveIn(month))
        {
            return null;
        }

        var zero = Money.Zero(card.Currency);
        if (statement is not null)
        {
            return new CardMonthPlan(statement.Amount, zero, statement.Minimum);
        }

        var carry = previous is { PlannedAtRealization: { } frozen } && previous.Actual < frozen ? frozen - previous.Actual : zero;
        return new CardMonthPlan(card.EstimatedStatement + carry, carry, null);
    }

    /// <summary>The month "Update statement" opens on: the first unrealized month from now (not before the start).</summary>
    public static BudgetMonth SuggestedStatementMonth(Card card, BudgetMonth current, Func<BudgetMonth, bool> isRealized)
    {
        ArgumentNullException.ThrowIfNull(card);
        ArgumentNullException.ThrowIfNull(isRealized);
        var month = current < card.StartMonth ? card.StartMonth : current;
        while (isRealized(month))
        {
            month = month.Next();
        }

        return month;
    }

    /// <summary>Months a statement may be entered for: unrealized active months from now to 12 months ahead.</summary>
    public static IReadOnlyList<BudgetMonth> StatementMonths(Card card, BudgetMonth current, Func<BudgetMonth, bool> isRealized)
    {
        ArgumentNullException.ThrowIfNull(card);
        ArgumentNullException.ThrowIfNull(isRealized);
        return Enumerable.Range(0, StatementMonthsAhead + 1)
            .Select(current.AddMonths)
            .Where(m => card.IsActiveIn(m) && !isRealized(m))
            .ToArray();
    }
}
```

- [ ] **Step 4: Run tests**

Run: `dotnet test --project tests/HomeCoffer.Domain.Tests`
Expected: all pass.

- [ ] **Step 5: Commit**

```bash
git add src/HomeCoffer.Domain/Cards tests/HomeCoffer.Domain.Tests/Cards
git commit -m "Add cards, statements and the monthly card plan

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Task 3: Card cells and the CARD PAYMENTS rows

**Files:**
- Create: `src/HomeCoffer.Domain/Cards/CardCell.cs`, `src/HomeCoffer.Domain/Cards/CardRows.cs`
- Test: `tests/HomeCoffer.Domain.Tests/Cards/CardEvaluatorTests.cs`, `CardRowsTests.cs`

**Interfaces:**
- Consumes: `Card`, `Statement`, `CardPlan.PlanOf` (Task 2); `CellRecord`, `CellStatus`.
- Produces:
  - `CardCell(CardId Card, CellStatus Status, Money? Planned, Money? Actual, Money Effective, bool AdverseDeviation, Money? Deviation, Money CarryOver, Money? Minimum, bool BelowMinimum)`.
  - `CardEvaluator.Evaluate(Card card, BudgetMonth month, Statement? statement, CellRecord? record, CellRecord? previous, DateOnly today, PeriodCalendar calendar) : CardCell`.
  - `CardRow(Card Card, IReadOnlyList<CardCell> Cells, Money AnnualTotal)`.
  - `CardRows.Build(BudgetYear year, IReadOnlyList<Card> cards, IReadOnlyCollection<Statement> statements, IReadOnlyCollection<CellRecord> records, DateOnly today, PeriodCalendar calendar, bool showAll = false) : IReadOnlyList<CardRow>`
    — `records` must include the month before the year (for January's carry-over).

- [ ] **Step 1: Write failing tests**

`tests/HomeCoffer.Domain.Tests/Cards/CardEvaluatorTests.cs`:

```csharp
using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Tracking;
using static HomeCoffer.Domain.Tests.Cards.CardFixture;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Cards;

public class CardEvaluatorTests
{
    private static readonly Card Bonus = NewCard();

    private static CardCell Eval(Statement? statement, CellRecord? record, CellRecord? previous, DateOnly today) =>
        CardEvaluator.Evaluate(Bonus, M(2026, 6), statement, record, previous, today, Calendar);

    [Fact]
    public void An_unpaid_month_is_planned_until_its_due_date_then_overdue()
    {
        Assert.Equal(CellStatus.Planned, Eval(null, null, null, D(2026, 6, 15)).Status);
        Assert.Equal(CellStatus.Overdue, Eval(null, null, null, D(2026, 6, 16)).Status);
    }

    [Fact]
    public void A_month_outside_the_card_is_empty()
    {
        var cell = CardEvaluator.Evaluate(Bonus, M(2025, 12), null, null, null, D(2025, 12, 1), Calendar);

        Assert.Equal(CellStatus.Empty, cell.Status);
        Assert.True(cell.Effective.IsZero);
    }

    [Fact]
    public void A_planned_cell_reports_its_carry_over()
    {
        var may = Paid(Bonus, M(2026, 5), TL(3000), TL(12000));

        var cell = Eval(null, null, may, D(2026, 6, 1));

        Assert.Equal(TL(21000), cell.Planned);
        Assert.Equal(TL(9000), cell.CarryOver);
        Assert.Equal(TL(21000), cell.Effective);
    }

    [Fact]
    public void Paying_less_than_the_plan_is_an_adverse_deviation()
    {
        var statement = new Statement(Bonus.Id, M(2026, 6), TL(14500), TL(4350));
        var record = Paid(Bonus, M(2026, 6), TL(5000), TL(14500));

        var cell = Eval(statement, record, null, D(2026, 6, 20));

        Assert.Equal(CellStatus.Realized, cell.Status);
        Assert.True(cell.AdverseDeviation);
        Assert.Equal(TL(-9500), cell.Deviation);
        Assert.False(cell.BelowMinimum);
        Assert.Equal(TL(4350), cell.Minimum);
    }

    [Fact]
    public void Paying_more_than_the_plan_is_not_adverse()
    {
        var cell = Eval(null, Paid(Bonus, M(2026, 6), TL(13000), TL(12000)), null, D(2026, 6, 20));

        Assert.False(cell.AdverseDeviation);
        Assert.Equal(TL(1000), cell.Deviation);
    }

    [Fact]
    public void Paying_below_the_minimum_is_flagged()
    {
        var statement = new Statement(Bonus.Id, M(2026, 6), TL(14500), TL(4350));

        var cell = Eval(statement, Paid(Bonus, M(2026, 6), TL(4000), TL(14500)), null, D(2026, 6, 20));

        Assert.True(cell.BelowMinimum);
    }
}
```

`tests/HomeCoffer.Domain.Tests/Cards/CardRowsTests.cs`:

```csharp
using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Tracking;
using static HomeCoffer.Domain.Tests.Cards.CardFixture;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Cards;

public class CardRowsTests
{
    private static readonly BudgetYear Year2026 = new(2026, 1);

    [Fact]
    public void Each_card_gets_twelve_cells_and_an_annual_total()
    {
        var card = NewCard(start: M(2026, 11));

        var rows = CardRows.Build(Year2026, [card], [], [], D(2026, 11, 1), Calendar);

        var row = Assert.Single(rows);
        Assert.Equal(12, row.Cells.Count);
        Assert.Equal(CellStatus.Empty, row.Cells[9].Status);
        Assert.Equal(TL(24000), row.AnnualTotal);
    }

    [Fact]
    public void January_includes_what_december_of_the_previous_year_left_unpaid()
    {
        var card = NewCard(start: M(2025, 12));
        var december = Paid(card, M(2025, 12), TL(2000), TL(12000));

        var rows = CardRows.Build(Year2026, [card], [], [december], D(2026, 1, 1), Calendar);

        Assert.Equal(TL(10000), rows[0].Cells[0].CarryOver);
        Assert.Equal(TL(22000), rows[0].Cells[0].Planned);
    }

    [Fact]
    public void Statements_set_the_plan_of_their_month()
    {
        var card = NewCard();

        var rows = CardRows.Build(Year2026, [card], [new Statement(card.Id, M(2026, 3), TL(9000))], [], D(2026, 1, 1), Calendar);

        Assert.Equal(TL(9000), rows[0].Cells[2].Planned);
    }

    [Fact]
    public void A_card_with_nothing_in_the_year_is_hidden_unless_show_all()
    {
        var card = NewCard(start: M(2027, 2));

        Assert.Empty(CardRows.Build(Year2026, [card], [], [], D(2026, 1, 1), Calendar));
        Assert.Single(CardRows.Build(Year2026, [card], [], [], D(2026, 1, 1), Calendar, showAll: true));
    }

    [Fact]
    public void Item_records_are_ignored()
    {
        var card = NewCard();
        var rent = Monthly("Rent", ItemKind.Expense, TL(15000));
        var rentRecord = CellRecord.WithSubEntry(rent, M(2026, 1), new SubEntry(TL(15000), D(2026, 1, 5)), Calendar);

        var rows = CardRows.Build(Year2026, [card], [], [rentRecord], D(2026, 1, 1), Calendar);

        Assert.Equal(CellStatus.Planned, rows[0].Cells[0].Status);
    }
}
```

- [ ] **Step 2: Run to verify they fail**

Run: `dotnet test --project tests/HomeCoffer.Domain.Tests`
Expected: build fails, `CardEvaluator`/`CardRows` missing.

- [ ] **Step 3: Implement**

`src/HomeCoffer.Domain/Cards/CardCell.cs`:

```csharp
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.Domain.Cards;

/// <summary>Everything the grid and the cell dialog need to show one card payment cell.</summary>
/// <param name="Planned">The current plan, or the one frozen at realization. Null when the card is not active then.</param>
/// <param name="Effective">The actual amount if realized, else the plan, else zero. Never part of the totals.</param>
/// <param name="AdverseDeviation">Paid less than the plan (part of the statement carries over).</param>
/// <param name="CarryOver">Unpaid part of last month included in this month's current plan.</param>
/// <param name="Minimum">The minimum payment of this month's statement, if entered.</param>
/// <param name="BelowMinimum">Realized below <paramref name="Minimum"/>.</param>
public sealed record CardCell(
    CardId Card,
    CellStatus Status,
    Money? Planned,
    Money? Actual,
    Money Effective,
    bool AdverseDeviation,
    Money? Deviation,
    Money CarryOver,
    Money? Minimum,
    bool BelowMinimum);

/// <summary>Applies the card payment rules to one month. Status follows the item rules, with the card's due date.</summary>
public static class CardEvaluator
{
    public static CardCell Evaluate(Card card, BudgetMonth month, Statement? statement, CellRecord? record, CellRecord? previous,
        DateOnly today, PeriodCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(card);
        ArgumentNullException.ThrowIfNull(calendar);
        var zero = Money.Zero(card.Currency);
        var plan = CardPlan.PlanOf(card, month, statement, previous);
        var carry = plan?.CarryOver ?? zero;
        var minimum = statement?.Minimum;

        if (record is { SubEntries.Count: > 0 })
        {
            var actual = record.Actual;
            var planned = record.PlannedAtRealization;
            return new CardCell(card.Id, CellStatus.Realized, planned, actual, actual,
                AdverseDeviation: planned is { } p && actual < p,
                Deviation: planned is { } basis ? actual - basis : null,
                carry, minimum,
                BelowMinimum: minimum is { } min && actual < min);
        }

        if (plan is null)
        {
            return new CardCell(card.Id, CellStatus.Empty, null, null, zero, false, null, zero, null, false);
        }

        var overdue = today > calendar.RangeOf(month).End || card.DueDateIn(month, calendar) < today;
        return new CardCell(card.Id, overdue ? CellStatus.Overdue : CellStatus.Planned, plan.Amount, null, plan.Amount,
            false, null, carry, minimum, false);
    }
}
```

`src/HomeCoffer.Domain/Cards/CardRows.cs`:

```csharp
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.Domain.Cards;

public sealed record CardRow(Card Card, IReadOnlyList<CardCell> Cells, Money AnnualTotal);

/// <summary>The CARD PAYMENTS section of one budget year, in the given card order.</summary>
public static class CardRows
{
    /// <param name="records">Realized cells of the year and of the month before it (January's carry-over); others are ignored.</param>
    public static IReadOnlyList<CardRow> Build(BudgetYear year, IReadOnlyList<Card> cards, IReadOnlyCollection<Statement> statements,
        IReadOnlyCollection<CellRecord> records, DateOnly today, PeriodCalendar calendar, bool showAll = false)
    {
        ArgumentNullException.ThrowIfNull(cards);
        ArgumentNullException.ThrowIfNull(statements);
        ArgumentNullException.ThrowIfNull(records);
        var statementByCell = statements.ToDictionary(s => (s.Card, s.Month));
        var recordByCell = records.ToDictionary(r => (r.Line, r.Month));
        var rows = new List<CardRow>();
        foreach (var card in cards)
        {
            LineId line = card.Id;
            var cells = year.Months
                .Select(m => CardEvaluator.Evaluate(card, m, statementByCell.GetValueOrDefault((card.Id, m)),
                    recordByCell.GetValueOrDefault((line, m)), recordByCell.GetValueOrDefault((line, m.Previous())), today, calendar))
                .ToArray();
            if (showAll || cells.Any(c => c.Status != CellStatus.Empty))
            {
                rows.Add(new CardRow(card, cells, Money.Sum(cells.Select(c => c.Effective), card.Currency)));
            }
        }

        return rows;
    }
}
```

- [ ] **Step 4: Run tests**

Run: `dotnet test --project tests/HomeCoffer.Domain.Tests`
Expected: all pass.

- [ ] **Step 5: Commit**

```bash
git add src/HomeCoffer.Domain/Cards tests/HomeCoffer.Domain.Tests/Cards
git commit -m "Evaluate card payment cells and build their rows

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Task 4: Schema version 2 and line-keyed record storage

**Files:**
- Modify: `src/HomeCoffer.Data/Migrations.cs` (append script 2)
- Modify: `src/HomeCoffer.Data/BudgetStore.Records.cs` (SQL `item_id` → `line_id`, `LoadRecords(first, last)`)
- Modify: `src/HomeCoffer.Data/BudgetStore.cs` (`HasRealizedCells` SQL)
- Test: `tests/HomeCoffer.Data.Tests/BudgetDatabaseTests.cs`, `tests/HomeCoffer.Data.Tests/MigrationTests.cs` (new)

**Interfaces:**
- Consumes: Task 1 store signatures.
- Produces: tables `cards`, `card_statements`; `cell_records(line_id, month, planned_at_realization)`,
  `sub_entries(id, line_id, month, amount, date, seq)`; `BudgetStore.LoadRecords(BudgetMonth first, BudgetMonth last)`.
  `ReadRecords` reads the currency from items **or** cards.

- [ ] **Step 1: Write failing tests**

In `BudgetDatabaseTests.New_database_is_at_the_latest_schema_version` change to:

```csharp
        Assert.Equal(2, BudgetDatabase.LatestVersion);
        Assert.Equal(2L, database.Scalar("PRAGMA user_version;"));
```

`tests/HomeCoffer.Data.Tests/MigrationTests.cs`:

```csharp
using Microsoft.Data.Sqlite;
using static HomeCoffer.Data.Tests.StoreFixture;

namespace HomeCoffer.Data.Tests;

/// <summary>Opening a version-1 file brings it to version 2 without changing any stored cell.</summary>
public sealed class MigrationTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "homecoffer-tests", Guid.NewGuid().ToString("N"));

    private string DbPath => Path.Combine(_folder, "homecoffer.db");

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public void Version_1_cells_and_entries_survive_the_migration_unchanged()
    {
        var item = Guid.NewGuid();
        Directory.CreateDirectory(_folder);
        using (var raw = new SqliteConnection($"Data Source={DbPath};Pooling=False"))
        {
            raw.Open();
            Exec(raw, "PRAGMA foreign_keys = ON;");
            Exec(raw, Migrations.Scripts[0]);
            Exec(raw, "PRAGMA user_version = 1;");
            Exec(raw, $"""
                INSERT INTO items (id, name, kind, currency, planned_amount, group_id, sort_order, frequency, start_month,
                                   start_date, due_day, due_date, end_kind, end_date, end_count)
                VALUES ('{item}', 'Rent', 'Expense', 'TRY', '15000', NULL, 1, 'Monthly', '2026-01', NULL, 5, NULL, 'Never', NULL, NULL);
                INSERT INTO cell_records (item_id, month, planned_at_realization) VALUES ('{item}', '2026-01', '15000');
                INSERT INTO sub_entries (id, item_id, month, amount, date, seq)
                VALUES ('{Guid.NewGuid()}', '{item}', '2026-01', '10000', '2026-01-05', 1),
                       ('{Guid.NewGuid()}', '{item}', '2026-01', '5000', '2026-01-09', 2);
                """);
        }

        using var database = BudgetDatabase.OpenFile(DbPath);
        var store = NewStore(database);

        Assert.Equal(2L, database.Scalar("PRAGMA user_version;"));
        var record = Assert.Single(store.LoadRecords(new Domain.Periods.BudgetYear(2026, 1)));
        Assert.Equal(item, record.Line.Value);
        Assert.Equal(TL(15000), record.PlannedAtRealization);
        Assert.Equal(new[] { TL(10000), TL(5000) }, record.SubEntries.Select(e => e.Amount));
        Assert.Equal("cell_records", database.Scalar("SELECT \"table\" FROM pragma_foreign_key_list('sub_entries');"));
        Assert.Equal(0L, database.Scalar("SELECT COUNT(*) FROM pragma_foreign_key_check;"));
    }

    [Fact]
    public void Undo_still_removes_the_entries_after_the_migration()
    {
        using var database = BudgetDatabase.OpenInMemory();
        var store = NewStore(database);
        var rent = Monthly("Rent", Domain.Tracking.ItemKind.Expense, TL(15000));
        store.AddItem(rent);
        store.AddEntry(rent.Id, M(2026, 1), TL(15000), D(2026, 1, 5));

        store.UndoRealization(rent.Id, M(2026, 1));

        Assert.Equal(0L, database.Scalar("SELECT COUNT(*) FROM sub_entries;"));
    }

    private static void Exec(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}
```

Add to `RecordStorageTests`:

```csharp
    [Fact]
    public void Records_of_a_month_range_include_both_ends()
    {
        _store.AddEntry(_rent.Id, M(2025, 12), TL(15000), D(2025, 12, 5));
        _store.AddEntry(_rent.Id, M(2026, 12), TL(15000), D(2026, 12, 5));
        _store.AddEntry(_rent.Id, M(2027, 1), TL(15000), D(2027, 1, 5));

        var months = _store.LoadRecords(M(2025, 12), M(2026, 12)).Select(r => r.Month).Order();

        Assert.Equal(new[] { M(2025, 12), M(2026, 12) }, months);
    }
```

- [ ] **Step 2: Run to verify they fail**

Run: `dotnet test --project tests/HomeCoffer.Data.Tests`
Expected: FAIL — `LatestVersion` is 1; `LoadRecords(BudgetMonth, BudgetMonth)` missing.

- [ ] **Step 3: Implement**

Append to `Migrations.Scripts` (after script 1, keep script 1 byte-for-byte):

```csharp
        """
        CREATE TABLE cards (
            id TEXT PRIMARY KEY NOT NULL,
            name TEXT NOT NULL,
            currency TEXT NOT NULL,
            due_day INTEGER NOT NULL,
            estimated_statement TEXT NOT NULL,
            start_month TEXT NOT NULL,
            closing_day INTEGER NULL,
            credit_limit TEXT NULL,
            future_installments TEXT NULL,
            interest_rate TEXT NULL,
            interest_period TEXT NOT NULL,
            closed_month TEXT NULL,
            sort_order INTEGER NOT NULL);

        CREATE TABLE card_statements (
            card_id TEXT NOT NULL REFERENCES cards (id) ON DELETE CASCADE,
            month TEXT NOT NULL,
            amount TEXT NOT NULL,
            minimum TEXT NULL,
            PRIMARY KEY (card_id, month));

        -- Cells now belong to a line (item or card). SQLite cannot drop the foreign key to items in place,
        -- so both tables are rebuilt and every row copied unchanged.
        CREATE TABLE cell_records_v2 (
            line_id TEXT NOT NULL,
            month TEXT NOT NULL,
            planned_at_realization TEXT NULL,
            PRIMARY KEY (line_id, month));
        INSERT INTO cell_records_v2 (line_id, month, planned_at_realization)
            SELECT item_id, month, planned_at_realization FROM cell_records;

        CREATE TABLE sub_entries_v2 (
            id TEXT PRIMARY KEY NOT NULL,
            line_id TEXT NOT NULL,
            month TEXT NOT NULL,
            amount TEXT NOT NULL,
            date TEXT NOT NULL,
            seq INTEGER NOT NULL,
            FOREIGN KEY (line_id, month) REFERENCES cell_records_v2 (line_id, month) ON DELETE CASCADE);
        INSERT INTO sub_entries_v2 (id, line_id, month, amount, date, seq)
            SELECT id, item_id, month, amount, date, seq FROM sub_entries;

        DROP TABLE sub_entries;
        DROP TABLE cell_records;
        ALTER TABLE cell_records_v2 RENAME TO cell_records;
        ALTER TABLE sub_entries_v2 RENAME TO sub_entries;
        CREATE INDEX sub_entries_by_cell ON sub_entries (line_id, month, seq);
        """,
```

(`ALTER TABLE … RENAME` also rewrites `sub_entries_v2`'s reference to `cell_records_v2`; the test checks it ends
as `cell_records`.)

`BudgetStore.Records.cs`:

```csharp
    /// <summary>The realized cells whose month falls in the budget year.</summary>
    public IReadOnlyList<CellRecord> LoadRecords(BudgetYear year) => LoadRecords(year.First, year.Last);

    /// <summary>The realized cells from <paramref name="first"/> through <paramref name="last"/>.</summary>
    public IReadOnlyList<CellRecord> LoadRecords(BudgetMonth first, BudgetMonth last) =>
        ReadRecords("c.month BETWEEN $first AND $last", command =>
        {
            Add(command, "$first", Codec.Month(first));
            Add(command, "$last", Codec.Month(last));
        });
```

In `RecordOf`, condition `"c.line_id = $line AND c.month = $month"` binding `$line`. In `AddEntry`/`UndoRealization`
replace every `item_id` column with `line_id` and `$item` with `$line`, e.g.:

```sql
INSERT INTO cell_records (line_id, month, planned_at_realization) VALUES ($line, $month, $planned);
```
```sql
INSERT INTO sub_entries (id, line_id, month, amount, date, seq)
VALUES ($id, $line, $month, $amount, $date,
        (SELECT COALESCE(MAX(seq), 0) + 1 FROM sub_entries WHERE line_id = $line AND month = $month));
```
```sql
DELETE FROM cell_records WHERE line_id = $line AND month = $month;
```

`ReadRecords` query (cards' currency comes in with the `cards` table created above):

```csharp
            $"""
            SELECT c.line_id, c.month, l.currency, c.planned_at_realization, s.amount, s.date
            FROM cell_records c
            JOIN (SELECT id, currency FROM items UNION ALL SELECT id, currency FROM cards) l ON l.id = c.line_id
            JOIN sub_entries s ON s.line_id = c.line_id AND s.month = c.month
            WHERE {condition}
            ORDER BY c.line_id, c.month, s.seq;
            """
```

`BudgetStore.HasRealizedCells`: `"SELECT EXISTS (SELECT 1 FROM cell_records WHERE line_id = $id);"`.
The change-log payload key stays `itemId` (item entries) in this task.

- [ ] **Step 4: Run all tests**

Run: `dotnet test --solution HomeCoffer.slnx`
Expected: all pass.

- [ ] **Step 5: Commit**

```bash
git add src/HomeCoffer.Data tests/HomeCoffer.Data.Tests
git commit -m "Move to schema version 2: card tables and line-keyed cells

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Task 5: Card dialog values and validation

**Files:**
- Create: `src/HomeCoffer.Domain/Cards/CardDraft.cs`
- Test: `tests/HomeCoffer.Domain.Tests/Cards/CardDraftTests.cs`

**Interfaces:**
- Consumes: `Card`, `Statement`, `InterestPeriod` (Task 2).
- Produces: `enum CardField { Name, DueDay, EstimatedStatement, Statement, Minimum, ClosingDay, CreditLimit, FutureInstallments, InterestRate }`,
  `enum CardProblem { Required, MustBePositive, Negative, OutOfRange, AboveStatement }`,
  `readonly record struct CardDraftError(CardField Field, CardProblem Problem)`,
  `sealed record CardDraft` with init properties `Name, Currency, DueDay (int?), EstimatedStatement, Statement, Minimum, ClosingDay (int?), CreditLimit, FutureInstallments, InterestRate (decimal?), InterestPeriod, IsNew (bool)`;
  `static CardDraft New(Currency)`, `static CardDraft FromCard(Card)`, `IReadOnlyList<CardDraftError> Validate()`,
  `static IReadOnlyList<CardDraftError> ValidateStatement(decimal? amount, decimal? minimum)`,
  `Card ToCard(CardId id, BudgetMonth startMonth)` (requires `Validate()` empty).

- [ ] **Step 1: Write failing tests**

`tests/HomeCoffer.Domain.Tests/Cards/CardDraftTests.cs`:

```csharp
using HomeCoffer.Domain.Cards;
using static HomeCoffer.Domain.Tests.Cards.CardFixture;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Cards;

public class CardDraftTests
{
    private static readonly CardDraft Valid = CardDraft.New(Try) with
    {
        Name = " Bonus ", DueDay = 15, EstimatedStatement = 12000m, Statement = 14500m, Minimum = 4350m,
    };

    [Fact]
    public void A_complete_new_card_has_no_errors_and_builds_a_trimmed_card()
    {
        Assert.Empty(Valid.Validate());

        var card = Valid.ToCard(CardId.New(), M(2026, 12));

        Assert.Equal("Bonus", card.Name);
        Assert.Equal(15, card.DueDay);
        Assert.Equal(TL(12000), card.EstimatedStatement);
        Assert.Equal(M(2026, 12), card.StartMonth);
    }

    [Fact]
    public void A_blank_new_card_reports_every_required_field()
    {
        var errors = CardDraft.New(Try).Validate();

        Assert.Contains(new CardDraftError(CardField.Name, CardProblem.Required), errors);
        Assert.Contains(new CardDraftError(CardField.DueDay, CardProblem.Required), errors);
        Assert.Contains(new CardDraftError(CardField.EstimatedStatement, CardProblem.Required), errors);
        Assert.Contains(new CardDraftError(CardField.Statement, CardProblem.Required), errors);
    }

    [Fact]
    public void An_existing_card_does_not_ask_for_the_statement()
    {
        var draft = CardDraft.FromCard(NewCard());

        Assert.False(draft.IsNew);
        Assert.Empty(draft.Validate());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(32)]
    public void Days_outside_1_to_31_are_refused(int day)
    {
        Assert.Contains(new CardDraftError(CardField.DueDay, CardProblem.OutOfRange), (Valid with { DueDay = day }).Validate());
        Assert.Contains(new CardDraftError(CardField.ClosingDay, CardProblem.OutOfRange), (Valid with { ClosingDay = day }).Validate());
    }

    [Fact]
    public void Amount_rules()
    {
        Assert.Contains(new CardDraftError(CardField.EstimatedStatement, CardProblem.MustBePositive), (Valid with { EstimatedStatement = 0m }).Validate());
        Assert.Contains(new CardDraftError(CardField.Statement, CardProblem.MustBePositive), (Valid with { Statement = -1m }).Validate());
        Assert.Contains(new CardDraftError(CardField.Minimum, CardProblem.AboveStatement), (Valid with { Minimum = 15000m }).Validate());
        Assert.Contains(new CardDraftError(CardField.Minimum, CardProblem.MustBePositive), (Valid with { Minimum = 0m }).Validate());
        Assert.Contains(new CardDraftError(CardField.CreditLimit, CardProblem.MustBePositive), (Valid with { CreditLimit = 0m }).Validate());
        Assert.Contains(new CardDraftError(CardField.FutureInstallments, CardProblem.Negative), (Valid with { FutureInstallments = -1m }).Validate());
        Assert.Contains(new CardDraftError(CardField.InterestRate, CardProblem.Negative), (Valid with { InterestRate = -0.5m }).Validate());
        Assert.Empty((Valid with { FutureInstallments = 0m, InterestRate = 0m }).Validate());
    }

    [Fact]
    public void Optional_fields_reach_the_card_and_come_back()
    {
        var draft = Valid with
        {
            ClosingDay = 5, CreditLimit = 100000m, FutureInstallments = 20000m, InterestRate = 4.25m, InterestPeriod = InterestPeriod.Yearly,
        };

        var back = CardDraft.FromCard(draft.ToCard(CardId.New(), M(2026, 12)));

        Assert.Equal((5, 100000m, 20000m, 4.25m, InterestPeriod.Yearly),
            (back.ClosingDay!.Value, back.CreditLimit!.Value, back.FutureInstallments!.Value, back.InterestRate!.Value, back.InterestPeriod));
    }
}
```

- [ ] **Step 2: Run to verify they fail**

Run: `dotnet test --project tests/HomeCoffer.Domain.Tests --filter-class "HomeCoffer.Domain.Tests.Cards.CardDraftTests"`
Expected: build fails, `CardDraft` missing.

- [ ] **Step 3: Implement**

`src/HomeCoffer.Domain/Cards/CardDraft.cs`:

```csharp
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;

namespace HomeCoffer.Domain.Cards;

public enum CardField
{
    Name,
    DueDay,
    EstimatedStatement,
    Statement,
    Minimum,
    ClosingDay,
    CreditLimit,
    FutureInstallments,
    InterestRate,
}

public enum CardProblem
{
    Required,
    MustBePositive,
    Negative,
    OutOfRange,
    AboveStatement,
}

public readonly record struct CardDraftError(CardField Field, CardProblem Problem);

/// <summary>
/// The values of the card dialog as entered. A new card also asks for its current statement (and optional minimum),
/// which becomes the statement of its first month.
/// </summary>
public sealed record CardDraft
{
    public string Name { get; init; } = "";

    public Currency Currency { get; init; }

    public int? DueDay { get; init; }

    public decimal? EstimatedStatement { get; init; }

    /// <summary>The current statement; asked for only when <see cref="IsNew"/>.</summary>
    public decimal? Statement { get; init; }

    public decimal? Minimum { get; init; }

    public int? ClosingDay { get; init; }

    public decimal? CreditLimit { get; init; }

    public decimal? FutureInstallments { get; init; }

    public decimal? InterestRate { get; init; }

    public InterestPeriod InterestPeriod { get; init; }

    public bool IsNew { get; init; }

    public static CardDraft New(Currency currency) => new() { Currency = currency, IsNew = true };

    public static CardDraft FromCard(Card card)
    {
        ArgumentNullException.ThrowIfNull(card);
        return new CardDraft
        {
            Name = card.Name,
            Currency = card.Currency,
            DueDay = card.DueDay,
            EstimatedStatement = card.EstimatedStatement.Amount,
            ClosingDay = card.ClosingDay,
            CreditLimit = card.CreditLimit?.Amount,
            FutureInstallments = card.FutureInstallments?.Amount,
            InterestRate = card.InterestRate,
            InterestPeriod = card.InterestPeriod,
        };
    }

    public IReadOnlyList<CardDraftError> Validate()
    {
        var errors = new List<CardDraftError>();
        if (string.IsNullOrWhiteSpace(Name))
        {
            errors.Add(new(CardField.Name, CardProblem.Required));
        }

        Day(errors, CardField.DueDay, DueDay, required: true);
        Positive(errors, CardField.EstimatedStatement, EstimatedStatement, required: true);
        if (IsNew)
        {
            errors.AddRange(ValidateStatement(Statement, Minimum));
        }

        Day(errors, CardField.ClosingDay, ClosingDay, required: false);
        Positive(errors, CardField.CreditLimit, CreditLimit, required: false);
        if (FutureInstallments < 0)
        {
            errors.Add(new(CardField.FutureInstallments, CardProblem.Negative));
        }

        if (InterestRate < 0)
        {
            errors.Add(new(CardField.InterestRate, CardProblem.Negative));
        }

        return errors;
    }

    /// <summary>Statement amount is required and positive; the minimum is optional, positive and not above it.</summary>
    public static IReadOnlyList<CardDraftError> ValidateStatement(decimal? amount, decimal? minimum)
    {
        var errors = new List<CardDraftError>();
        Positive(errors, CardField.Statement, amount, required: true);
        Positive(errors, CardField.Minimum, minimum, required: false);
        if (minimum > 0 && amount > 0 && minimum > amount)
        {
            errors.Add(new(CardField.Minimum, CardProblem.AboveStatement));
        }

        return errors;
    }

    /// <exception cref="InvalidOperationException">The draft has errors.</exception>
    public Card ToCard(CardId id, BudgetMonth startMonth)
    {
        if (Validate().Count > 0)
        {
            throw new InvalidOperationException("The card draft has errors.");
        }

        Money M(decimal amount) => new(amount, Currency);
        return new Card(id, Name.Trim(), Currency, DueDay!.Value, M(EstimatedStatement!.Value), startMonth)
        {
            ClosingDay = ClosingDay,
            CreditLimit = CreditLimit is { } limit ? M(limit) : null,
            FutureInstallments = FutureInstallments is { } future ? M(future) : null,
            InterestRate = InterestRate,
            InterestPeriod = InterestPeriod,
        };
    }

    private static void Day(List<CardDraftError> errors, CardField field, int? value, bool required)
    {
        if (value is null)
        {
            if (required)
            {
                errors.Add(new(field, CardProblem.Required));
            }
        }
        else if (value is < 1 or > 31)
        {
            errors.Add(new(field, CardProblem.OutOfRange));
        }
    }

    private static void Positive(List<CardDraftError> errors, CardField field, decimal? value, bool required)
    {
        if (value is null)
        {
            if (required)
            {
                errors.Add(new(field, CardProblem.Required));
            }
        }
        else if (value <= 0)
        {
            errors.Add(new(field, CardProblem.MustBePositive));
        }
    }
}
```

- [ ] **Step 4: Run tests**

Run: `dotnet test --project tests/HomeCoffer.Domain.Tests`
Expected: all pass.

- [ ] **Step 5: Commit**

```bash
git add src/HomeCoffer.Domain/Cards/CardDraft.cs tests/HomeCoffer.Domain.Tests/Cards/CardDraftTests.cs
git commit -m "Validate the card dialog values

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Task 6: Store cards, statements and card payments

**Files:**
- Create: `src/HomeCoffer.Data/BudgetStore.Cards.cs`
- Modify: `src/HomeCoffer.Data/BudgetStore.Records.cs` (`AddEntry`, `UndoRealization` resolve item or card)
- Modify: `src/HomeCoffer.Data/BudgetStore.cs` (add private `FindItem`)
- Modify: `src/HomeCoffer.Data/Payload.cs` (`WriteNumberOrNull` → `internal`)
- Test: `tests/HomeCoffer.Data.Tests/CardStorageTests.cs`

**Interfaces:**
- Consumes: `Card`, `Statement`, `CardPlan.PlanOf` (Task 2), `CellRecord.Start` (Task 1), schema 2 (Task 4).
- Produces (all on `BudgetStore`):
  - `IReadOnlyList<Card> LoadCards()` (all, closed included, in creation order); `Card LoadCard(CardId)` (`KeyNotFoundException`);
  - `IReadOnlyList<Statement> LoadStatements()`; `Statement? StatementOf(CardId, BudgetMonth)`;
  - `void AddCard(Card card, Statement current)` — `current` must be for `card.Id` and `card.StartMonth`, in the card currency;
  - `void UpdateCard(Card card)` — keeps stored `StartMonth`/`ClosedMonth`; refuses a currency change once a payment exists; no-op if unchanged;
  - `void CloseCard(CardId id, BudgetMonth month)`; `void DeleteCard(CardId id)` (refused with payments);
  - `void SetStatement(Statement statement)` — refused for a realized month or a month the card is not active in;
  - `AddEntry`/`UndoRealization` accept a card's `LineId`; payload key `cardId` for cards, `itemId` for items.
  - Change-log kinds: `CardAdded`, `CardChanged`, `CardClosed`, `CardDeleted`, `StatementSet`.

- [ ] **Step 1: Write failing tests**

`tests/HomeCoffer.Data.Tests/CardStorageTests.cs`:

```csharp
using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Tracking;
using static HomeCoffer.Data.Tests.StoreFixture;

namespace HomeCoffer.Data.Tests;

public sealed class CardStorageTests : IDisposable
{
    private readonly BudgetDatabase _database = BudgetDatabase.OpenInMemory();
    private readonly BudgetStore _store;
    private readonly Card _card = new(CardId.New(), "Bonus", Try, 15, TL(12000), M(2026, 6))
    {
        ClosingDay = 5, CreditLimit = TL(100000), FutureInstallments = TL(20000), InterestRate = 4.25m, InterestPeriod = InterestPeriod.Monthly,
    };

    public CardStorageTests()
    {
        _store = NewStore(_database);
        _store.AddCard(_card, new Statement(_card.Id, M(2026, 6), TL(14500), TL(4350)));
    }

    public void Dispose() => _database.Dispose();

    [Fact]
    public void A_card_and_its_first_statement_round_trip()
    {
        Assert.Equal(_card, Assert.Single(_store.LoadCards()));
        Assert.Equal(new Statement(_card.Id, M(2026, 6), TL(14500), TL(4350)), _store.StatementOf(_card.Id, M(2026, 6)));
        var log = Log(_database).Single();
        Assert.Equal("CardAdded", log.Kind);
        Assert.Contains("\"statement\"", log.Payload, StringComparison.Ordinal);
    }

    [Fact]
    public void The_first_statement_must_be_for_the_start_month()
    {
        var other = _card with { Id = CardId.New() };

        Assert.Throws<ArgumentException>(() => _store.AddCard(other, new Statement(other.Id, M(2026, 7), TL(100))));
    }

    [Fact]
    public void Paying_freezes_the_card_plan_and_the_unpaid_part_carries_over()
    {
        _store.AddEntry(_card.Id, M(2026, 6), TL(5000), D(2026, 6, 15));

        var june = _store.RecordOf(_card.Id, M(2026, 6))!;
        Assert.Equal(TL(14500), june.PlannedAtRealization);
        Assert.Equal(TL(21500), CardPlan.PlanOf(_card, M(2026, 7), null, june)!.Amount);
        Assert.Contains("\"cardId\"", Log(_database).Last().Payload, StringComparison.Ordinal);
    }

    [Fact]
    public void Card_records_load_with_the_card_currency()
    {
        _store.AddEntry(_card.Id, M(2026, 6), TL(5000), D(2026, 6, 15));

        var record = Assert.Single(_store.LoadRecords(M(2026, 1), M(2026, 12)));

        Assert.Equal((LineId)_card.Id, record.Line);
        Assert.Equal(Try, record.Currency);
    }

    [Fact]
    public void Setting_a_statement_replaces_the_month_and_logs_once()
    {
        _store.SetStatement(new Statement(_card.Id, M(2026, 7), TL(9000)));
        _store.SetStatement(new Statement(_card.Id, M(2026, 7), TL(9500), TL(1000)));

        Assert.Equal(new Statement(_card.Id, M(2026, 7), TL(9500), TL(1000)), _store.StatementOf(_card.Id, M(2026, 7)));
        Assert.Equal(new[] { "CardAdded", "StatementSet", "StatementSet" }, Log(_database).Select(r => r.Kind));
        Assert.Equal(2, _store.LoadStatements().Count);
    }

    [Fact]
    public void A_statement_for_a_paid_or_inactive_month_is_refused()
    {
        _store.AddEntry(_card.Id, M(2026, 6), TL(14500), D(2026, 6, 15));

        Assert.Throws<InvalidOperationException>(() => _store.SetStatement(new Statement(_card.Id, M(2026, 6), TL(1))));
        Assert.Throws<InvalidOperationException>(() => _store.SetStatement(new Statement(_card.Id, M(2026, 5), TL(1))));
    }

    [Fact]
    public void Updating_keeps_start_and_close_and_locks_currency_after_a_payment()
    {
        _store.UpdateCard(_card with { Name = "Bonus Gold", StartMonth = M(2020, 1) });
        Assert.Equal("Bonus Gold", _store.LoadCard(_card.Id).Name);
        Assert.Equal(M(2026, 6), _store.LoadCard(_card.Id).StartMonth);

        _store.AddEntry(_card.Id, M(2026, 6), TL(14500), D(2026, 6, 15));
        var dollars = _store.LoadCard(_card.Id) with
        {
            Currency = Usd, EstimatedStatement = Dollars(500), CreditLimit = null, FutureInstallments = null,
        };
        Assert.Throws<InvalidOperationException>(() => _store.UpdateCard(dollars));
    }

    [Fact]
    public void Updating_with_no_change_writes_nothing()
    {
        _store.UpdateCard(_card);

        Assert.Single(Log(_database));
    }

    [Fact]
    public void Closing_sets_the_last_month()
    {
        _store.CloseCard(_card.Id, M(2026, 9));

        Assert.Equal(M(2026, 9), _store.LoadCard(_card.Id).ClosedMonth);
        Assert.Equal("CardClosed", Log(_database).Last().Kind);
    }

    [Fact]
    public void Deleting_removes_the_card_and_its_statements_only_without_payments()
    {
        var other = new Card(CardId.New(), "Spare", Try, 1, TL(100), M(2026, 7));
        _store.AddCard(other, new Statement(other.Id, M(2026, 7), TL(100)));
        _store.AddEntry(_card.Id, M(2026, 6), TL(14500), D(2026, 6, 15));

        Assert.Throws<InvalidOperationException>(() => _store.DeleteCard(_card.Id));
        _store.DeleteCard(other.Id);

        Assert.Equal(_card.Id, Assert.Single(_store.LoadCards()).Id);
        Assert.Null(_store.StatementOf(other.Id, M(2026, 7)));
    }

    [Fact]
    public void Undoing_a_card_payment_logs_the_card_id()
    {
        _store.AddEntry(_card.Id, M(2026, 6), TL(14500), D(2026, 6, 15));

        _store.UndoRealization(_card.Id, M(2026, 6));

        Assert.Null(_store.RecordOf(_card.Id, M(2026, 6)));
        Assert.Contains("\"cardId\"", Log(_database).Last().Payload, StringComparison.Ordinal);
    }

    [Fact]
    public void An_entry_for_an_unknown_line_is_refused() =>
        Assert.Throws<KeyNotFoundException>(() => _store.AddEntry(new LineId(Guid.NewGuid()), M(2026, 6), TL(1), D(2026, 6, 1)));
}
```

- [ ] **Step 2: Run to verify they fail**

Run: `dotnet test --project tests/HomeCoffer.Data.Tests --filter-class "HomeCoffer.Data.Tests.CardStorageTests"`
Expected: build fails, card store methods missing.

- [ ] **Step 3: Implement**

`Payload.cs`: change `private static void WriteNumberOrNull` to `internal static void WriteNumberOrNull`.

`BudgetStore.cs`, next to `LoadItem`:

```csharp
    private Item? FindItem(Guid id)
    {
        using var command = _database.Command($"SELECT {ItemColumns} FROM items WHERE id = $id;");
        Add(command, "$id", Codec.Id(id));
        return ReadItems(command).SingleOrDefault();
    }
```

`src/HomeCoffer.Data/BudgetStore.Cards.cs`:

```csharp
using System.Globalization;
using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using Microsoft.Data.Sqlite;

namespace HomeCoffer.Data;

public sealed partial class BudgetStore
{
    private const string CardColumns =
        "id, name, currency, due_day, estimated_statement, start_month, closing_day, credit_limit, future_installments, interest_rate, interest_period, closed_month";

    public IReadOnlyList<Card> LoadCards()
    {
        using var command = _database.Command($"SELECT {CardColumns} FROM cards ORDER BY sort_order;");
        return ReadCards(command);
    }

    /// <exception cref="KeyNotFoundException">No card has this id.</exception>
    public Card LoadCard(CardId id) => FindCard(id.Value) ?? throw new KeyNotFoundException($"No card with id {id.Value}.");

    public IReadOnlyList<Statement> LoadStatements()
    {
        using var command = _database.Command(
            "SELECT s.card_id, s.month, s.amount, s.minimum, c.currency FROM card_statements s JOIN cards c ON c.id = s.card_id;");
        return ReadStatements(command);
    }

    public Statement? StatementOf(CardId card, BudgetMonth month)
    {
        using var command = _database.Command(
            """
            SELECT s.card_id, s.month, s.amount, s.minimum, c.currency FROM card_statements s JOIN cards c ON c.id = s.card_id
            WHERE s.card_id = $card AND s.month = $month;
            """);
        Add(command, "$card", Codec.Id(card.Value));
        Add(command, "$month", Codec.Month(month));
        return ReadStatements(command).SingleOrDefault();
    }

    /// <summary>Adds a card with the statement of its first month.</summary>
    /// <exception cref="ArgumentException">The statement is not the card's, not for its start month, or in another currency.</exception>
    public void AddCard(Card card, Statement current)
    {
        ArgumentNullException.ThrowIfNull(card);
        ArgumentNullException.ThrowIfNull(current);
        if (current.Card != card.Id || current.Month != card.StartMonth || current.Amount.Currency != card.Currency)
        {
            throw new ArgumentException("The first statement must be the card's, for its start month, in its currency.", nameof(current));
        }

        Write("CardAdded", CardPayload(card, current), transaction =>
        {
            using var command = _database.Command(
                $"""
                INSERT INTO cards ({CardColumns}, sort_order)
                VALUES ($id, $name, $currency, $dueDay, $estimate, $start, $closingDay, $limit, $future, $rate, $period, $closed,
                        (SELECT COALESCE(MAX(sort_order), 0) + 1 FROM cards));
                """, transaction);
            BindCard(command, card);
            command.ExecuteNonQuery();
            UpsertStatement(transaction, current);
        });
    }

    /// <summary>Replaces a card's fields; its start and closed months stay as stored.</summary>
    /// <exception cref="KeyNotFoundException">No card has this id.</exception>
    /// <exception cref="InvalidOperationException">The currency changed after a payment was recorded.</exception>
    public void UpdateCard(Card card)
    {
        ArgumentNullException.ThrowIfNull(card);
        var current = LoadCard(card.Id);
        var updated = card with { StartMonth = current.StartMonth, ClosedMonth = current.ClosedMonth };
        if (updated == current)
        {
            return;
        }

        if (updated.Currency != current.Currency && HasRealizedCells(card.Id))
        {
            throw new InvalidOperationException($"Card '{current.Name}' has recorded payments; its currency cannot change.");
        }

        Write("CardChanged", CardPayload(updated), transaction =>
        {
            using var command = _database.Command(
                """
                UPDATE cards
                SET name = $name, currency = $currency, due_day = $dueDay, estimated_statement = $estimate, start_month = $start,
                    closing_day = $closingDay, credit_limit = $limit, future_installments = $future, interest_rate = $rate,
                    interest_period = $period, closed_month = $closed
                WHERE id = $id;
                """, transaction);
            BindCard(command, updated);
            command.ExecuteNonQuery();
        });
    }

    /// <summary>Closes a card: no plan after <paramref name="month"/>; recorded payments stay.</summary>
    public void CloseCard(CardId id, BudgetMonth month)
    {
        var card = LoadCard(id);
        var payload = Payload.Write(w =>
        {
            w.WriteString("cardId", Codec.Id(id.Value));
            w.WriteString("closedMonth", Codec.Month(month));
        });
        Write("CardClosed", payload, transaction =>
        {
            using var command = _database.Command("UPDATE cards SET closed_month = $closed WHERE id = $id;", transaction);
            Add(command, "$closed", Codec.Month(month));
            Add(command, "$id", Codec.Id(card.Id.Value));
            command.ExecuteNonQuery();
        });
    }

    /// <summary>Deletes a card that has no recorded payment, with its statements.</summary>
    /// <exception cref="InvalidOperationException">The card has recorded payments; close it instead.</exception>
    public void DeleteCard(CardId id)
    {
        var card = LoadCard(id);
        if (HasRealizedCells(id))
        {
            throw new InvalidOperationException($"Card '{card.Name}' has recorded payments; it can only be closed.");
        }

        var payload = Payload.Write(w => w.WriteString("cardId", Codec.Id(id.Value)));
        Write("CardDeleted", payload, transaction =>
        {
            using var command = _database.Command("DELETE FROM cards WHERE id = $id;", transaction); // statements cascade
            Add(command, "$id", Codec.Id(id.Value));
            command.ExecuteNonQuery();
        });
    }

    /// <summary>Enters or replaces the statement of one card month.</summary>
    /// <exception cref="InvalidOperationException">The card is not active that month, or the month is already paid.</exception>
    public void SetStatement(Statement statement)
    {
        ArgumentNullException.ThrowIfNull(statement);
        var card = LoadCard(statement.Card);
        if (statement.Amount.Currency != card.Currency)
        {
            throw new ArgumentException($"The statement must be in {card.Currency}.", nameof(statement));
        }

        if (!card.IsActiveIn(statement.Month))
        {
            throw new InvalidOperationException($"Card '{card.Name}' has no payment in {statement.Month}.");
        }

        if (RecordOf(card.Id, statement.Month) is not null)
        {
            throw new InvalidOperationException($"The {statement.Month} payment of '{card.Name}' is recorded; undo it first.");
        }

        Write("StatementSet", StatementPayload(statement), transaction => UpsertStatement(transaction, statement));
    }

    private Card? FindCard(Guid id)
    {
        using var command = _database.Command($"SELECT {CardColumns} FROM cards WHERE id = $id;");
        Add(command, "$id", Codec.Id(id));
        return ReadCards(command).SingleOrDefault();
    }

    private void UpsertStatement(SqliteTransaction transaction, Statement statement)
    {
        using var command = _database.Command(
            """
            INSERT INTO card_statements (card_id, month, amount, minimum) VALUES ($card, $month, $amount, $minimum)
            ON CONFLICT (card_id, month) DO UPDATE SET amount = excluded.amount, minimum = excluded.minimum;
            """, transaction);
        Add(command, "$card", Codec.Id(statement.Card.Value));
        Add(command, "$month", Codec.Month(statement.Month));
        Add(command, "$amount", Codec.Amount(statement.Amount.Amount));
        Add(command, "$minimum", statement.Minimum is { } min ? Codec.Amount(min.Amount) : null);
        command.ExecuteNonQuery();
    }

    private static void BindCard(SqliteCommand command, Card card)
    {
        Add(command, "$id", Codec.Id(card.Id.Value));
        Add(command, "$name", card.Name);
        Add(command, "$currency", card.Currency.Code);
        Add(command, "$dueDay", card.DueDay);
        Add(command, "$estimate", Codec.Amount(card.EstimatedStatement.Amount));
        Add(command, "$start", Codec.Month(card.StartMonth));
        Add(command, "$closingDay", card.ClosingDay);
        Add(command, "$limit", card.CreditLimit is { } limit ? Codec.Amount(limit.Amount) : null);
        Add(command, "$future", card.FutureInstallments is { } future ? Codec.Amount(future.Amount) : null);
        Add(command, "$rate", card.InterestRate is { } rate ? Codec.Amount(rate) : null);
        Add(command, "$period", card.InterestPeriod.ToString());
        Add(command, "$closed", card.ClosedMonth is { } closed ? Codec.Month(closed) : null);
    }

    private static List<Card> ReadCards(SqliteCommand command)
    {
        using var reader = command.ExecuteReader();
        var cards = new List<Card>();
        while (reader.Read())
        {
            var currency = Currency.Parse(reader.GetString(2));
            Money M(string text) => new(Codec.ParseAmount(text), currency);
            cards.Add(new Card(new CardId(Guid.Parse(reader.GetString(0))), reader.GetString(1), currency, reader.GetInt32(3),
                M(reader.GetString(4)), Codec.ParseMonth(reader.GetString(5)))
            {
                ClosingDay = Int(reader, 6),
                CreditLimit = Text(reader, 7) is { } limit ? M(limit) : null,
                FutureInstallments = Text(reader, 8) is { } future ? M(future) : null,
                InterestRate = Text(reader, 9) is { } rate ? Codec.ParseAmount(rate) : null,
                InterestPeriod = Codec.ParseEnum<InterestPeriod>(reader.GetString(10)),
                ClosedMonth = Text(reader, 11) is { } closed ? Codec.ParseMonth(closed) : null,
            });
        }

        return cards;
    }

    private static List<Statement> ReadStatements(SqliteCommand command)
    {
        using var reader = command.ExecuteReader();
        var statements = new List<Statement>();
        while (reader.Read())
        {
            var currency = Currency.Parse(reader.GetString(4));
            statements.Add(new Statement(new CardId(Guid.Parse(reader.GetString(0))), Codec.ParseMonth(reader.GetString(1)),
                new Money(Codec.ParseAmount(reader.GetString(2)), currency),
                Text(reader, 3) is { } min ? new Money(Codec.ParseAmount(min), currency) : null));
        }

        return statements;
    }

    private static string CardPayload(Card card, Statement? statement = null) => Payload.Write(w =>
    {
        w.WriteString("id", Codec.Id(card.Id.Value));
        w.WriteString("name", card.Name);
        w.WriteString("currency", card.Currency.Code);
        w.WriteNumber("dueDay", card.DueDay);
        w.WriteString("estimatedStatement", Codec.Amount(card.EstimatedStatement.Amount));
        w.WriteString("startMonth", Codec.Month(card.StartMonth));
        Payload.WriteNumberOrNull(w, "closingDay", card.ClosingDay);
        w.WriteString("creditLimit", card.CreditLimit is { } limit ? Codec.Amount(limit.Amount) : null);
        w.WriteString("futureInstallments", card.FutureInstallments is { } future ? Codec.Amount(future.Amount) : null);
        w.WriteString("interestRate", card.InterestRate is { } rate ? rate.ToString(CultureInfo.InvariantCulture) : null);
        w.WriteString("interestPeriod", card.InterestPeriod.ToString());
        w.WriteString("closedMonth", card.ClosedMonth is { } closed ? Codec.Month(closed) : null);
        if (statement is not null)
        {
            w.WriteStartObject("statement");
            WriteStatement(w, statement);
            w.WriteEndObject();
        }
    });

    private static string StatementPayload(Statement statement) => Payload.Write(w =>
    {
        w.WriteString("cardId", Codec.Id(statement.Card.Value));
        WriteStatement(w, statement);
    });

    private static void WriteStatement(System.Text.Json.Utf8JsonWriter w, Statement statement)
    {
        w.WriteString("month", Codec.Month(statement.Month));
        w.WriteString("amount", Codec.Amount(statement.Amount.Amount));
        w.WriteString("minimum", statement.Minimum is { } min ? Codec.Amount(min.Amount) : null);
    }
}
```

`BudgetStore.Records.cs` — resolve the line in `AddEntry` and `UndoRealization`:

```csharp
    /// <summary>
    /// Adds an actual payment or receipt to an item or card cell. The first one realizes the cell and freezes the plan
    /// valid now (for a card: statement, else estimate plus carry-over); later ones join it in order.
    /// </summary>
    /// <exception cref="ArgumentException">The amount is not in the line's currency.</exception>
    /// <exception cref="KeyNotFoundException">No item or card has this id.</exception>
    public void AddEntry(LineId line, BudgetMonth month, Money amount, DateOnly date)
    {
        var (item, card) = ResolveLine(line);
        var entry = new SubEntry(amount, date);
        var existing = RecordOf(line, month);
        var realizes = existing is null;
        // Let the domain validate the entry (currency) and decide the frozen plan before anything is written.
        var frozen = existing is not null ? AddForValidation(existing, entry)
            : item is not null ? CellRecord.WithSubEntry(item, month, entry, Calendar).PlannedAtRealization
            : CellRecord.Start(line, card!.Currency, month,
                CardPlan.PlanOf(card, month, StatementOf(card.Id, month), RecordOf(line, month.Previous()))?.Amount, entry).PlannedAtRealization;
        var planned = frozen is { } plan ? Codec.Amount(plan.Amount) : null;
        var entryId = Codec.Id(Guid.NewGuid());
        var payload = Payload.Write(w =>
        {
            w.WriteString("entryId", entryId);
            w.WriteString(LineKey(item), Codec.Id(line.Value));
            // … the remaining fields exactly as before (month, amount, currency, date, realizes, plannedAtRealization)
        });
        // Write("SubEntryAdded", …) unchanged apart from the line_id/$line names from Task 4.
    }
```

(Keep the body after the payload as it is after Task 4; only the start of the method changes. Add
`using HomeCoffer.Domain.Cards;` at the top.)

In `UndoRealization`, after the `RecordOf` check: `var (item, _) = ResolveLine(line);` and write the payload key
with `w.WriteString(LineKey(item), Codec.Id(line.Value));`.

Add the helpers:

```csharp
    /// <summary>The item or the card a line id belongs to.</summary>
    /// <exception cref="KeyNotFoundException">Neither has this id.</exception>
    private (Item? Item, Card? Card) ResolveLine(LineId line) =>
        FindItem(line.Value) is { } item ? (item, null)
        : FindCard(line.Value) is { } card ? (null, card)
        : throw new KeyNotFoundException($"No item or card with id {line.Value}.");

    /// <summary>Change-log payload key of the line: "itemId" for items, "cardId" for cards.</summary>
    private static string LineKey(Item? item) => item is not null ? "itemId" : "cardId";
```

- [ ] **Step 4: Run all tests**

Run: `dotnet test --solution HomeCoffer.slnx`
Expected: all pass.

- [ ] **Step 5: Commit**

```bash
git add src/HomeCoffer.Data tests/HomeCoffer.Data.Tests
git commit -m "Store cards, statements and card payments

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Task 7: CARD PAYMENTS section and card cell dialog

**Files:**
- Create: `src/HomeCoffer.App/ViewModels/CardCellDetailsViewModel.cs`
- Modify: `src/HomeCoffer.App/ViewModels/PaymentTrackingViewModel.cs`, `LineRowViewModel.cs`, `CellViewModel.cs`
- Modify: `src/HomeCoffer.App/Views/PaymentTrackingView.axaml`
- Modify: `src/HomeCoffer.App/Resources/Strings.resx`, `Strings.tr.resx`
- Test: `tests/HomeCoffer.App.Tests/CardPaymentsTests.cs`

**Interfaces:**
- Consumes: `CardRows.Build`, `CardEvaluator`, `CardCell` (Task 3); store card methods (Task 6); `LoadRecords(first, last)` (Task 4).
- Produces:
  - `PaymentTrackingViewModel(BudgetStore store, TimeProvider time, Action? showDebts = null)`;
    `Details` is now `ObservableObject?` (holds `CellDetailsViewModel` or `CardCellDetailsViewModel`);
    `internal void OpenCardDetails(CardId, BudgetMonth)`, `internal void QuickRealizeCard(CardId, BudgetMonth)`, `internal void ShowDebts()`.
  - `NoteSectionRowViewModel(string Title, string Note)`.
  - `LineRowViewModel.ForCard(CardRow row, IReadOnlyList<BudgetMonth> months, PaymentTrackingViewModel screen)`.
  - `CellViewModel.ForCard(Card card, BudgetMonth month, CardCell cell, PaymentTrackingViewModel screen)`; new `CellViewModel.IsBelowMinimum`, `IsAdverseOnly`.
  - `CardCellDetailsViewModel` with `Title, StatusText, DueText, PlannedText, ActualText, CarryOverText?, DeviationText?, BelowMinimumText?, OverdueText?, ExcludedText, CanRealizeAsPlanned, CanUndo, AmountInput, EntryDate, Error, Entries` and commands `RealizeAsPlannedCommand, AddEntryCommand, UndoCommand, OpenDebtsCommand`.

- [ ] **Step 1: Add strings**

Add to `Strings.resx` (inside `<root>`, after `Section_Expense`):

```xml
  <data name="Section_CardPayments" xml:space="preserve"><value>CARD PAYMENTS</value></data>
  <data name="Section_NotInTotals" xml:space="preserve"><value>Not included in the totals</value></data>
  <data name="Card_Subtitle" xml:space="preserve"><value>Statement · due day {0} · {1}</value></data>
  <data name="Row_OpenDebts" xml:space="preserve"><value>Open {0} on the Debts screen</value></data>
  <data name="Modal_CardExcluded" xml:space="preserve"><value>A card payment is not an expense: it pays off the card. The purchases are already counted in EXPENSES, so this section is not part of the totals.</value></data>
  <data name="Modal_CarryOver" xml:space="preserve"><value>{0} carried over from last month is included, interest not included.</value></data>
  <data name="Modal_CardUnpaidCarries" xml:space="preserve"><value>The unpaid part carries over on the card.</value></data>
  <data name="Modal_BelowMinimum" xml:space="preserve"><value>Paid less than the minimum payment ({0}): late interest and credit score risk.</value></data>
  <data name="Modal_OpenDebts" xml:space="preserve"><value>Open on the Debts screen</value></data>
  <data name="Cell_AutomationBelowMinimum" xml:space="preserve"><value>below the minimum payment</value></data>
```

Add to `Strings.tr.resx` (same place):

```xml
  <data name="Section_CardPayments" xml:space="preserve"><value>KART ÖDEMELERİ</value></data>
  <data name="Section_NotInTotals" xml:space="preserve"><value>Toplamlara katılmaz</value></data>
  <data name="Card_Subtitle" xml:space="preserve"><value>Ekstre · son ödeme günü {0} · {1}</value></data>
  <data name="Row_OpenDebts" xml:space="preserve"><value>{0} kartını Borçlar ekranında aç</value></data>
  <data name="Modal_CardExcluded" xml:space="preserve"><value>Kart ödemesi gider sayılmaz, kart borcunu kapatır. Harcamalar GİDERLER'de sayıldığı için bu bölüm toplamlara katılmaz.</value></data>
  <data name="Modal_CarryOver" xml:space="preserve"><value>{0} devreden dahil, faiz hariç.</value></data>
  <data name="Modal_CardUnpaidCarries" xml:space="preserve"><value>Ödenmeyen kısım kart borcunda devreder.</value></data>
  <data name="Modal_BelowMinimum" xml:space="preserve"><value>Asgari ödemenin ({0}) altında ödendi: gecikme faizi ve kredi notu riski.</value></data>
  <data name="Modal_OpenDebts" xml:space="preserve"><value>Borçlar ekranında aç</value></data>
  <data name="Cell_AutomationBelowMinimum" xml:space="preserve"><value>asgari ödemenin altında</value></data>
```

- [ ] **Step 2: Write failing tests**

`tests/HomeCoffer.App.Tests/CardPaymentsTests.cs`:

```csharp
using HomeCoffer.App.ViewModels;
using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;

namespace HomeCoffer.App.Tests;

/// <summary>The fixture's day is 10 June 2026. The card is due on the 15th, estimated at 12000 TRY.</summary>
public sealed class CardPaymentsTests : EditorFixture
{
    private readonly Card _card;

    public CardPaymentsTests()
    {
        _card = new Card(CardId.New(), "Bonus", Try, 15, new Money(12000, Try), new BudgetMonth(2026, 5));
        Store.AddCard(_card, new Statement(_card.Id, new BudgetMonth(2026, 5), new Money(9000, Try)));
        Store.SetStatement(new Statement(_card.Id, new BudgetMonth(2026, 6), new Money(14500, Try), new Money(4350, Try)));
        Screen.Rebuild();
    }

    private LineRowViewModel CardRow => Screen.Rows.OfType<LineRowViewModel>().Single(r => r.Label == "Bonus");

    [Fact]
    public void The_card_section_comes_after_expenses_with_its_card()
    {
        var sections = Screen.Rows.Select((row, index) => (row, index)).ToArray();
        var cardSection = sections.Single(x => x.row is NoteSectionRowViewModel).index;
        var cardLine = sections.Single(x => x.row is LineRowViewModel { Label: "Bonus" }).index;

        Assert.True(cardSection > sections.Last(x => x.row is SectionRowViewModel).index);
        Assert.Equal(cardSection + 1, cardLine);
    }

    [Fact]
    public void Card_cells_show_the_statement_and_do_not_change_the_totals()
    {
        var before = Screen.Totals.Select(t => t.Cells[5].Text).ToArray();

        Assert.True(CardRow.Cells[5].IsPlanned);
        Assert.Contains("14", CardRow.Cells[5].Text, StringComparison.Ordinal);
        Screen.QuickRealizeCard(_card.Id, new BudgetMonth(2026, 6));
        Assert.True(CardRow.Cells[5].IsRealized);
        Assert.Equal(before, Screen.Totals.Select(t => t.Cells[5].Text));
    }

    [Fact]
    public void Without_cards_there_is_no_card_section()
    {
        Store.DeleteCard(_card.Id);
        Screen.Rebuild();

        Assert.DoesNotContain(Screen.Rows, r => r is NoteSectionRowViewModel);
    }

    [Fact]
    public void A_partial_payment_shows_carry_over_and_below_minimum_in_the_dialog()
    {
        Screen.OpenCardDetails(_card.Id, new BudgetMonth(2026, 6));
        var details = Assert.IsType<CardCellDetailsViewModel>(Screen.Details);

        details.AmountInput = "4000";
        details.AddEntryCommand.Execute(null);

        Assert.NotNull(details.DeviationText);
        Assert.NotNull(details.BelowMinimumText);
        Assert.True(CardRow.Cells[5].IsBelowMinimum);
        Assert.True(CardRow.Cells[6].IsPlanned);
        Screen.OpenCardDetails(_card.Id, new BudgetMonth(2026, 7));
        Assert.NotNull(Assert.IsType<CardCellDetailsViewModel>(Screen.Details).CarryOverText);
    }

    [Fact]
    public void Undo_in_the_card_dialog_brings_back_the_plan()
    {
        Screen.QuickRealizeCard(_card.Id, new BudgetMonth(2026, 6));
        Screen.OpenCardDetails(_card.Id, new BudgetMonth(2026, 6));
        var details = (CardCellDetailsViewModel)Screen.Details!;

        details.UndoCommand.Execute(null);

        Assert.True(CardRow.Cells[5].IsPlanned);
    }

    [Fact]
    public void The_card_row_header_and_the_dialog_link_open_the_debts_screen()
    {
        var opened = 0;
        var screen = new PaymentTrackingViewModel(Store, TimeProvider.System, () => opened++);
        screen.SelectedYear = new BudgetYear(2026, 1); // the card's year, whatever today is
        var row = screen.Rows.OfType<LineRowViewModel>().Single(r => r.Label == "Bonus");

        row.EditCommand!.Execute(null);
        screen.OpenCardDetails(_card.Id, new BudgetMonth(2026, 6));
        ((CardCellDetailsViewModel)screen.Details!).OpenDebtsCommand.Execute(null);

        Assert.Equal(2, opened);
        Assert.Null(screen.Details);
    }
}
```

- [ ] **Step 3: Run to verify they fail**

Run: `dotnet test --project tests/HomeCoffer.App.Tests --filter-class "HomeCoffer.App.Tests.CardPaymentsTests"`
Expected: build fails (`NoteSectionRowViewModel`, `QuickRealizeCard`, … missing).

- [ ] **Step 4: Implement the view models**

`CellViewModel.cs` — add the below-minimum flag (constructor gets `bool belowMinimum = false`), and a card factory:

```csharp
    private CellViewModel(string text, CellStatus status, bool adverse, string automationName, bool belowMinimum = false)
    {
        Text = text;
        Status = status;
        IsAdverse = adverse;
        IsBelowMinimum = belowMinimum;
        AutomationName = automationName;
    }

    /// <summary>A card paid below its statement's minimum: the warning icon turns red.</summary>
    public bool IsBelowMinimum { get; }

    public bool IsAdverseOnly => IsAdverse && !IsBelowMinimum;

    public static CellViewModel ForCard(Card card, BudgetMonth month, CardCell cell, PaymentTrackingViewModel screen)
    {
        var shown = cell.Actual ?? cell.Planned;
        var text = shown is { } amount ? DisplayText.Amount(amount) : "";
        var spoken = shown is { } value ? DisplayText.AmountWithCurrency(value) : "";
        var name = DisplayText.Format(Strings.Cell_Automation, card.Name, DisplayText.MonthLong(month), DisplayText.Status(cell.Status), spoken);
        if (cell.AdverseDeviation)
        {
            name += ", " + Strings.Cell_AutomationAdverse;
        }

        if (cell.BelowMinimum)
        {
            name += ", " + Strings.Cell_AutomationBelowMinimum;
        }

        var interactive = cell.Status != CellStatus.Empty || card.IsActiveIn(month);
        return new CellViewModel(text, cell.Status, cell.AdverseDeviation, name, cell.BelowMinimum)
        {
            OpenCommand = interactive ? new RelayCommand(() => screen.OpenCardDetails(card.Id, month)) : null,
            QuickRealizeCommand = interactive ? new RelayCommand(() => screen.QuickRealizeCard(card.Id, month)) : null,
        };
    }
```

(add `using HomeCoffer.Domain.Cards;`).

`LineRowViewModel.cs`:

```csharp
    public static LineRowViewModel ForCard(CardRow row, IReadOnlyList<BudgetMonth> months, PaymentTrackingViewModel screen)
    {
        var card = row.Card;
        var cells = row.Cells.Select((cell, i) => CellViewModel.ForCard(card, months[i], cell, screen)).ToArray();
        return new LineRowViewModel(card.Name, DisplayText.Format(Strings.Card_Subtitle, card.DueDay, card.Currency.Code), 0, cells,
            DisplayText.Amount(row.AnnualTotal))
        {
            EditCommand = new RelayCommand(screen.ShowDebts),
            EditLabel = DisplayText.Format(Strings.Row_OpenDebts, card.Name),
        };
    }
```

`PaymentTrackingViewModel.cs` changes:

```csharp
    private readonly Action? _showDebts;

    public PaymentTrackingViewModel(BudgetStore store, TimeProvider time, Action? showDebts = null)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _time = time ?? throw new ArgumentNullException(nameof(time));
        _showDebts = showDebts;
        var currentYear = Calendar.YearOf(Today);
        Years = [currentYear.Previous(), currentYear, currentYear.Next()];
        SelectedYear = currentYear; // builds the grid
    }
```

```csharp
    /// <summary>The open cell dialog: <see cref="CellDetailsViewModel"/> (item) or <see cref="CardCellDetailsViewModel"/>.</summary>
    [ObservableProperty]
    public partial ObservableObject? Details { get; set; }

    partial void OnDetailsChanged(ObservableObject? value) => OnPropertyChanged(nameof(IsDialogOpen));
```

In `Rebuild()`:

```csharp
        // The month before the year is loaded too: January's card plan includes December's unpaid part.
        var records = _store.LoadRecords(SelectedYear.First.Previous(), SelectedYear.Last);
        _grid = PaymentGrid.Build(SelectedYear, _store.LoadItems(), _store.LoadGroups(), records, Today, Calendar, ShowAll);
        var cardRows = CardRows.Build(SelectedYear, _store.LoadCards(), _store.LoadStatements(), records, Today, Calendar, ShowAll);
```

and after `AddSection(Strings.Section_Expense, …)`:

```csharp
        if (cardRows.Count > 0)
        {
            Rows.Add(new NoteSectionRowViewModel(Strings.Section_CardPayments, Strings.Section_NotInTotals));
            foreach (var row in cardRows)
            {
                Rows.Add(LineRowViewModel.ForCard(row, months, this));
            }
        }
```

New members:

```csharp
    internal void OpenCardDetails(CardId card, BudgetMonth month) =>
        Details = new CardCellDetailsViewModel(_store, card, month, this);

    /// <summary>Space on a planned or overdue card cell: pay its plan today.</summary>
    internal void QuickRealizeCard(CardId cardId, BudgetMonth month)
    {
        var card = _store.LoadCard(cardId);
        var cell = CardEvaluator.Evaluate(card, month, _store.StatementOf(cardId, month), _store.RecordOf(cardId, month),
            _store.RecordOf(cardId, month.Previous()), Today, Calendar);
        if (cell.Status is CellStatus.Planned or CellStatus.Overdue && cell.Planned is { } planned)
        {
            _store.AddEntry(cardId, month, planned, Today);
            Rebuild();
        }
    }

    /// <summary>Leaves for the Debts screen (closing any open cell dialog).</summary>
    internal void ShowDebts()
    {
        Details = null;
        _showDebts?.Invoke();
    }
```

At the bottom of the file:

```csharp
/// <summary>A section heading without an add button, with a short note (CARD PAYMENTS · not in the totals).</summary>
public sealed record NoteSectionRowViewModel(string Title, string Note);
```

Add `using HomeCoffer.Domain.Cards;`.

`src/HomeCoffer.App/ViewModels/CardCellDetailsViewModel.cs`:

```csharp
using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Data;
using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.App.ViewModels;

/// <summary>The dialog of one card payment cell: plan (statement or estimate), payments, carry-over and warnings.</summary>
public sealed partial class CardCellDetailsViewModel : ObservableObject
{
    private readonly BudgetStore _store;
    private readonly Card _card;
    private readonly BudgetMonth _month;
    private readonly PaymentTrackingViewModel _screen;

    public CardCellDetailsViewModel(BudgetStore store, CardId cardId, BudgetMonth month, PaymentTrackingViewModel screen)
    {
        _store = store;
        _card = store.LoadCard(cardId);
        _month = month;
        _screen = screen;
        Title = $"{_card.Name} · {DisplayText.MonthLong(month)}";
        DueText = DisplayText.Date(_card.DueDateIn(month, store.Calendar));
        EntryDate = screen.Today.ToDateTime(TimeOnly.MinValue);
        Refresh();
    }

    public string Title { get; }

    public string DueText { get; }

    public string ExcludedText => Strings.Modal_CardExcluded;

    [ObservableProperty]
    public partial string StatusText { get; private set; } = "";

    [ObservableProperty]
    public partial string PlannedText { get; private set; } = "";

    [ObservableProperty]
    public partial string ActualText { get; private set; } = "";

    [ObservableProperty]
    public partial string? CarryOverText { get; private set; }

    [ObservableProperty]
    public partial string? DeviationText { get; private set; }

    [ObservableProperty]
    public partial string? BelowMinimumText { get; private set; }

    [ObservableProperty]
    public partial string? OverdueText { get; private set; }

    [ObservableProperty]
    public partial bool CanRealizeAsPlanned { get; private set; }

    [ObservableProperty]
    public partial bool CanUndo { get; private set; }

    [ObservableProperty]
    public partial string AmountInput { get; set; } = "";

    [ObservableProperty]
    public partial DateTime? EntryDate { get; set; }

    [ObservableProperty]
    public partial string? Error { get; private set; }

    public ObservableCollection<string> Entries { get; } = [];

    private DateOnly Date => EntryDate is { } date ? DateOnly.FromDateTime(date) : _screen.Today;

    private CardCell Evaluate() => CardEvaluator.Evaluate(_card, _month, _store.StatementOf(_card.Id, _month),
        _store.RecordOf(_card.Id, _month), _store.RecordOf(_card.Id, _month.Previous()), _screen.Today, _store.Calendar);

    private void Refresh()
    {
        var cell = Evaluate();
        StatusText = DisplayText.Status(cell.Status);
        PlannedText = cell.Planned is { } planned ? DisplayText.AmountWithCurrency(planned) : Strings.Modal_Unplanned;
        ActualText = cell.Actual is { } actual ? DisplayText.AmountWithCurrency(actual) : Strings.Modal_NotRealized;
        CarryOverText = cell.CarryOver.IsZero ? null : DisplayText.Format(Strings.Modal_CarryOver, DisplayText.AmountWithCurrency(cell.CarryOver));
        DeviationText = cell.AdverseDeviation && cell.Planned is { } p && cell.Actual is { } a
            ? DisplayText.Format(Strings.Modal_DeviationText, DisplayText.AmountWithCurrency(p), DisplayText.AmountWithCurrency(a),
                DisplayText.AmountWithCurrency(a - p)) + " " + Strings.Modal_CardUnpaidCarries
            : null;
        BelowMinimumText = cell.BelowMinimum && cell.Minimum is { } min
            ? DisplayText.Format(Strings.Modal_BelowMinimum, DisplayText.AmountWithCurrency(min))
            : null;
        OverdueText = cell.Status == CellStatus.Overdue ? Strings.Modal_OverdueText : null;
        CanRealizeAsPlanned = cell.Status is CellStatus.Planned or CellStatus.Overdue;
        CanUndo = cell.Status == CellStatus.Realized;

        Entries.Clear();
        foreach (var entry in _store.RecordOf(_card.Id, _month)?.SubEntries ?? [])
        {
            Entries.Add($"{DisplayText.Date(entry.Date)}   {DisplayText.AmountWithCurrency(entry.Amount)}");
        }
    }

    [RelayCommand]
    private void RealizeAsPlanned()
    {
        if (Evaluate().Planned is { } planned)
        {
            _store.AddEntry(_card.Id, _month, planned, Date);
            Changed();
        }
    }

    [RelayCommand]
    private void AddEntry()
    {
        if (!decimal.TryParse(AmountInput, NumberStyles.Number, CultureInfo.CurrentCulture, out var amount) || amount == 0)
        {
            Error = Strings.Modal_InvalidAmount;
            return;
        }

        _store.AddEntry(_card.Id, _month, new Money(amount, _card.Currency), Date);
        AmountInput = "";
        Changed();
    }

    [RelayCommand]
    private void Undo()
    {
        _store.UndoRealization(_card.Id, _month);
        Changed();
    }

    [RelayCommand]
    private void OpenDebts() => _screen.ShowDebts();

    private void Changed()
    {
        Error = null;
        Refresh();
        _screen.Rebuild();
    }
}
```

`CellDetailsViewModel` is unchanged. Search for other uses of `Details` typed as `CellDetailsViewModel`
(`grep -rn "Details" tests/HomeCoffer.App.Tests src/HomeCoffer.App`) and add a cast where a test reads item
details, e.g. `((CellDetailsViewModel)Screen.Details!)`.

- [ ] **Step 5: Update the view**

In `PaymentTrackingView.axaml`, Rows `ItemsControl.DataTemplates`, add after the `SectionRowViewModel` template:

```xml
                <DataTemplate DataType="vm:NoteSectionRowViewModel">
                  <Border Background="#F3F4F6" BorderBrush="#D8DEE7" BorderThickness="0,1" Padding="16,10">
                    <StackPanel Orientation="Horizontal" Spacing="16">
                      <TextBlock Text="{Binding Title}" FontSize="12" FontWeight="Bold" LetterSpacing="1" Foreground="#1E3A5F"
                                 VerticalAlignment="Center" />
                      <TextBlock Text="{Binding Note}" FontSize="12" Foreground="#4B5563" VerticalAlignment="Center" />
                    </StackPanel>
                  </Border>
                </DataTemplate>
```

In the cell template, replace the single adverse `Path` with two (amber unless below minimum, then red):

```xml
                                <Path Classes="icon" Data="{StaticResource IconAdverse}" Stroke="#B45309" Width="12" Height="12"
                                      Margin="0,-11,-4,0" HorizontalAlignment="Right" VerticalAlignment="Top" IsVisible="{Binding IsAdverseOnly}" />
                                <Path Classes="icon" Data="{StaticResource IconAdverse}" Stroke="#B91C1C" Width="12" Height="12"
                                      Margin="0,-11,-4,0" HorizontalAlignment="Right" VerticalAlignment="Top" IsVisible="{Binding IsBelowMinimum}" />
```

Change the details dialog host from a single `ContentTemplate` to type-picked templates. Replace

```xml
    <ContentControl Content="{Binding Details}">
      <ContentControl.ContentTemplate>
        <DataTemplate x:DataType="vm:CellDetailsViewModel">
```

with

```xml
    <ContentControl Content="{Binding Details}">
      <ContentControl.DataTemplates>
        <DataTemplate DataType="vm:CellDetailsViewModel">
```

and its closing `</ContentControl.ContentTemplate>` with `</ContentControl.DataTemplates>`. Before that closing tag add the
card dialog template:

```xml
        <DataTemplate DataType="vm:CardCellDetailsViewModel">
          <Border Background="#73111827">
            <Border Background="White" CornerRadius="14" MaxWidth="560" Margin="16" Padding="20" VerticalAlignment="Center"
                    BoxShadow="0 20 50 0 #40000000">
              <ScrollViewer MaxHeight="760">
                <StackPanel Spacing="14">
                  <Grid ColumnDefinitions="*,Auto">
                    <StackPanel Spacing="6">
                      <TextBlock Text="{Binding Title}" FontSize="18" FontWeight="Bold" Foreground="#111827" TextWrapping="Wrap" />
                      <Border Background="#F3F4F6" CornerRadius="999" Padding="10,3" HorizontalAlignment="Left">
                        <TextBlock Text="{Binding StatusText}" FontSize="12" FontWeight="SemiBold" />
                      </Border>
                    </StackPanel>
                    <Button Grid.Column="1" Content="✕" Width="44" Height="44" Background="Transparent" VerticalAlignment="Top"
                            Command="{Binding $parent[UserControl].((vm:PaymentTrackingViewModel)DataContext).CloseCommand}"
                            AutomationProperties.Name="{x:Static res:Strings.Modal_Close}" HotKey="Escape" />
                  </Grid>

                  <Border Background="#F3F4F6" CornerRadius="8" Padding="12">
                    <TextBlock Text="{Binding ExcludedText}" FontSize="13" Foreground="#374151" TextWrapping="Wrap" />
                  </Border>

                  <Grid ColumnDefinitions="*,*" RowDefinitions="Auto,Auto" ColumnSpacing="12" RowSpacing="12">
                    <StackPanel Grid.Column="1" Spacing="2">
                      <TextBlock Text="{x:Static res:Strings.Modal_Due}" FontSize="12" Foreground="#4B5563" />
                      <TextBlock Text="{Binding DueText}" FontWeight="Medium" />
                    </StackPanel>
                    <StackPanel Grid.Row="1" Spacing="2">
                      <TextBlock Text="{x:Static res:Strings.Modal_Planned}" FontSize="12" Foreground="#4B5563" />
                      <TextBlock Text="{Binding PlannedText}" FontWeight="SemiBold" />
                    </StackPanel>
                    <StackPanel Grid.Row="1" Grid.Column="1" Spacing="2">
                      <TextBlock Text="{x:Static res:Strings.Modal_Actual}" FontSize="12" Foreground="#4B5563" />
                      <TextBlock Text="{Binding ActualText}" FontWeight="SemiBold" />
                    </StackPanel>
                  </Grid>

                  <Border Background="#EFF6FF" BorderBrush="#93C5FD" BorderThickness="1" CornerRadius="8" Padding="12"
                          IsVisible="{Binding CarryOverText, Converter={x:Static ObjectConverters.IsNotNull}}">
                    <TextBlock Text="{Binding CarryOverText}" Foreground="#1E3A8A" FontSize="13" TextWrapping="Wrap" />
                  </Border>
                  <Border Background="#FFF7ED" BorderBrush="#FDBA74" BorderThickness="1" CornerRadius="8" Padding="12"
                          IsVisible="{Binding DeviationText, Converter={x:Static ObjectConverters.IsNotNull}}">
                    <TextBlock Text="{Binding DeviationText}" Foreground="#7C2D12" FontSize="13" TextWrapping="Wrap" />
                  </Border>
                  <Border Background="#FEF2F2" BorderBrush="#FCA5A5" BorderThickness="1" CornerRadius="8" Padding="12"
                          IsVisible="{Binding BelowMinimumText, Converter={x:Static ObjectConverters.IsNotNull}}">
                    <TextBlock Text="{Binding BelowMinimumText}" Foreground="#7F1D1D" FontSize="13" FontWeight="SemiBold" TextWrapping="Wrap" />
                  </Border>
                  <Border Background="#FEF2F2" BorderBrush="#FCA5A5" BorderThickness="1" CornerRadius="8" Padding="12"
                          IsVisible="{Binding OverdueText, Converter={x:Static ObjectConverters.IsNotNull}}">
                    <TextBlock Text="{Binding OverdueText}" Foreground="#7F1D1D" FontSize="13" TextWrapping="Wrap" />
                  </Border>

                  <StackPanel Spacing="4" IsVisible="{Binding Entries.Count}">
                    <TextBlock Text="{x:Static res:Strings.Modal_SubEntries}" FontSize="12" Foreground="#4B5563" />
                    <ItemsControl ItemsSource="{Binding Entries}">
                      <ItemsControl.ItemTemplate>
                        <DataTemplate x:DataType="x:String">
                          <TextBlock Text="{Binding}" FontSize="13" />
                        </DataTemplate>
                      </ItemsControl.ItemTemplate>
                    </ItemsControl>
                  </StackPanel>

                  <Button Content="{x:Static res:Strings.Modal_Realize}" Command="{Binding RealizeAsPlannedCommand}"
                          IsVisible="{Binding CanRealizeAsPlanned}" Background="#15803D" Foreground="White" FontWeight="SemiBold"
                          HorizontalAlignment="Stretch" HorizontalContentAlignment="Center" Height="44" />

                  <Grid ColumnDefinitions="*,*,Auto" ColumnSpacing="8">
                    <TextBox Text="{Binding AmountInput}" PlaceholderText="{x:Static res:Strings.Modal_Amount}"
                             AutomationProperties.Name="{x:Static res:Strings.Modal_Amount}" />
                    <CalendarDatePicker Grid.Column="1" SelectedDate="{Binding EntryDate}" HorizontalAlignment="Stretch"
                                        AutomationProperties.Name="{x:Static res:Strings.Modal_Date}" />
                    <Button Grid.Column="2" Content="{x:Static res:Strings.Modal_AddEntry}" Command="{Binding AddEntryCommand}" />
                  </Grid>
                  <TextBlock Text="{Binding Error}" Foreground="#B91C1C" FontSize="13"
                             IsVisible="{Binding Error, Converter={x:Static ObjectConverters.IsNotNull}}" />

                  <Grid ColumnDefinitions="*,Auto">
                    <Button Content="{x:Static res:Strings.Modal_Undo}" Command="{Binding UndoCommand}" IsVisible="{Binding CanUndo}"
                            HorizontalAlignment="Left" />
                    <Button Grid.Column="1" Content="{x:Static res:Strings.Modal_OpenDebts}" Command="{Binding OpenDebtsCommand}"
                            Background="Transparent" Foreground="#1E3A5F" />
                  </Grid>
                </StackPanel>
              </ScrollViewer>
            </Border>
          </Border>
        </DataTemplate>
```

- [ ] **Step 6: Run all tests and build**

Run: `dotnet build HomeCoffer.slnx && dotnet test --solution HomeCoffer.slnx`
Expected: build has 0 warnings (compiled XAML bindings resolve); all tests pass.

- [ ] **Step 7: Commit**

```bash
git add src/HomeCoffer.App tests/HomeCoffer.App.Tests
git commit -m "Show card payments in the grid with their own cell dialog

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Task 8: Debts screen with card boxes and the card dialog

**Files:**
- Create: `src/HomeCoffer.App/Formatting/InputNumber.cs`
- Create: `src/HomeCoffer.App/ViewModels/DebtsViewModel.cs`, `CardBoxViewModel.cs`, `CardEditorViewModel.cs`
- Create: `src/HomeCoffer.App/Views/DebtsView.axaml`, `DebtsView.axaml.cs`
- Modify: `Strings.resx`, `Strings.tr.resx`
- Test: `tests/HomeCoffer.App.Tests/DebtsTests.cs`

**Interfaces:**
- Consumes: store card methods (Task 6), `CardDraft` (Task 5), `CardPlan` (Task 2), `CurrencyCatalog`.
- Produces:
  - `InputNumber.Decimal(string text, out bool invalid) : decimal?`, `InputNumber.Int(string text, out bool invalid) : int?` (blank → null, not invalid).
  - `DebtsViewModel(BudgetStore store, TimeProvider time)` with `ObservableCollection<CardBoxViewModel> Cards`, `bool HasNoCards`,
    `CardEditorViewModel? Editor`, `bool IsDialogOpen`, `string TodayText`, `AddCardCommand`, `internal void Refresh()`,
    `internal void EditCard(CardId)`, `internal void CloseEditor()`, `internal void CardsChanged()`, `internal DateOnly Today`, `internal BudgetMonth CurrentMonth`.
  - `CardBoxViewModel` (read-only texts + `EditCommand`, `EditLabel`; Task 9 adds `UpdateStatementCommand`).
  - `CardEditorViewModel` (static `ForNew(BudgetStore, DebtsViewModel)`, `ForExisting(BudgetStore, DebtsViewModel, CardId)`).

- [ ] **Step 1: Add strings**

`Strings.resx`:

```xml
  <data name="Debts_Title" xml:space="preserve"><value>Debts</value></data>
  <data name="Debts_AddCard" xml:space="preserve"><value>+ Add card</value></data>
  <data name="Debts_CardsSection" xml:space="preserve"><value>CREDIT CARDS</value></data>
  <data name="Debts_NoCards" xml:space="preserve"><value>No cards yet. Add one to track its statement payments.</value></data>
  <data name="Card_CurrentStatement" xml:space="preserve"><value>Current statement</value></data>
  <data name="Card_NoStatement" xml:space="preserve"><value>Not entered (estimate {0})</value></data>
  <data name="Card_Minimum" xml:space="preserve"><value>Minimum payment</value></data>
  <data name="Card_DueDate" xml:space="preserve"><value>Due date</value></data>
  <data name="Card_FutureInstallments" xml:space="preserve"><value>Future instalments</value></data>
  <data name="Card_Estimate" xml:space="preserve"><value>Estimated monthly statement</value></data>
  <data name="Card_Limit" xml:space="preserve"><value>Limit</value></data>
  <data name="Card_LimitUsage" xml:space="preserve"><value>{0} · {1}% used</value></data>
  <data name="Card_CarryOverWarning" xml:space="preserve"><value>{0} of the {1} statement was not paid and carried over.</value></data>
  <data name="Card_InterestMonthly" xml:space="preserve"><value>{0}% monthly · for information</value></data>
  <data name="Card_InterestYearly" xml:space="preserve"><value>{0}% yearly · for information</value></data>
  <data name="Card_Edit" xml:space="preserve"><value>Edit</value></data>
  <data name="Card_EditLabel" xml:space="preserve"><value>Edit {0}</value></data>
  <data name="CardEditor_TitleNew" xml:space="preserve"><value>New card</value></data>
  <data name="CardEditor_TitleEdit" xml:space="preserve"><value>Edit card</value></data>
  <data name="CardEditor_Name" xml:space="preserve"><value>Card name</value></data>
  <data name="CardEditor_DueDay" xml:space="preserve"><value>Due day (1–31)</value></data>
  <data name="CardEditor_Statement" xml:space="preserve"><value>Current statement</value></data>
  <data name="CardEditor_Minimum" xml:space="preserve"><value>Minimum payment (optional)</value></data>
  <data name="CardEditor_ClosingDay" xml:space="preserve"><value>Statement closing day (optional)</value></data>
  <data name="CardEditor_Limit" xml:space="preserve"><value>Credit limit (optional)</value></data>
  <data name="CardEditor_Future" xml:space="preserve"><value>Future instalments total (optional)</value></data>
  <data name="CardEditor_Interest" xml:space="preserve"><value>Interest rate % (optional)</value></data>
  <data name="CardEditor_InterestPeriod" xml:space="preserve"><value>Interest period</value></data>
  <data name="CardEditor_Monthly" xml:space="preserve"><value>Monthly</value></data>
  <data name="CardEditor_Yearly" xml:space="preserve"><value>Yearly</value></data>
  <data name="CardEditor_NameRequired" xml:space="preserve"><value>Enter a card name.</value></data>
  <data name="CardEditor_Required" xml:space="preserve"><value>This field is required.</value></data>
  <data name="CardEditor_DayRange" xml:space="preserve"><value>Enter a day from 1 to 31.</value></data>
  <data name="CardEditor_Positive" xml:space="preserve"><value>Enter an amount greater than zero.</value></data>
  <data name="CardEditor_NotNegative" xml:space="preserve"><value>Enter zero or more.</value></data>
  <data name="CardEditor_MinimumAbove" xml:space="preserve"><value>The minimum cannot be more than the statement.</value></data>
  <data name="CardEditor_NotANumber" xml:space="preserve"><value>Enter a number.</value></data>
  <data name="CardEditor_LockedHint" xml:space="preserve"><value>It has recorded payments, so the currency cannot be changed.</value></data>
  <data name="CardEditor_Delete" xml:space="preserve"><value>Delete card</value></data>
  <data name="CardEditor_DeleteConfirm" xml:space="preserve"><value>Delete this card and its statements?</value></data>
  <data name="CardEditor_Close" xml:space="preserve"><value>Close card</value></data>
  <data name="CardEditor_CloseConfirm" xml:space="preserve"><value>Close this card? No payment is planned after this month; recorded payments stay.</value></data>
  <data name="CardEditor_CloseConfirmButton" xml:space="preserve"><value>Close card</value></data>
```

`Strings.tr.resx`:

```xml
  <data name="Debts_Title" xml:space="preserve"><value>Borçlar</value></data>
  <data name="Debts_AddCard" xml:space="preserve"><value>+ Kart ekle</value></data>
  <data name="Debts_CardsSection" xml:space="preserve"><value>KREDİ KARTLARI</value></data>
  <data name="Debts_NoCards" xml:space="preserve"><value>Henüz kart yok. Ekstre ödemelerini izlemek için bir kart ekleyin.</value></data>
  <data name="Card_CurrentStatement" xml:space="preserve"><value>Güncel ekstre</value></data>
  <data name="Card_NoStatement" xml:space="preserve"><value>Girilmedi (tahmini {0})</value></data>
  <data name="Card_Minimum" xml:space="preserve"><value>Asgari ödeme</value></data>
  <data name="Card_DueDate" xml:space="preserve"><value>Son ödeme</value></data>
  <data name="Card_FutureInstallments" xml:space="preserve"><value>İleriki taksitler</value></data>
  <data name="Card_Estimate" xml:space="preserve"><value>Tahmini aylık ekstre</value></data>
  <data name="Card_Limit" xml:space="preserve"><value>Limit</value></data>
  <data name="Card_LimitUsage" xml:space="preserve"><value>{0} · %{1} kullanılıyor</value></data>
  <data name="Card_CarryOverWarning" xml:space="preserve"><value>{1} ekstresinin {0} kadarı ödenmedi ve devretti.</value></data>
  <data name="Card_InterestMonthly" xml:space="preserve"><value>aylık %{0} · bilgi amaçlı</value></data>
  <data name="Card_InterestYearly" xml:space="preserve"><value>yıllık %{0} · bilgi amaçlı</value></data>
  <data name="Card_Edit" xml:space="preserve"><value>Düzenle</value></data>
  <data name="Card_EditLabel" xml:space="preserve"><value>{0} kartını düzenle</value></data>
  <data name="CardEditor_TitleNew" xml:space="preserve"><value>Yeni kart</value></data>
  <data name="CardEditor_TitleEdit" xml:space="preserve"><value>Kartı düzenle</value></data>
  <data name="CardEditor_Name" xml:space="preserve"><value>Kart adı</value></data>
  <data name="CardEditor_DueDay" xml:space="preserve"><value>Son ödeme günü (1–31)</value></data>
  <data name="CardEditor_Statement" xml:space="preserve"><value>Güncel ekstre borcu</value></data>
  <data name="CardEditor_Minimum" xml:space="preserve"><value>Asgari ödeme (isteğe bağlı)</value></data>
  <data name="CardEditor_ClosingDay" xml:space="preserve"><value>Hesap kesim günü (isteğe bağlı)</value></data>
  <data name="CardEditor_Limit" xml:space="preserve"><value>Kart limiti (isteğe bağlı)</value></data>
  <data name="CardEditor_Future" xml:space="preserve"><value>İleriki taksitlerin toplamı (isteğe bağlı)</value></data>
  <data name="CardEditor_Interest" xml:space="preserve"><value>Faiz oranı % (isteğe bağlı)</value></data>
  <data name="CardEditor_InterestPeriod" xml:space="preserve"><value>Faiz dönemi</value></data>
  <data name="CardEditor_Monthly" xml:space="preserve"><value>Aylık</value></data>
  <data name="CardEditor_Yearly" xml:space="preserve"><value>Yıllık</value></data>
  <data name="CardEditor_NameRequired" xml:space="preserve"><value>Kart adını girin.</value></data>
  <data name="CardEditor_Required" xml:space="preserve"><value>Bu alan zorunlu.</value></data>
  <data name="CardEditor_DayRange" xml:space="preserve"><value>1 ile 31 arasında bir gün girin.</value></data>
  <data name="CardEditor_Positive" xml:space="preserve"><value>Sıfırdan büyük bir tutar girin.</value></data>
  <data name="CardEditor_NotNegative" xml:space="preserve"><value>Sıfır ya da daha büyük bir değer girin.</value></data>
  <data name="CardEditor_MinimumAbove" xml:space="preserve"><value>Asgari ödeme ekstreden büyük olamaz.</value></data>
  <data name="CardEditor_NotANumber" xml:space="preserve"><value>Bir sayı girin.</value></data>
  <data name="CardEditor_LockedHint" xml:space="preserve"><value>Kayıtlı ödemesi olduğu için para birimi değiştirilemez.</value></data>
  <data name="CardEditor_Delete" xml:space="preserve"><value>Kartı sil</value></data>
  <data name="CardEditor_DeleteConfirm" xml:space="preserve"><value>Kart ve ekstreleri silinsin mi?</value></data>
  <data name="CardEditor_Close" xml:space="preserve"><value>Kartı kapat</value></data>
  <data name="CardEditor_CloseConfirm" xml:space="preserve"><value>Kart kapatılsın mı? Bu aydan sonra ödeme planlanmaz, kayıtlı ödemeler kalır.</value></data>
  <data name="CardEditor_CloseConfirmButton" xml:space="preserve"><value>Kartı kapat</value></data>
```

- [ ] **Step 2: Write failing tests**

`tests/HomeCoffer.App.Tests/DebtsTests.cs`:

```csharp
using HomeCoffer.App.ViewModels;
using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;

namespace HomeCoffer.App.Tests;

/// <summary>Debts screen on 10 June 2026 (fixture clock).</summary>
public sealed class DebtsTests : EditorFixture
{
    private static readonly TimeProvider June10 = new FixedTime(new DateTimeOffset(2026, 6, 10, 12, 0, 0, TimeSpan.Zero));

    private DebtsViewModel NewDebts() => new(Store, June10);

    private Card AddBonus()
    {
        var card = new Card(CardId.New(), "Bonus", Try, 15, new Money(12000, Try), new BudgetMonth(2026, 6))
        {
            CreditLimit = new Money(100000, Try), FutureInstallments = new Money(20000, Try), InterestRate = 4.25m,
        };
        Store.AddCard(card, new Statement(card.Id, new BudgetMonth(2026, 6), new Money(14500, Try), new Money(4350, Try)));
        return card;
    }

    [Fact]
    public void Without_cards_the_screen_says_so()
    {
        var debts = NewDebts();

        Assert.True(debts.HasNoCards);
        Assert.Empty(debts.Cards);
    }

    [Fact]
    public void A_card_box_shows_statement_minimum_due_date_and_limit_usage()
    {
        AddBonus();

        var box = Assert.Single(NewDebts().Cards);

        Assert.Equal("Bonus", box.Name);
        Assert.Contains("14", box.CurrentStatementText, StringComparison.Ordinal);
        Assert.NotNull(box.MinimumText);
        Assert.Contains("15", box.DueDateText, StringComparison.Ordinal);
        Assert.Contains("35", box.LimitText!, StringComparison.Ordinal); // (14500 + 20000) / 100000
        Assert.NotNull(box.InterestText);
        Assert.Null(box.CarryOverText);
    }

    [Fact]
    public void A_partial_payment_last_month_shows_the_carry_over_warning()
    {
        var card = AddBonus();
        Store.AddEntry(card.Id, new BudgetMonth(2026, 6), new Money(5000, Try), new DateOnly(2026, 6, 9));

        var box = Assert.Single(NewDebts().Cards);

        Assert.NotNull(box.CarryOverText); // July is now the current statement month
        Assert.Contains("12", box.CurrentStatementText, StringComparison.Ordinal); // not entered, estimate 12,000
    }

    [Fact]
    public void Closed_cards_leave_the_list()
    {
        var card = AddBonus();
        Store.CloseCard(card.Id, new BudgetMonth(2026, 6));

        Assert.Empty(NewDebts().Cards);
    }

    [Fact]
    public void Adding_a_card_through_the_dialog_saves_it_with_its_first_statement()
    {
        var debts = NewDebts();
        debts.AddCardCommand.Execute(null);
        var editor = debts.Editor!;

        editor.Name = "Bonus";
        editor.DueDayText = "15";
        editor.EstimateText = "12000";
        editor.StatementText = "14500";
        Assert.True(editor.CanSave);
        editor.SaveCommand.Execute(null);

        Assert.Null(debts.Editor);
        var card = Assert.Single(Store.LoadCards());
        Assert.Equal(new BudgetMonth(2026, 6), card.StartMonth); // due 15 June is still ahead on 10 June
        Assert.Equal(new Money(14500, Try), Store.StatementOf(card.Id, card.StartMonth)!.Amount);
        Assert.Single(debts.Cards);
    }

    [Fact]
    public void The_dialog_shows_errors_under_fields_and_blocks_saving()
    {
        var debts = NewDebts();
        debts.AddCardCommand.Execute(null);
        var editor = debts.Editor!;

        editor.Name = "Bonus";
        editor.DueDayText = "40";
        editor.EstimateText = "abc";
        editor.StatementText = "100";
        editor.MinimumText = "200";

        Assert.NotNull(editor.DueDayError);
        Assert.NotNull(editor.EstimateError);
        Assert.NotNull(editor.MinimumError);
        Assert.False(editor.CanSave);
    }

    [Fact]
    public void Editing_keeps_the_statement_fields_hidden_and_saves_changes()
    {
        var card = AddBonus();
        var debts = NewDebts();
        debts.EditCard(card.Id);
        var editor = debts.Editor!;

        Assert.False(editor.ShowsStatement);
        editor.Name = "Bonus Gold";
        editor.SaveCommand.Execute(null);

        Assert.Equal("Bonus Gold", Store.LoadCard(card.Id).Name);
    }

    [Fact]
    public void A_card_with_payments_is_closed_not_deleted_and_its_currency_is_locked()
    {
        var card = AddBonus();
        Store.AddEntry(card.Id, new BudgetMonth(2026, 6), new Money(14500, Try), new DateOnly(2026, 6, 9));
        var debts = NewDebts();
        debts.EditCard(card.Id);
        var editor = debts.Editor!;

        Assert.True(editor.IsCurrencyLocked);
        Assert.True(editor.ShowsCloseButton);
        Assert.False(editor.ShowsDeleteButton);
        editor.CloseCardCommand.Execute(null);
        editor.ConfirmCloseCommand.Execute(null);

        Assert.Equal(new BudgetMonth(2026, 6), Store.LoadCard(card.Id).ClosedMonth);
        Assert.Empty(debts.Cards);
    }

    [Fact]
    public void A_card_without_payments_can_be_deleted()
    {
        var card = AddBonus();
        var debts = NewDebts();
        debts.EditCard(card.Id);

        debts.Editor!.DeleteCommand.Execute(null);
        debts.Editor!.ConfirmDeleteCommand.Execute(null);

        Assert.Empty(Store.LoadCards());
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
```

- [ ] **Step 3: Run to verify they fail**

Run: `dotnet test --project tests/HomeCoffer.App.Tests --filter-class "HomeCoffer.App.Tests.DebtsTests"`
Expected: build fails.

- [ ] **Step 4: Implement**

`src/HomeCoffer.App/Formatting/InputNumber.cs`:

```csharp
using System.Globalization;

namespace HomeCoffer.App.Formatting;

/// <summary>Parses numbers typed in dialogs with the current culture (Turkish "4,25"). Blank is null, not invalid.</summary>
public static class InputNumber
{
    public static decimal? Decimal(string? text, out bool invalid)
    {
        invalid = false;
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        if (decimal.TryParse(text, NumberStyles.Number, CultureInfo.CurrentCulture, out var value))
        {
            return value;
        }

        invalid = true;
        return null;
    }

    public static int? Int(string? text, out bool invalid)
    {
        invalid = false;
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        if (int.TryParse(text, NumberStyles.Integer, CultureInfo.CurrentCulture, out var value))
        {
            return value;
        }

        invalid = true;
        return null;
    }
}
```

`src/HomeCoffer.App/ViewModels/CardBoxViewModel.cs`:

```csharp
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Data;
using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Monetary;

namespace HomeCoffer.App.ViewModels;

/// <summary>One card on the Debts screen. "Current" is the first unpaid month from today (the statement to pay next).</summary>
public sealed class CardBoxViewModel
{
    public CardBoxViewModel(BudgetStore store, Card card, DebtsViewModel screen)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(card);
        ArgumentNullException.ThrowIfNull(screen);
        var month = CardPlan.SuggestedStatementMonth(card, screen.CurrentMonth, m => store.RecordOf(card.Id, m) is not null);
        var statement = store.StatementOf(card.Id, month);
        var previous = month.Previous();
        var plan = CardPlan.PlanOf(card, month, null, store.RecordOf(card.Id, previous));

        Name = card.Name;
        InterestText = card.InterestRate is { } rate
            ? DisplayText.Format(card.InterestPeriod == InterestPeriod.Monthly ? Strings.Card_InterestMonthly : Strings.Card_InterestYearly, rate)
            : null;
        CurrentStatementText = statement is not null
            ? DisplayText.AmountWithCurrency(statement.Amount)
            : DisplayText.Format(Strings.Card_NoStatement, DisplayText.AmountWithCurrency(card.EstimatedStatement));
        MinimumText = statement?.Minimum is { } min ? DisplayText.AmountWithCurrency(min) : null;
        DueDateText = DisplayText.Date(card.DueDateIn(month, store.Calendar));
        FutureText = card.FutureInstallments is { } future ? DisplayText.AmountWithCurrency(future) : null;
        EstimateText = DisplayText.AmountWithCurrency(card.EstimatedStatement);
        LimitText = card.CreditLimit is { } limit ? LimitUsage(limit, statement?.Amount, card.FutureInstallments) : null;
        CarryOverText = plan is { CarryOver.IsZero: false }
            ? DisplayText.Format(Strings.Card_CarryOverWarning, DisplayText.AmountWithCurrency(plan.CarryOver), DisplayText.MonthLong(previous))
            : null;
        EditCommand = new RelayCommand(() => screen.EditCard(card.Id));
        EditLabel = DisplayText.Format(Strings.Card_EditLabel, card.Name);
    }

    public string Name { get; }

    public string? InterestText { get; }

    public string CurrentStatementText { get; }

    public string? MinimumText { get; }

    public string DueDateText { get; }

    public string? FutureText { get; }

    public string EstimateText { get; }

    public string? LimitText { get; }

    public string? CarryOverText { get; }

    public IRelayCommand EditCommand { get; }

    public string EditLabel { get; }

    private static string LimitUsage(Money limit, Money? statement, Money? future)
    {
        var used = (statement?.Amount ?? 0m) + (future?.Amount ?? 0m);
        var percent = Math.Round(used / limit.Amount * 100m, 0, MidpointRounding.AwayFromZero);
        return DisplayText.Format(Strings.Card_LimitUsage, DisplayText.AmountWithCurrency(limit), percent);
    }
}
```

`src/HomeCoffer.App/ViewModels/DebtsViewModel.cs`:

```csharp
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Data;
using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Periods;

namespace HomeCoffer.App.ViewModels;

/// <summary>The Debts screen. For now only its CREDIT CARDS section: one box per open card.</summary>
public sealed partial class DebtsViewModel : ObservableObject
{
    private readonly BudgetStore _store;
    private readonly TimeProvider _time;

    public DebtsViewModel(BudgetStore store, TimeProvider time)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _time = time ?? throw new ArgumentNullException(nameof(time));
        Refresh();
    }

    internal DateOnly Today => DateOnly.FromDateTime(_time.GetLocalNow().DateTime);

    internal BudgetMonth CurrentMonth => _store.Calendar.MonthOf(Today);

    public string TodayText => DisplayText.Format(Strings.PaymentTracking_Today, DisplayText.LongDate(Today));

    public ObservableCollection<CardBoxViewModel> Cards { get; } = [];

    [ObservableProperty]
    public partial bool HasNoCards { get; private set; }

    [ObservableProperty]
    public partial CardEditorViewModel? Editor { get; set; }

    public bool IsDialogOpen => Editor is not null;

    partial void OnEditorChanged(CardEditorViewModel? value) => OnPropertyChanged(nameof(IsDialogOpen));

    internal void Refresh()
    {
        Cards.Clear();
        foreach (var card in _store.LoadCards().Where(c => !c.IsClosed))
        {
            Cards.Add(new CardBoxViewModel(_store, card, this));
        }

        HasNoCards = Cards.Count == 0;
    }

    [RelayCommand]
    private void AddCard() => Editor = CardEditorViewModel.ForNew(_store, this);

    internal void EditCard(CardId card) => Editor = CardEditorViewModel.ForExisting(_store, this, card);

    internal void CloseEditor() => Editor = null;

    /// <summary>After a save, close or delete: close the dialog and redraw.</summary>
    internal void CardsChanged()
    {
        Editor = null;
        Refresh();
    }
}
```

(Task 9 adds `StatementEditor` to `IsDialogOpen`.)

`src/HomeCoffer.App/ViewModels/CardEditorViewModel.cs`:

```csharp
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Data;
using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Monetary;
using System.Globalization;

namespace HomeCoffer.App.ViewModels;

public sealed record InterestPeriodOption(InterestPeriod Period, string Label)
{
    public override string ToString() => Label;
}

/// <summary>Add or edit a card. A new card also asks for its current statement. Close/Delete live here.</summary>
public sealed partial class CardEditorViewModel : ObservableObject
{
    private readonly BudgetStore _store;
    private readonly DebtsViewModel _screen;
    private readonly Card? _existing;
    private readonly IReadOnlyList<CurrencyOption> _currencies;
    private readonly bool _ready;
    private CardDraft? _draft;

    private CardEditorViewModel(BudgetStore store, DebtsViewModel screen, Card? existing, CardDraft draft, bool hasPayments)
    {
        _store = store;
        _screen = screen;
        _existing = existing;
        _currencies = CurrencyCatalog.Options(store.LoadItems().Select(i => i.Currency).Concat(store.LoadCards().Select(c => c.Currency)));
        IsNew = existing is null;
        Title = IsNew ? Strings.CardEditor_TitleNew : Strings.CardEditor_TitleEdit;
        IsCurrencyLocked = hasPayments;
        ShowsStatement = IsNew;
        CanDelete = !IsNew && !hasPayments;
        CanClose = !IsNew && hasPayments;
        CurrencyChoices = _currencies.Select(c => c.Display).ToArray();
        InterestPeriodOptions = [new(InterestPeriod.Monthly, Strings.CardEditor_Monthly), new(InterestPeriod.Yearly, Strings.CardEditor_Yearly)];

        Name = draft.Name;
        CurrencyText = _currencies.FirstOrDefault(c => c.Currency == draft.Currency)?.Display ?? draft.Currency.Code;
        DueDayText = Text(draft.DueDay);
        EstimateText = Text(draft.EstimatedStatement);
        ClosingDayText = Text(draft.ClosingDay);
        LimitText = Text(draft.CreditLimit);
        FutureText = Text(draft.FutureInstallments);
        InterestText = Text(draft.InterestRate);
        SelectedInterestPeriod = InterestPeriodOptions.Single(o => o.Period == draft.InterestPeriod);
        ShowsDeleteButton = CanDelete;
        ShowsCloseButton = CanClose;
        _ready = true;
        Update();
    }

    public static CardEditorViewModel ForNew(BudgetStore store, DebtsViewModel screen)
    {
        ArgumentNullException.ThrowIfNull(store);
        var currency = CurrencyCatalog.DefaultFor(store.LoadItems().Select(i => i.Currency));
        return new CardEditorViewModel(store, screen, null, CardDraft.New(currency), hasPayments: false);
    }

    public static CardEditorViewModel ForExisting(BudgetStore store, DebtsViewModel screen, CardId id)
    {
        ArgumentNullException.ThrowIfNull(store);
        var card = store.LoadCard(id);
        return new CardEditorViewModel(store, screen, card, CardDraft.FromCard(card), store.HasRealizedCells(id));
    }

    public string Title { get; }

    public bool IsNew { get; }

    public bool IsCurrencyLocked { get; }

    public bool ShowsStatement { get; }

    public bool CanDelete { get; }

    public bool CanClose { get; }

    public IReadOnlyList<string> CurrencyChoices { get; }

    public IReadOnlyList<InterestPeriodOption> InterestPeriodOptions { get; }

    [ObservableProperty] public partial string Name { get; set; } = "";
    [ObservableProperty] public partial string CurrencyText { get; set; } = "";
    [ObservableProperty] public partial string DueDayText { get; set; } = "";
    [ObservableProperty] public partial string EstimateText { get; set; } = "";
    [ObservableProperty] public partial string StatementText { get; set; } = "";
    [ObservableProperty] public partial string MinimumText { get; set; } = "";
    [ObservableProperty] public partial string ClosingDayText { get; set; } = "";
    [ObservableProperty] public partial string LimitText { get; set; } = "";
    [ObservableProperty] public partial string FutureText { get; set; } = "";
    [ObservableProperty] public partial string InterestText { get; set; } = "";
    [ObservableProperty] public partial InterestPeriodOption SelectedInterestPeriod { get; set; } = null!; // set in the constructor

    [ObservableProperty] public partial string? NameError { get; private set; }
    [ObservableProperty] public partial string? CurrencyError { get; private set; }
    [ObservableProperty] public partial string? DueDayError { get; private set; }
    [ObservableProperty] public partial string? EstimateError { get; private set; }
    [ObservableProperty] public partial string? StatementError { get; private set; }
    [ObservableProperty] public partial string? MinimumError { get; private set; }
    [ObservableProperty] public partial string? ClosingDayError { get; private set; }
    [ObservableProperty] public partial string? LimitError { get; private set; }
    [ObservableProperty] public partial string? FutureError { get; private set; }
    [ObservableProperty] public partial string? InterestError { get; private set; }
    [ObservableProperty] public partial string? SaveError { get; private set; }
    [ObservableProperty] public partial bool CanSave { get; private set; }
    [ObservableProperty] public partial bool ConfirmingDelete { get; private set; }
    [ObservableProperty] public partial bool ConfirmingClose { get; private set; }
    [ObservableProperty] public partial bool ShowsDeleteButton { get; private set; }
    [ObservableProperty] public partial bool ShowsCloseButton { get; private set; }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is nameof(Name) or nameof(CurrencyText) or nameof(DueDayText) or nameof(EstimateText) or nameof(StatementText)
            or nameof(MinimumText) or nameof(ClosingDayText) or nameof(LimitText) or nameof(FutureText) or nameof(InterestText)
            or nameof(SelectedInterestPeriod))
        {
            Update();
        }
    }

    partial void OnConfirmingDeleteChanged(bool value) => ShowsDeleteButton = CanDelete && !value;

    partial void OnConfirmingCloseChanged(bool value) => ShowsCloseButton = CanClose && !value;

    [RelayCommand]
    private void Save()
    {
        Update();
        if (!CanSave || _draft is not { } draft)
        {
            return;
        }

        try
        {
            if (_existing is null)
            {
                var start = Card.StartMonthFor(draft.DueDay!.Value, _screen.Today, _store.Calendar);
                var card = draft.ToCard(CardId.New(), start);
                var minimum = draft.Minimum is { } min ? new Money(min, card.Currency) : (Money?)null;
                _store.AddCard(card, new Statement(card.Id, start, new Money(draft.Statement!.Value, card.Currency), minimum));
            }
            else
            {
                _store.UpdateCard(draft.ToCard(_existing.Id, _existing.StartMonth));
            }

            _screen.CardsChanged();
        }
        catch (InvalidOperationException)
        {
            SaveError = Strings.Editor_SaveFailed;
        }
    }

    [RelayCommand]
    private void Cancel() => _screen.CloseEditor();

    [RelayCommand]
    private void Delete() => ConfirmingDelete = true;

    [RelayCommand]
    private void CancelDelete() => ConfirmingDelete = false;

    [RelayCommand]
    private void ConfirmDelete()
    {
        if (_existing is null || !CanDelete)
        {
            return;
        }

        try
        {
            _store.DeleteCard(_existing.Id);
            _screen.CardsChanged();
        }
        catch (InvalidOperationException)
        {
            SaveError = Strings.Editor_DeleteFailed;
        }
    }

    [RelayCommand]
    private void CloseCard() => ConfirmingClose = true;

    [RelayCommand]
    private void CancelClose() => ConfirmingClose = false;

    [RelayCommand]
    private void ConfirmClose()
    {
        if (_existing is null || !CanClose)
        {
            return;
        }

        var month = _screen.CurrentMonth < _existing.StartMonth ? _existing.StartMonth : _screen.CurrentMonth;
        _store.CloseCard(_existing.Id, month);
        _screen.CardsChanged();
    }

    private void Update()
    {
        if (!_ready)
        {
            return;
        }

        SaveError = null;
        var currency = CurrencyCatalog.Find(_currencies, CurrencyText)?.Currency;
        CurrencyError = currency is null ? Strings.Editor_CurrencyUnknown : null;
        var dueDay = InputNumber.Int(DueDayText, out var dueDayBad);
        var estimate = InputNumber.Decimal(EstimateText, out var estimateBad);
        var statement = InputNumber.Decimal(StatementText, out var statementBad);
        var minimum = InputNumber.Decimal(MinimumText, out var minimumBad);
        var closingDay = InputNumber.Int(ClosingDayText, out var closingBad);
        var limit = InputNumber.Decimal(LimitText, out var limitBad);
        var future = InputNumber.Decimal(FutureText, out var futureBad);
        var interest = InputNumber.Decimal(InterestText, out var interestBad);

        var draft = new CardDraft
        {
            Name = Name,
            Currency = currency ?? _existing?.Currency ?? CurrencyCatalog.DefaultFor([]),
            DueDay = dueDay,
            EstimatedStatement = estimate,
            Statement = statement,
            Minimum = minimum,
            ClosingDay = closingDay,
            CreditLimit = limit,
            FutureInstallments = future,
            InterestRate = interest,
            InterestPeriod = SelectedInterestPeriod.Period,
            IsNew = IsNew,
        };
        var errors = draft.Validate();
        string? ErrorOf(CardField field, bool notANumber) =>
            notANumber ? Strings.CardEditor_NotANumber : errors.Where(e => e.Field == field).Select(Message).FirstOrDefault();

        NameError = ErrorOf(CardField.Name, false);
        DueDayError = ErrorOf(CardField.DueDay, dueDayBad);
        EstimateError = ErrorOf(CardField.EstimatedStatement, estimateBad);
        StatementError = IsNew ? ErrorOf(CardField.Statement, statementBad) : null;
        MinimumError = IsNew ? ErrorOf(CardField.Minimum, minimumBad) : null;
        ClosingDayError = ErrorOf(CardField.ClosingDay, closingBad);
        LimitError = ErrorOf(CardField.CreditLimit, limitBad);
        FutureError = ErrorOf(CardField.FutureInstallments, futureBad);
        InterestError = ErrorOf(CardField.InterestRate, interestBad);

        // A pristine new dialog shows no "required" errors until the user has typed something.
        if (IsNew && string.IsNullOrEmpty(Name) && string.IsNullOrEmpty(DueDayText) && string.IsNullOrEmpty(EstimateText) && string.IsNullOrEmpty(StatementText))
        {
            NameError = DueDayError = EstimateError = StatementError = null;
        }

        var anyInvalidNumber = dueDayBad || estimateBad || (IsNew && (statementBad || minimumBad)) || closingBad || limitBad || futureBad || interestBad;
        _draft = errors.Count == 0 && currency is not null && !anyInvalidNumber ? draft : null;
        CanSave = _draft is not null;
    }

    private static string Message(CardDraftError error) => error.Problem switch
    {
        CardProblem.Required when error.Field == CardField.Name => Strings.CardEditor_NameRequired,
        CardProblem.Required => Strings.CardEditor_Required,
        CardProblem.OutOfRange => Strings.CardEditor_DayRange,
        CardProblem.Negative => Strings.CardEditor_NotNegative,
        CardProblem.AboveStatement => Strings.CardEditor_MinimumAbove,
        _ => Strings.CardEditor_Positive,
    };

    private static string Text(int? value) => value?.ToString(CultureInfo.CurrentCulture) ?? "";

    private static string Text(decimal? value) => value?.ToString(CultureInfo.CurrentCulture) ?? "";
}
```

Note for the implementer: if the analyzers refuse several `[ObservableProperty]` declarations on one line, put each
on its own lines as in `ItemEditorViewModel`. `CurrencyCatalog.DefaultFor([])` must accept an empty sequence; check
its implementation and use the TRY fallback it returns.

`src/HomeCoffer.App/Views/DebtsView.axaml.cs`:

```csharp
using Avalonia.Controls;

namespace HomeCoffer.App.Views;

public partial class DebtsView : UserControl
{
    public DebtsView() => InitializeComponent();
}
```

`src/HomeCoffer.App/Views/DebtsView.axaml` (header, card boxes, card dialog; field styles copied from the payment
tracking view so the dialogs look the same):

```xml
<UserControl xmlns="https://github.com/avaloniaui"
             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
             xmlns:res="using:HomeCoffer.App.Resources"
             xmlns:vm="using:HomeCoffer.App.ViewModels"
             x:Class="HomeCoffer.App.Views.DebtsView"
             x:DataType="vm:DebtsViewModel"
             FontSize="14" Foreground="#1F2937">
  <UserControl.Styles>
    <Style Selector="TextBlock.fieldLabel">
      <Setter Property="FontSize" Value="13" />
      <Setter Property="FontWeight" Value="SemiBold" />
      <Setter Property="Foreground" Value="#374151" />
    </Style>
    <Style Selector="TextBlock.fieldError">
      <Setter Property="FontSize" Value="12" />
      <Setter Property="Foreground" Value="#B91C1C" />
      <Setter Property="TextWrapping" Value="Wrap" />
    </Style>
    <Style Selector="TextBlock.caption">
      <Setter Property="FontSize" Value="12" />
      <Setter Property="Foreground" Value="#4B5563" />
    </Style>
  </UserControl.Styles>

  <Panel>
    <DockPanel Margin="24" IsEnabled="{Binding !IsDialogOpen}">
      <Grid DockPanel.Dock="Top" ColumnDefinitions="*,Auto" Margin="0,0,0,16">
        <StackPanel Spacing="4">
          <TextBlock Text="{x:Static res:Strings.Debts_Title}" FontSize="24" FontWeight="Bold" Foreground="#111827" />
          <TextBlock Text="{Binding TodayText}" FontSize="13" Foreground="#4B5563" />
        </StackPanel>
        <Button Grid.Column="1" Content="{x:Static res:Strings.Debts_AddCard}" Command="{Binding AddCardCommand}" VerticalAlignment="Bottom"
                Height="36" Padding="14,0" FontWeight="SemiBold" Foreground="White" Background="#1E3A5F" CornerRadius="6"
                VerticalContentAlignment="Center" />
      </Grid>

      <ScrollViewer>
        <StackPanel Spacing="10" MaxWidth="1100" HorizontalAlignment="Left">
          <TextBlock Text="{x:Static res:Strings.Debts_CardsSection}" FontSize="12" FontWeight="Bold" LetterSpacing="1" Foreground="#1E3A5F" />
          <TextBlock Text="{x:Static res:Strings.Debts_NoCards}" IsVisible="{Binding HasNoCards}" Foreground="#4B5563" />
          <ItemsControl ItemsSource="{Binding Cards}">
            <ItemsControl.ItemsPanel>
              <ItemsPanelTemplate><StackPanel Spacing="10" /></ItemsPanelTemplate>
            </ItemsControl.ItemsPanel>
            <ItemsControl.ItemTemplate>
              <DataTemplate x:DataType="vm:CardBoxViewModel">
                <Border Background="White" BorderBrush="#E5E7EB" BorderThickness="1" CornerRadius="10" Padding="16">
                  <StackPanel Spacing="12">
                    <Grid ColumnDefinitions="*,Auto">
                      <StackPanel Spacing="2">
                        <TextBlock Text="{Binding Name}" FontSize="16" FontWeight="Bold" Foreground="#111827" />
                        <TextBlock Classes="caption" Text="{Binding InterestText}"
                                   IsVisible="{Binding InterestText, Converter={x:Static ObjectConverters.IsNotNull}}" />
                      </StackPanel>
                      <StackPanel Grid.Column="1" Orientation="Horizontal" Spacing="8" x:Name="Actions">
                        <Button Content="{x:Static res:Strings.Card_Edit}" Command="{Binding EditCommand}"
                                AutomationProperties.Name="{Binding EditLabel}" />
                      </StackPanel>
                    </Grid>
                    <WrapPanel>
                      <StackPanel Spacing="2" Width="200" Margin="0,0,12,8">
                        <TextBlock Classes="caption" Text="{x:Static res:Strings.Card_CurrentStatement}" />
                        <TextBlock Text="{Binding CurrentStatementText}" FontWeight="SemiBold" />
                      </StackPanel>
                      <StackPanel Spacing="2" Width="200" Margin="0,0,12,8"
                                  IsVisible="{Binding MinimumText, Converter={x:Static ObjectConverters.IsNotNull}}">
                        <TextBlock Classes="caption" Text="{x:Static res:Strings.Card_Minimum}" />
                        <TextBlock Text="{Binding MinimumText}" FontWeight="SemiBold" />
                      </StackPanel>
                      <StackPanel Spacing="2" Width="200" Margin="0,0,12,8">
                        <TextBlock Classes="caption" Text="{x:Static res:Strings.Card_DueDate}" />
                        <TextBlock Text="{Binding DueDateText}" FontWeight="SemiBold" />
                      </StackPanel>
                      <StackPanel Spacing="2" Width="200" Margin="0,0,12,8"
                                  IsVisible="{Binding FutureText, Converter={x:Static ObjectConverters.IsNotNull}}">
                        <TextBlock Classes="caption" Text="{x:Static res:Strings.Card_FutureInstallments}" />
                        <TextBlock Text="{Binding FutureText}" FontWeight="SemiBold" />
                      </StackPanel>
                      <StackPanel Spacing="2" Width="200" Margin="0,0,12,8">
                        <TextBlock Classes="caption" Text="{x:Static res:Strings.Card_Estimate}" />
                        <TextBlock Text="{Binding EstimateText}" FontWeight="SemiBold" />
                      </StackPanel>
                      <StackPanel Spacing="2" Width="260" Margin="0,0,12,8"
                                  IsVisible="{Binding LimitText, Converter={x:Static ObjectConverters.IsNotNull}}">
                        <TextBlock Classes="caption" Text="{x:Static res:Strings.Card_Limit}" />
                        <TextBlock Text="{Binding LimitText}" FontWeight="SemiBold" />
                      </StackPanel>
                    </WrapPanel>
                    <Border Background="#FFF7ED" BorderBrush="#FDBA74" BorderThickness="1" CornerRadius="8" Padding="12,8"
                            IsVisible="{Binding CarryOverText, Converter={x:Static ObjectConverters.IsNotNull}}">
                      <TextBlock Text="{Binding CarryOverText}" Foreground="#7C2D12" FontSize="13" TextWrapping="Wrap" />
                    </Border>
                  </StackPanel>
                </Border>
              </DataTemplate>
            </ItemsControl.ItemTemplate>
          </ItemsControl>
        </StackPanel>
      </ScrollViewer>
    </DockPanel>

    <!-- Card dialog (modal) -->
    <ContentControl Content="{Binding Editor}">
      <ContentControl.ContentTemplate>
        <DataTemplate x:DataType="vm:CardEditorViewModel">
          <Border Background="#73111827">
            <Border Background="White" CornerRadius="14" MaxWidth="640" Margin="16" Padding="20" VerticalAlignment="Center"
                    BoxShadow="0 20 50 0 #40000000">
              <ScrollViewer MaxHeight="820">
                <StackPanel Spacing="14">
                  <Grid ColumnDefinitions="*,Auto">
                    <TextBlock Text="{Binding Title}" FontSize="18" FontWeight="Bold" Foreground="#111827" />
                    <Button Grid.Column="1" Content="✕" Width="44" Height="44" Background="Transparent" Command="{Binding CancelCommand}"
                            AutomationProperties.Name="{x:Static res:Strings.Modal_Close}" HotKey="Escape" />
                  </Grid>

                  <Grid ColumnDefinitions="*,*" RowDefinitions="Auto,Auto,Auto,Auto,Auto,Auto" ColumnSpacing="12" RowSpacing="12">
                    <StackPanel Spacing="4" Grid.ColumnSpan="2">
                      <TextBlock Classes="fieldLabel" Text="{x:Static res:Strings.CardEditor_Name}" />
                      <TextBox Text="{Binding Name}" AutomationProperties.Name="{x:Static res:Strings.CardEditor_Name}"
                               AttachedToVisualTree="OnFirstFieldAttached" />
                      <TextBlock Classes="fieldError" Text="{Binding NameError}" IsVisible="{Binding NameError, Converter={x:Static ObjectConverters.IsNotNull}}" />
                    </StackPanel>

                    <StackPanel Grid.Row="1" Spacing="4">
                      <TextBlock Classes="fieldLabel" Text="{x:Static res:Strings.Editor_Currency}" />
                      <AutoCompleteBox Text="{Binding CurrencyText}" ItemsSource="{Binding CurrencyChoices}" FilterMode="Contains"
                                       IsEnabled="{Binding !IsCurrencyLocked}" AutomationProperties.Name="{x:Static res:Strings.Editor_Currency}" />
                      <TextBlock Classes="fieldError" Text="{Binding CurrencyError}" IsVisible="{Binding CurrencyError, Converter={x:Static ObjectConverters.IsNotNull}}" />
                      <TextBlock Text="{x:Static res:Strings.CardEditor_LockedHint}" IsVisible="{Binding IsCurrencyLocked}" FontSize="12" Foreground="#4B5563" TextWrapping="Wrap" />
                    </StackPanel>
                    <StackPanel Grid.Row="1" Grid.Column="1" Spacing="4">
                      <TextBlock Classes="fieldLabel" Text="{x:Static res:Strings.CardEditor_DueDay}" />
                      <TextBox Text="{Binding DueDayText}" AutomationProperties.Name="{x:Static res:Strings.CardEditor_DueDay}" />
                      <TextBlock Classes="fieldError" Text="{Binding DueDayError}" IsVisible="{Binding DueDayError, Converter={x:Static ObjectConverters.IsNotNull}}" />
                    </StackPanel>

                    <StackPanel Grid.Row="2" Spacing="4" IsVisible="{Binding ShowsStatement}">
                      <TextBlock Classes="fieldLabel" Text="{x:Static res:Strings.CardEditor_Statement}" />
                      <TextBox Text="{Binding StatementText}" AutomationProperties.Name="{x:Static res:Strings.CardEditor_Statement}" />
                      <TextBlock Classes="fieldError" Text="{Binding StatementError}" IsVisible="{Binding StatementError, Converter={x:Static ObjectConverters.IsNotNull}}" />
                    </StackPanel>
                    <StackPanel Grid.Row="2" Grid.Column="1" Spacing="4" IsVisible="{Binding ShowsStatement}">
                      <TextBlock Classes="fieldLabel" Text="{x:Static res:Strings.CardEditor_Minimum}" />
                      <TextBox Text="{Binding MinimumText}" AutomationProperties.Name="{x:Static res:Strings.CardEditor_Minimum}" />
                      <TextBlock Classes="fieldError" Text="{Binding MinimumError}" IsVisible="{Binding MinimumError, Converter={x:Static ObjectConverters.IsNotNull}}" />
                    </StackPanel>

                    <StackPanel Grid.Row="3" Spacing="4">
                      <TextBlock Classes="fieldLabel" Text="{x:Static res:Strings.Card_Estimate}" />
                      <TextBox Text="{Binding EstimateText}" AutomationProperties.Name="{x:Static res:Strings.Card_Estimate}" />
                      <TextBlock Classes="fieldError" Text="{Binding EstimateError}" IsVisible="{Binding EstimateError, Converter={x:Static ObjectConverters.IsNotNull}}" />
                    </StackPanel>
                    <StackPanel Grid.Row="3" Grid.Column="1" Spacing="4">
                      <TextBlock Classes="fieldLabel" Text="{x:Static res:Strings.CardEditor_ClosingDay}" />
                      <TextBox Text="{Binding ClosingDayText}" AutomationProperties.Name="{x:Static res:Strings.CardEditor_ClosingDay}" />
                      <TextBlock Classes="fieldError" Text="{Binding ClosingDayError}" IsVisible="{Binding ClosingDayError, Converter={x:Static ObjectConverters.IsNotNull}}" />
                    </StackPanel>

                    <StackPanel Grid.Row="4" Spacing="4">
                      <TextBlock Classes="fieldLabel" Text="{x:Static res:Strings.CardEditor_Limit}" />
                      <TextBox Text="{Binding LimitText}" AutomationProperties.Name="{x:Static res:Strings.CardEditor_Limit}" />
                      <TextBlock Classes="fieldError" Text="{Binding LimitError}" IsVisible="{Binding LimitError, Converter={x:Static ObjectConverters.IsNotNull}}" />
                    </StackPanel>
                    <StackPanel Grid.Row="4" Grid.Column="1" Spacing="4">
                      <TextBlock Classes="fieldLabel" Text="{x:Static res:Strings.CardEditor_Future}" />
                      <TextBox Text="{Binding FutureText}" AutomationProperties.Name="{x:Static res:Strings.CardEditor_Future}" />
                      <TextBlock Classes="fieldError" Text="{Binding FutureError}" IsVisible="{Binding FutureError, Converter={x:Static ObjectConverters.IsNotNull}}" />
                    </StackPanel>

                    <StackPanel Grid.Row="5" Spacing="4">
                      <TextBlock Classes="fieldLabel" Text="{x:Static res:Strings.CardEditor_Interest}" />
                      <TextBox Text="{Binding InterestText}" AutomationProperties.Name="{x:Static res:Strings.CardEditor_Interest}" />
                      <TextBlock Classes="fieldError" Text="{Binding InterestError}" IsVisible="{Binding InterestError, Converter={x:Static ObjectConverters.IsNotNull}}" />
                    </StackPanel>
                    <StackPanel Grid.Row="5" Grid.Column="1" Spacing="4">
                      <TextBlock Classes="fieldLabel" Text="{x:Static res:Strings.CardEditor_InterestPeriod}" />
                      <ComboBox ItemsSource="{Binding InterestPeriodOptions}" SelectedItem="{Binding SelectedInterestPeriod}"
                                HorizontalAlignment="Stretch" AutomationProperties.Name="{x:Static res:Strings.CardEditor_InterestPeriod}" />
                    </StackPanel>
                  </Grid>

                  <TextBlock Classes="fieldError" Text="{Binding SaveError}" IsVisible="{Binding SaveError, Converter={x:Static ObjectConverters.IsNotNull}}" />

                  <Grid ColumnDefinitions="*,Auto" ColumnSpacing="12">
                    <StackPanel VerticalAlignment="Center" Spacing="6">
                      <Button Content="{x:Static res:Strings.CardEditor_Delete}" Command="{Binding DeleteCommand}" IsVisible="{Binding ShowsDeleteButton}"
                              Foreground="#B91C1C" Background="Transparent" BorderBrush="#FCA5A5" BorderThickness="1" />
                      <StackPanel Orientation="Horizontal" Spacing="8" IsVisible="{Binding ConfirmingDelete}">
                        <TextBlock Text="{x:Static res:Strings.CardEditor_DeleteConfirm}" VerticalAlignment="Center" FontSize="13" TextWrapping="Wrap" />
                        <Button Content="{x:Static res:Strings.Editor_DeleteConfirmButton}" Command="{Binding ConfirmDeleteCommand}" Background="#B91C1C" Foreground="White" />
                        <Button Content="{x:Static res:Strings.Editor_Keep}" Command="{Binding CancelDeleteCommand}" />
                      </StackPanel>
                      <Button Content="{x:Static res:Strings.CardEditor_Close}" Command="{Binding CloseCardCommand}" IsVisible="{Binding ShowsCloseButton}"
                              Foreground="#B91C1C" Background="Transparent" BorderBrush="#FCA5A5" BorderThickness="1" />
                      <StackPanel Spacing="8" IsVisible="{Binding ConfirmingClose}">
                        <TextBlock Text="{x:Static res:Strings.CardEditor_CloseConfirm}" FontSize="13" TextWrapping="Wrap" MaxWidth="320" />
                        <StackPanel Orientation="Horizontal" Spacing="8">
                          <Button Content="{x:Static res:Strings.CardEditor_CloseConfirmButton}" Command="{Binding ConfirmCloseCommand}" Background="#B91C1C" Foreground="White" />
                          <Button Content="{x:Static res:Strings.Editor_Keep}" Command="{Binding CancelCloseCommand}" />
                        </StackPanel>
                      </StackPanel>
                    </StackPanel>
                    <StackPanel Grid.Column="1" Orientation="Horizontal" Spacing="8" VerticalAlignment="Bottom">
                      <Button Content="{x:Static res:Strings.Editor_Cancel}" Command="{Binding CancelCommand}" />
                      <Button Content="{x:Static res:Strings.Editor_Save}" Command="{Binding SaveCommand}" IsEnabled="{Binding CanSave}"
                              Background="#1E3A5F" Foreground="White" FontWeight="SemiBold" IsDefault="True" />
                    </StackPanel>
                  </Grid>
                </StackPanel>
              </ScrollViewer>
            </Border>
          </Border>
        </DataTemplate>
      </ContentControl.ContentTemplate>
    </ContentControl>
  </Panel>
</UserControl>
```

Before writing the currency field, check how `PaymentTrackingView.axaml` binds the item dialog's currency field
(lines ~454-460) and use the same control and properties, so the two dialogs behave the same.

Add to `DebtsView.axaml.cs` the focus handler used above:

```csharp
    // A dialog is created when Editor is set: put the keyboard focus in its first field.
    private void OnFirstFieldAttached(object? sender, Avalonia.VisualTreeAttachmentEventArgs e)
    {
        if (sender is TextBox box)
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(() => box.Focus(), Avalonia.Threading.DispatcherPriority.Input);
        }
    }
```

- [ ] **Step 5: Run all tests and build**

Run: `dotnet build HomeCoffer.slnx && dotnet test --solution HomeCoffer.slnx`
Expected: 0 warnings; all pass.

- [ ] **Step 6: Commit**

```bash
git add src/HomeCoffer.App tests/HomeCoffer.App.Tests
git commit -m "Add the Debts screen with card boxes and the card dialog

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Task 9: Update statement dialog

**Files:**
- Create: `src/HomeCoffer.App/ViewModels/StatementEditorViewModel.cs`
- Modify: `DebtsViewModel.cs`, `CardBoxViewModel.cs`, `Views/DebtsView.axaml`, `Strings.resx`, `Strings.tr.resx`
- Test: `tests/HomeCoffer.App.Tests/StatementEditorTests.cs`

**Interfaces:**
- Consumes: `CardPlan.SuggestedStatementMonth`, `CardPlan.StatementMonths`, `CardDraft.ValidateStatement`, `BudgetStore.SetStatement`/`StatementOf`.
- Produces: `DebtsViewModel.StatementEditor` (`StatementEditorViewModel?`), `internal void UpdateStatement(CardId)`,
  `internal void CloseStatementEditor()`; `CardBoxViewModel.UpdateStatementCommand`, `UpdateStatementLabel`;
  `StatementEditorViewModel` with `Title`, `MonthOptions` (`IReadOnlyList<StatementMonthOption>`), `SelectedMonth`,
  `AmountText`, `MinimumText`, `AmountError`, `MinimumError`, `CanSave`, `SaveCommand`, `CancelCommand`;
  `StatementMonthOption(BudgetMonth Month, string Label)`.

- [ ] **Step 1: Add strings**

`Strings.resx`:

```xml
  <data name="Card_UpdateStatement" xml:space="preserve"><value>Update statement</value></data>
  <data name="Card_UpdateStatementLabel" xml:space="preserve"><value>Update the statement of {0}</value></data>
  <data name="StatementEditor_Title" xml:space="preserve"><value>Update statement · {0}</value></data>
  <data name="StatementEditor_Month" xml:space="preserve"><value>Statement month</value></data>
  <data name="StatementEditor_Amount" xml:space="preserve"><value>Statement amount</value></data>
```

`Strings.tr.resx`:

```xml
  <data name="Card_UpdateStatement" xml:space="preserve"><value>Ekstreyi güncelle</value></data>
  <data name="Card_UpdateStatementLabel" xml:space="preserve"><value>{0} ekstresini güncelle</value></data>
  <data name="StatementEditor_Title" xml:space="preserve"><value>Ekstreyi güncelle · {0}</value></data>
  <data name="StatementEditor_Month" xml:space="preserve"><value>Ekstre ayı</value></data>
  <data name="StatementEditor_Amount" xml:space="preserve"><value>Ekstre tutarı</value></data>
```

- [ ] **Step 2: Write failing tests**

`tests/HomeCoffer.App.Tests/StatementEditorTests.cs`:

```csharp
using HomeCoffer.App.ViewModels;
using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;

namespace HomeCoffer.App.Tests;

public sealed class StatementEditorTests : EditorFixture
{
    private readonly Card _card;
    private readonly DebtsViewModel _debts;

    public StatementEditorTests()
    {
        _card = new Card(CardId.New(), "Bonus", Try, 15, new Money(12000, Try), new BudgetMonth(2026, 6));
        Store.AddCard(_card, new Statement(_card.Id, new BudgetMonth(2026, 6), new Money(14500, Try)));
        _debts = new DebtsViewModel(Store, new FixedTime(new DateTimeOffset(2026, 6, 10, 12, 0, 0, TimeSpan.Zero)));
    }

    [Fact]
    public void The_dialog_opens_on_the_first_unpaid_month_with_its_current_statement()
    {
        _debts.Cards[0].UpdateStatementCommand.Execute(null);
        var editor = _debts.StatementEditor!;

        Assert.Equal(new BudgetMonth(2026, 6), editor.SelectedMonth.Month);
        Assert.Equal(new BudgetMonth(2026, 6), editor.MonthOptions[0].Month);
        Assert.Contains("14500", editor.AmountText.Replace(".", "", StringComparison.Ordinal).Replace(",", "", StringComparison.Ordinal), StringComparison.Ordinal);
    }

    [Fact]
    public void Paid_months_are_not_offered()
    {
        Store.AddEntry(_card.Id, new BudgetMonth(2026, 6), new Money(14500, Try), new DateOnly(2026, 6, 9));

        _debts.UpdateStatement(_card.Id);

        Assert.Equal(new BudgetMonth(2026, 7), _debts.StatementEditor!.SelectedMonth.Month);
        Assert.DoesNotContain(_debts.StatementEditor.MonthOptions, o => o.Month == new BudgetMonth(2026, 6));
    }

    [Fact]
    public void Saving_writes_the_statement_and_refreshes_the_box()
    {
        _debts.UpdateStatement(_card.Id);
        var editor = _debts.StatementEditor!;
        editor.SelectedMonth = editor.MonthOptions.Single(o => o.Month == new BudgetMonth(2026, 7));
        editor.AmountText = "9000";
        editor.MinimumText = "900";

        editor.SaveCommand.Execute(null);

        Assert.Null(_debts.StatementEditor);
        Assert.Equal(new Statement(_card.Id, new BudgetMonth(2026, 7), new Money(9000, Try), new Money(900, Try)),
            Store.StatementOf(_card.Id, new BudgetMonth(2026, 7)));
    }

    [Fact]
    public void A_minimum_above_the_statement_blocks_saving()
    {
        _debts.UpdateStatement(_card.Id);
        var editor = _debts.StatementEditor!;
        editor.AmountText = "100";
        editor.MinimumText = "200";

        Assert.NotNull(editor.MinimumError);
        Assert.False(editor.CanSave);
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
```

- [ ] **Step 3: Run to verify they fail**

Run: `dotnet test --project tests/HomeCoffer.App.Tests --filter-class "HomeCoffer.App.Tests.StatementEditorTests"`
Expected: build fails.

- [ ] **Step 4: Implement**

`src/HomeCoffer.App/ViewModels/StatementEditorViewModel.cs`:

```csharp
using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Data;
using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;

namespace HomeCoffer.App.ViewModels;

public sealed record StatementMonthOption(BudgetMonth Month, string Label)
{
    public override string ToString() => Label;
}

/// <summary>Enter or replace a card's statement for one unpaid month (preselected: the next statement to pay).</summary>
public sealed partial class StatementEditorViewModel : ObservableObject
{
    private readonly BudgetStore _store;
    private readonly DebtsViewModel _screen;
    private readonly Card _card;
    private bool _ready;

    public StatementEditorViewModel(BudgetStore store, DebtsViewModel screen, CardId cardId)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _screen = screen ?? throw new ArgumentNullException(nameof(screen));
        _card = store.LoadCard(cardId);
        Title = DisplayText.Format(Strings.StatementEditor_Title, _card.Name);
        bool Paid(BudgetMonth m) => store.RecordOf(_card.Id, m) is not null;
        MonthOptions = CardPlan.StatementMonths(_card, screen.CurrentMonth, Paid)
            .Select(m => new StatementMonthOption(m, DisplayText.MonthLong(m)))
            .ToArray();
        var suggested = CardPlan.SuggestedStatementMonth(_card, screen.CurrentMonth, Paid);
        _ready = true;
        SelectedMonth = MonthOptions.FirstOrDefault(o => o.Month == suggested) ?? MonthOptions[0];
    }

    public string Title { get; }

    public IReadOnlyList<StatementMonthOption> MonthOptions { get; }

    [ObservableProperty]
    public partial StatementMonthOption SelectedMonth { get; set; } = null!; // set in the constructor

    [ObservableProperty]
    public partial string AmountText { get; set; } = "";

    [ObservableProperty]
    public partial string MinimumText { get; set; } = "";

    [ObservableProperty]
    public partial string? AmountError { get; private set; }

    [ObservableProperty]
    public partial string? MinimumError { get; private set; }

    [ObservableProperty]
    public partial string? SaveError { get; private set; }

    [ObservableProperty]
    public partial bool CanSave { get; private set; }

    /// <summary>Choosing a month fills in its statement, if one was entered.</summary>
    partial void OnSelectedMonthChanged(StatementMonthOption value)
    {
        var existing = value is null ? null : _store.StatementOf(_card.Id, value.Month);
        AmountText = existing?.Amount.Amount.ToString(CultureInfo.CurrentCulture) ?? "";
        MinimumText = existing?.Minimum?.Amount.ToString(CultureInfo.CurrentCulture) ?? "";
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (_ready && e.PropertyName is nameof(AmountText) or nameof(MinimumText) or nameof(SelectedMonth))
        {
            Validate(out _, out _);
        }
    }

    [RelayCommand]
    private void Save()
    {
        if (!Validate(out var amount, out var minimum))
        {
            return;
        }

        try
        {
            _store.SetStatement(new Statement(_card.Id, SelectedMonth.Month, new Money(amount!.Value, _card.Currency),
                minimum is { } min ? new Money(min, _card.Currency) : null));
            _screen.StatementSaved();
        }
        catch (InvalidOperationException)
        {
            SaveError = Strings.Editor_SaveFailed;
        }
    }

    [RelayCommand]
    private void Cancel() => _screen.CloseStatementEditor();

    private bool Validate(out decimal? amount, out decimal? minimum)
    {
        SaveError = null;
        amount = InputNumber.Decimal(AmountText, out var amountBad);
        minimum = InputNumber.Decimal(MinimumText, out var minimumBad);
        var errors = CardDraft.ValidateStatement(amount, minimum);
        AmountError = amountBad ? Strings.CardEditor_NotANumber
            : string.IsNullOrEmpty(AmountText) ? null // no "required" nag before typing
            : errors.Any(e => e.Field == CardField.Statement) ? Strings.CardEditor_Positive : null;
        MinimumError = minimumBad ? Strings.CardEditor_NotANumber
            : errors.FirstOrDefault(e => e.Field == CardField.Minimum) is { Field: CardField.Minimum } error
                ? error.Problem == CardProblem.AboveStatement ? Strings.CardEditor_MinimumAbove : Strings.CardEditor_Positive
                : null;
        CanSave = !amountBad && !minimumBad && errors.Count == 0;
        return CanSave;
    }
}
```

`DebtsViewModel.cs` additions:

```csharp
    [ObservableProperty]
    public partial StatementEditorViewModel? StatementEditor { get; set; }

    public bool IsDialogOpen => Editor is not null || StatementEditor is not null;

    partial void OnStatementEditorChanged(StatementEditorViewModel? value) => OnPropertyChanged(nameof(IsDialogOpen));

    internal void UpdateStatement(CardId card) => StatementEditor = new StatementEditorViewModel(_store, this, card);

    internal void CloseStatementEditor() => StatementEditor = null;

    internal void StatementSaved()
    {
        StatementEditor = null;
        Refresh();
    }
```

(replace the Task 8 `IsDialogOpen` with the one above).

`CardBoxViewModel.cs` — in the constructor:

```csharp
        UpdateStatementCommand = new RelayCommand(() => screen.UpdateStatement(card.Id));
        UpdateStatementLabel = DisplayText.Format(Strings.Card_UpdateStatementLabel, card.Name);
```

and properties `public IRelayCommand UpdateStatementCommand { get; }`, `public string UpdateStatementLabel { get; }`.

`DebtsView.axaml` — in the card box `Actions` panel, before the Edit button:

```xml
                        <Button Content="{x:Static res:Strings.Card_UpdateStatement}" Command="{Binding UpdateStatementCommand}"
                                AutomationProperties.Name="{Binding UpdateStatementLabel}" Background="#1E3A5F" Foreground="White" />
```

After the card dialog `ContentControl`, add the statement dialog:

```xml
    <ContentControl Content="{Binding StatementEditor}">
      <ContentControl.ContentTemplate>
        <DataTemplate x:DataType="vm:StatementEditorViewModel">
          <Border Background="#73111827">
            <Border Background="White" CornerRadius="14" MaxWidth="480" Margin="16" Padding="20" VerticalAlignment="Center"
                    BoxShadow="0 20 50 0 #40000000">
              <StackPanel Spacing="14">
                <Grid ColumnDefinitions="*,Auto">
                  <TextBlock Text="{Binding Title}" FontSize="18" FontWeight="Bold" Foreground="#111827" TextWrapping="Wrap" />
                  <Button Grid.Column="1" Content="✕" Width="44" Height="44" Background="Transparent" Command="{Binding CancelCommand}"
                          AutomationProperties.Name="{x:Static res:Strings.Modal_Close}" HotKey="Escape" />
                </Grid>
                <StackPanel Spacing="4">
                  <TextBlock Classes="fieldLabel" Text="{x:Static res:Strings.StatementEditor_Month}" />
                  <ComboBox ItemsSource="{Binding MonthOptions}" SelectedItem="{Binding SelectedMonth}" HorizontalAlignment="Stretch"
                            AutomationProperties.Name="{x:Static res:Strings.StatementEditor_Month}" />
                </StackPanel>
                <StackPanel Spacing="4">
                  <TextBlock Classes="fieldLabel" Text="{x:Static res:Strings.StatementEditor_Amount}" />
                  <TextBox Text="{Binding AmountText}" AutomationProperties.Name="{x:Static res:Strings.StatementEditor_Amount}"
                           AttachedToVisualTree="OnFirstFieldAttached" />
                  <TextBlock Classes="fieldError" Text="{Binding AmountError}" IsVisible="{Binding AmountError, Converter={x:Static ObjectConverters.IsNotNull}}" />
                </StackPanel>
                <StackPanel Spacing="4">
                  <TextBlock Classes="fieldLabel" Text="{x:Static res:Strings.CardEditor_Minimum}" />
                  <TextBox Text="{Binding MinimumText}" AutomationProperties.Name="{x:Static res:Strings.CardEditor_Minimum}" />
                  <TextBlock Classes="fieldError" Text="{Binding MinimumError}" IsVisible="{Binding MinimumError, Converter={x:Static ObjectConverters.IsNotNull}}" />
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
      </ContentControl.ContentTemplate>
    </ContentControl>
```

- [ ] **Step 5: Run all tests and build**

Run: `dotnet build HomeCoffer.slnx && dotnet test --solution HomeCoffer.slnx`
Expected: 0 warnings; all pass.

- [ ] **Step 6: Commit**

```bash
git add src/HomeCoffer.App tests/HomeCoffer.App.Tests
git commit -m "Enter card statements from the Debts screen

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Task 10: Screen switcher and demo card

**Files:**
- Create: `src/HomeCoffer.App/ViewModels/ShellViewModel.cs`
- Modify: `src/HomeCoffer.App/Views/MainWindow.axaml`, `MainWindow.axaml.cs`, `src/HomeCoffer.App/Demo/DemoData.cs`
- Modify: `Strings.resx`, `Strings.tr.resx`
- Test: `tests/HomeCoffer.App.Tests/ShellTests.cs`

**Interfaces:**
- Consumes: `PaymentTrackingViewModel(store, time, showDebts)`, `DebtsViewModel`.
- Produces: `ShellViewModel(BudgetStore, TimeProvider)` with `PaymentTracking`, `Debts`, `Current` (object),
  `IsPaymentTrackingSelected`, `IsDebtsSelected`, `ShowPaymentTrackingCommand`, `ShowDebtsCommand`.

- [ ] **Step 1: Add strings**

`Strings.resx`:

```xml
  <data name="Nav_Screens" xml:space="preserve"><value>Screens</value></data>
  <data name="Nav_PaymentTracking" xml:space="preserve"><value>Payment tracking</value></data>
  <data name="Nav_Debts" xml:space="preserve"><value>Debts</value></data>
```

`Strings.tr.resx`:

```xml
  <data name="Nav_Screens" xml:space="preserve"><value>Ekranlar</value></data>
  <data name="Nav_PaymentTracking" xml:space="preserve"><value>Ödeme Takip</value></data>
  <data name="Nav_Debts" xml:space="preserve"><value>Borçlar</value></data>
```

(The demo card's name comes from `DemoData`'s own `N(english, turkish)` helper, like the demo items.)

- [ ] **Step 2: Write failing tests**

`tests/HomeCoffer.App.Tests/ShellTests.cs`:

```csharp
using HomeCoffer.App.Demo;
using HomeCoffer.App.ViewModels;
using HomeCoffer.Data;
using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;

namespace HomeCoffer.App.Tests;

public sealed class ShellTests : EditorFixture
{
    [Fact]
    public void The_shell_starts_on_payment_tracking_and_switches_screens()
    {
        var shell = new ShellViewModel(Store, TimeProvider.System);

        Assert.Same(shell.PaymentTracking, shell.Current);
        Assert.True(shell.IsPaymentTrackingSelected);
        shell.ShowDebtsCommand.Execute(null);
        Assert.Same(shell.Debts, shell.Current);
        Assert.True(shell.IsDebtsSelected);
    }

    [Fact]
    public void A_card_added_on_debts_appears_in_the_grid_when_switching_back()
    {
        var shell = new ShellViewModel(Store, TimeProvider.System);
        shell.ShowDebtsCommand.Execute(null);
        var card = new Card(CardId.New(), "Bonus", Try, 15, new Money(12000, Try), new BudgetMonth(2026, 1));
        Store.AddCard(card, new Statement(card.Id, new BudgetMonth(2026, 1), new Money(100, Try)));

        shell.ShowPaymentTrackingCommand.Execute(null);
        shell.PaymentTracking.SelectedYear = new BudgetYear(2026, 1);

        Assert.Contains(shell.PaymentTracking.Rows, r => r is LineRowViewModel { Label: "Bonus" });
    }

    [Fact]
    public void Opening_a_card_row_header_shows_debts()
    {
        var card = new Card(CardId.New(), "Bonus", Try, 15, new Money(12000, Try), new BudgetMonth(2026, 1));
        Store.AddCard(card, new Statement(card.Id, new BudgetMonth(2026, 1), new Money(100, Try)));
        var shell = new ShellViewModel(Store, TimeProvider.System);
        shell.PaymentTracking.SelectedYear = new BudgetYear(2026, 1);

        shell.PaymentTracking.Rows.OfType<LineRowViewModel>().Single(r => r.Label == "Bonus").EditCommand!.Execute(null);

        Assert.Same(shell.Debts, shell.Current);
    }

    [Fact]
    public void Switching_is_ignored_while_a_dialog_is_open()
    {
        var shell = new ShellViewModel(Store, TimeProvider.System);
        shell.PaymentTracking.AddItem(Domain.Tracking.ItemKind.Expense);

        shell.ShowDebtsCommand.Execute(null);

        Assert.Same(shell.PaymentTracking, shell.Current);
    }

    [Fact]
    public void Demo_data_includes_a_card_with_payments()
    {
        using var database = BudgetDatabase.OpenInMemory();
        var store = new BudgetStore(database, TimeProvider.System);

        DemoData.Seed(store, new DateOnly(2026, 6, 10));

        var card = Assert.Single(store.LoadCards());
        Assert.True(store.HasRealizedCells(card.Id));
    }
}
```

- [ ] **Step 3: Run to verify they fail**

Run: `dotnet test --project tests/HomeCoffer.App.Tests --filter-class "HomeCoffer.App.Tests.ShellTests"`
Expected: build fails (`ShellViewModel` missing).

- [ ] **Step 4: Implement**

`src/HomeCoffer.App/ViewModels/ShellViewModel.cs`:

```csharp
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.Data;

namespace HomeCoffer.App.ViewModels;

/// <summary>The main window: a top screen switcher (Payment tracking · Debts) and the current screen.</summary>
public sealed partial class ShellViewModel : ObservableObject
{
    public ShellViewModel(BudgetStore store, TimeProvider time)
    {
        PaymentTracking = new PaymentTrackingViewModel(store, time, () => Show(Debts!));
        Debts = new DebtsViewModel(store, time);
        Current = PaymentTracking;
    }

    public PaymentTrackingViewModel PaymentTracking { get; }

    public DebtsViewModel Debts { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPaymentTrackingSelected), nameof(IsDebtsSelected))]
    public partial ObservableObject Current { get; private set; }

    public bool IsPaymentTrackingSelected => Current == PaymentTracking;

    public bool IsDebtsSelected => Current == Debts;

    private bool IsDialogOpen => PaymentTracking.IsDialogOpen || Debts.IsDialogOpen;

    [RelayCommand]
    private void ShowPaymentTracking()
    {
        if (IsDialogOpen)
        {
            return;
        }

        PaymentTracking.Rebuild(); // cards or statements may have changed on Debts
        Current = PaymentTracking;
    }

    [RelayCommand]
    private void ShowDebts()
    {
        if (IsDialogOpen)
        {
            return;
        }

        Show(Debts);
    }

    private void Show(DebtsViewModel debts)
    {
        debts.Refresh(); // payments may have changed on payment tracking
        Current = debts;
    }
}
```

(`PaymentTrackingViewModel.ShowDebts()` clears `Details` before invoking the callback, so the dialog check does not
block the "Open on the Debts screen" link.)

`MainWindow.axaml`:

```xml
<Window xmlns="https://github.com/avaloniaui"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        xmlns:res="using:HomeCoffer.App.Resources"
        xmlns:vm="using:HomeCoffer.App.ViewModels"
        xmlns:views="using:HomeCoffer.App.Views"
        x:Class="HomeCoffer.App.Views.MainWindow"
        x:DataType="vm:ShellViewModel"
        Title="{x:Static res:Strings.AppTitle}"
        Background="#F4F5F7"
        Width="1600" Height="900" WindowStartupLocation="CenterScreen">
  <Window.KeyBindings>
    <KeyBinding Gesture="Ctrl+D1" Command="{Binding ShowPaymentTrackingCommand}" />
    <KeyBinding Gesture="Ctrl+D2" Command="{Binding ShowDebtsCommand}" />
  </Window.KeyBindings>
  <Window.Styles>
    <Style Selector="Button.screen">
      <Setter Property="Background" Value="Transparent" />
      <Setter Property="Foreground" Value="#374151" />
      <Setter Property="FontWeight" Value="SemiBold" />
      <Setter Property="FontSize" Value="13" />
      <Setter Property="Padding" Value="14,6" />
      <Setter Property="CornerRadius" Value="8" />
    </Style>
    <Style Selector="Button.screen.selected">
      <Setter Property="Background" Value="#1E3A5F" />
      <Setter Property="Foreground" Value="White" />
    </Style>
  </Window.Styles>
  <DockPanel>
    <Border DockPanel.Dock="Top" Margin="24,16,24,0" Padding="4" Background="#E5E9F0" CornerRadius="10" HorizontalAlignment="Left">
      <StackPanel Orientation="Horizontal" Spacing="4" AutomationProperties.Name="{x:Static res:Strings.Nav_Screens}">
        <Button Classes="screen" Classes.selected="{Binding IsPaymentTrackingSelected}" Content="{x:Static res:Strings.Nav_PaymentTracking}"
                Command="{Binding ShowPaymentTrackingCommand}" ToolTip.Tip="Ctrl+1" />
        <Button Classes="screen" Classes.selected="{Binding IsDebtsSelected}" Content="{x:Static res:Strings.Nav_Debts}"
                Command="{Binding ShowDebtsCommand}" ToolTip.Tip="Ctrl+2" />
      </StackPanel>
    </Border>
    <ContentControl Content="{Binding Current}">
      <ContentControl.DataTemplates>
        <DataTemplate DataType="vm:PaymentTrackingViewModel">
          <views:PaymentTrackingView />
        </DataTemplate>
        <DataTemplate DataType="vm:DebtsViewModel">
          <views:DebtsView />
        </DataTemplate>
      </ContentControl.DataTemplates>
    </ContentControl>
  </DockPanel>
</Window>
```

`MainWindow.axaml.cs` — replace the last line of the constructor:

```csharp
        DataContext = new ShellViewModel(store, time);
```

(`PaymentTracking.DataContext = …` goes away; the views get their view model as `DataContext` from the templates.)
Note: the selected screen button keeps its colours on pointer-over only if the Fluent theme's
`/template/ ContentPresenter` setters do not override them. Check it running the app; if they do, add
`Button.screen.selected:pointerover /template/ ContentPresenter#PART_ContentPresenter` with the same background and
foreground, as the grid cell styles do.

`DemoData.cs` — add `using HomeCoffer.Domain.Cards;` and at the end of `Seed`:

```csharp
        // A card paid in full every month except last month, partly: this month's plan shows the carry-over.
        var card = new Card(CardId.New(), N("Credit card", "Kredi kartı"), lira, DueDay: 15, TL(12000), StartMonth: first)
        {
            CreditLimit = TL(100000), FutureInstallments = TL(20000), InterestRate = 4.25m, InterestPeriod = InterestPeriod.Monthly,
        };
        store.AddCard(card, new Statement(card.Id, first, TL(11800)));
        for (var month = first; month < current; month = month.Next())
        {
            var amount = month == current.Previous() ? TL(5000) : month == first ? TL(11800) : TL(12000);
            store.AddEntry(card.Id, month, amount, card.DueDateIn(month, calendar));
        }
```

- [ ] **Step 5: Run all tests and build**

Run: `dotnet build HomeCoffer.slnx && dotnet test --solution HomeCoffer.slnx`
Expected: 0 warnings; all pass.

Do not start the desktop app here: it opens the user's real database (fixed path) and migrates it. Running the app
is part of the user's manual checklist in Task 11.

- [ ] **Step 6: Commit**

```bash
git add src/HomeCoffer.App tests/HomeCoffer.App.Tests
git commit -m "Switch between payment tracking and debts, with a demo card

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Task 11: Spec touch-ups and verification

**Files:**
- Modify: `docs/superpowers/specs/2026-12-03-credit-cards-design.md`

- [ ] **Step 1: Update the spec for the agreed deviations**

In the spec's Architecture section:
- Replace the `CellEvaluator` bullet with: "`CardEvaluator` evaluates card cells with the same status rules as items
  (it repeats the two-line overdue rule rather than splitting `CellEvaluator`). `CardCell` is its own record."
- Replace the `PaymentGrid.Build` bullet with: "`CardRows.Build` builds the CARD PAYMENTS rows next to the unchanged
  `PaymentGrid`; the grid's records are loaded from the month before the year so January sees December's carry-over."
- In App: "actions Update statement · Edit on the card box; Close card / Delete in the card dialog."
- Demo: "`DemoData` seeds one card ("Credit card" / "Kredi kartı") only into an empty database."

- [ ] **Step 2: Full verification**

Run: `dotnet build HomeCoffer.slnx -c Release && dotnet test --solution HomeCoffer.slnx -c Release --no-build`
Expected: 0 warnings, 0 failures. Record the test count for the PR description.

- [ ] **Step 3: Manual checklist (for the user; put it in the PR description)**

- First start on an existing (version 1) database: the app opens, all past realizations are still there.
- Debts: "+ Add card" → dialog; Esc closes; Enter saves; "4,25" accepted as interest in Turkish; errors under fields.
- New card due later this month starts this month; due earlier this month starts next month.
- Card box: current statement, minimum, due date, limit usage %, interest text.
- Update statement: opens on the first unpaid month; paid months are not listed; choosing a month fills its statement.
- Payment tracking: CARD PAYMENTS after EXPENSES with "not included in the totals"; totals unchanged by paying a card.
- Partial payment: amber icon; below minimum: red icon and red warning in the dialog; next month shows the carry-over note.
- Card row header and "Open on the Debts screen" switch to Debts; Ctrl+1 / Ctrl+2 switch screens; switching is
  blocked while a dialog is open.
- Close a paid card: it leaves the Debts list; its past payments stay in the grid.

- [ ] **Step 4: Commit**

```bash
git add docs/superpowers/specs/2026-12-03-credit-cards-design.md
git commit -m "Align the credit cards design with the implementation plan

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```
