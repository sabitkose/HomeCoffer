# Personal Debts and Receivables Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Track personal debts and receivables: define them on the Debts screen, pay or collect from there or from a new ASSET, DEBT AND RECEIVABLE MOVEMENTS section of the payment tracking grid, with an optional monthly plan that never exceeds what is left.

**Architecture:** A personal debt is its own entity (`HomeCoffer.Domain.Debts`) whose id converts to `LineId`, so its payments are ordinary cell records (entries, frozen plan, undo) — the pattern credit cards already use. What is left and the monthly plan are computed (`DebtPlan`), never stored. Schema version 3 only adds two tables. The App adds two sections and three dialogs to the Debts screen and one grid section with its cell dialog.

**Tech Stack:** .NET 10, C# (field-backed `init` accessors), Avalonia 11 with compiled bindings, CommunityToolkit.Mvvm 8.4 (partial `[ObservableProperty]` properties, `[RelayCommand]`), Microsoft.Data.Sqlite with hand-written SQL, xunit v3 on Microsoft.Testing.Platform.

**Spec:** `docs/superpowers/specs/2026-12-03-personal-debts-design.md`

## Global Constraints

- Everything in the repository is in English (code, comments, commit messages, docs). Turkish appears only as values in `Strings.tr.resx` and in `DemoData`'s `N("…", "…")` Turkish arguments.
- Amounts are `decimal` in `Money`; never `double`. Amounts are stored as invariant-culture text (`Codec.Amount`).
- `TreatWarningsAsErrors` is on (analyzers and compiled XAML bindings): fix every warning properly, never suppress.
- Never edit a released migration script (1 or 2); add script 3.
- Every store write is one transaction with exactly one `change_log` row, through the existing `Write(kind, payload, apply)`.
- Change-log kinds: `DebtAdded`, `DebtChanged`, `DebtDeleted`, `DebtIncreaseAdded`, `DebtIncreaseDeleted`. Entry and undo payloads use the key `debtId` for personal-debt lines (`itemId` / `cardId` unchanged).
- Every new UI string goes into both `src/HomeCoffer.App/Resources/Strings.resx` and `Strings.tr.resx` (append before `</root>`).
- Typed numbers go through `InputNumber.ParseDecimal` / `ParseInt`, and invalid-number messages through `InputNumber.ErrorFor(text, fallback)`.
- No real person, bank or brand names; demo names are generic ("Brother" / "Kardeşim", "Friend" / "Arkadaşım").
- Never run the desktop app and never open, copy or migrate the user's real database (`~/.local/share/HomeCoffer/homecoffer.db`). Tests use in-memory or temp-folder databases only.
- Commits use the repository's configured identity (do not change git config) and end with the attribution line from your session's reminder (default: `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`).
- Run one test project with `dotnet test --project tests/<Project>`; run everything with `dotnet build HomeCoffer.slnx && dotnet test --solution HomeCoffer.slnx`.

## Agreed deviations from the spec (Task 11 writes them into the spec)

- In Turkish the increase actions are "Borcu artır" / "Alacağı artır" and the add buttons "+ Kişisel borç ekle" / "+ Alacak ekle", so increasing a debt cannot be confused with adding a new one. English stays "Add to debt" / "Add to receivable" and "+ Add debt" / "+ Add receivable".
- A blank "remaining at start" in the dialog means the whole total.
- Changing the monthly amount or the payment day of an existing record restarts its plan from the next payment day (start month recomputed); other edits keep the start month. `UpdateDebt` stores the start month it is given.
- `LoadDebtState(id)` / `LoadDebtStates()` (a `DebtState` with total, left, paid and records) replace a separate `LeftOf`.
- `DueDays` (Scheduling) is extracted from `Card` so cards and personal debts share one due-date rule.
- `AddEntry` refuses a non-positive amount on a personal-debt line (`ArgumentException`); a refund is entered by undoing the payment.
- The grid row subtitle shows what is left; the Pay / Collect dialog shows which month the payment is recorded in.

## File Structure

| File | Responsibility |
|---|---|
| `src/HomeCoffer.Domain/Scheduling/DueDays.cs` (new) | Due date of a day-of-month in a budget month; first month on or after today |
| `src/HomeCoffer.Domain/Cards/Card.cs` (modify) | Use `DueDays` |
| `src/HomeCoffer.Domain/Debts/PersonalDebt.cs` (new) | `PersonalDebtId`, `DebtDirection`, `PersonalDebt`, `DebtIncrease` |
| `src/HomeCoffer.Domain/Debts/DebtPlan.cs` (new) | Left, total, monthly plan allocation, due dates, next planned month |
| `src/HomeCoffer.Domain/Debts/DebtCell.cs` (new) | `DebtCell`, `DebtEvaluator` |
| `src/HomeCoffer.Domain/Debts/DebtRows.cs` (new) | `DebtRow`, `DebtSections`, `DebtRows.Build` |
| `src/HomeCoffer.Domain/Debts/DebtDraft.cs` (new) | Dialog values and validation |
| `src/HomeCoffer.Data/Migrations.cs` (modify) | Script 3 |
| `src/HomeCoffer.Data/BudgetStore.cs` (modify) | `IsEmpty` counts personal debts |
| `src/HomeCoffer.Data/BudgetStore.Debts.cs` (new) | Debt and increase reads/writes |
| `src/HomeCoffer.Data/BudgetStore.Records.cs` (modify) | Currency join; entries and undo on debt lines |
| `src/HomeCoffer.App/ViewModels/PaymentTrackingViewModel.cs` (modify) | Movements section, debt cell dialog and quick-realize |
| `src/HomeCoffer.App/ViewModels/LineRowViewModel.cs`, `CellViewModel.cs` (modify) | `ForDebt` |
| `src/HomeCoffer.App/ViewModels/DebtCellDetailsViewModel.cs` (new) | Debt cell dialog |
| `src/HomeCoffer.App/ViewModels/DebtsViewModel.cs` (modify) | Two sections, three dialogs |
| `src/HomeCoffer.App/ViewModels/PersonalDebtBoxViewModel.cs` (new) | One box |
| `src/HomeCoffer.App/ViewModels/PersonalDebtEditorViewModel.cs` (new) | Add/edit/delete dialog with increases |
| `src/HomeCoffer.App/ViewModels/DebtPaymentEditorViewModel.cs` (new) | Pay / Collect dialog |
| `src/HomeCoffer.App/ViewModels/DebtIncreaseEditorViewModel.cs` (new) | Add to debt / receivable dialog |
| `src/HomeCoffer.App/Views/PaymentTrackingView.axaml`, `DebtsView.axaml` (modify) | Templates |
| `src/HomeCoffer.App/Demo/DemoData.cs` (modify) | One debt, one receivable |

---

### Task 1: Due days and the personal debt model

**Files:**
- Create: `src/HomeCoffer.Domain/Scheduling/DueDays.cs`
- Modify: `src/HomeCoffer.Domain/Cards/Card.cs` (the bottom: `DueDateIn`, `StartMonthFor`, private `DueDate`)
- Create: `src/HomeCoffer.Domain/Debts/PersonalDebt.cs`
- Test: `tests/HomeCoffer.Domain.Tests/Scheduling/DueDaysTests.cs`, `tests/HomeCoffer.Domain.Tests/Debts/PersonalDebtTests.cs`, `tests/HomeCoffer.Domain.Tests/Debts/DebtFixture.cs`

**Interfaces:**
- Consumes: `Schedule.MonthBased`, `PeriodCalendar`, `BudgetMonth`, `Money`, `Currency`, `LineId` (Tracking), `InterestPeriod` (Cards).
- Produces:
  - `DueDays.In(int day, BudgetMonth month, PeriodCalendar calendar) : DateOnly`
  - `DueDays.FirstMonthOnOrAfter(int day, DateOnly today, PeriodCalendar calendar) : BudgetMonth`
  - `PersonalDebtId(Guid Value)` with `New()` and an implicit conversion to `LineId`
  - `DebtDirection { Debt, Receivable }`
  - `PersonalDebt(PersonalDebtId Id, DebtDirection Direction, string Counterparty, Currency Currency, Money Total, Money StartRemaining, BudgetMonth StartMonth)` with init properties `MonthlyAmount : Money?`, `PaymentDay : int?`, `DueDate : DateOnly?`, `InterestRate : decimal?`, `InterestPeriod : InterestPeriod`, `Note : string?`, and `HasMonthlyPlan : bool`
  - `DebtIncrease(Guid Id, PersonalDebtId Debt, DateOnly Date, Money Amount)`
  - Test helper `DebtFixture.NewDebt(...)` and `DebtFixture.Paid(...)`

- [ ] **Step 1: Write the failing tests**

`tests/HomeCoffer.Domain.Tests/Scheduling/DueDaysTests.cs`:

```csharp
using HomeCoffer.Domain.Scheduling;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Scheduling;

public sealed class DueDaysTests
{
    [Fact]
    public void A_due_day_falls_on_that_day_or_the_last_day_of_a_shorter_month()
    {
        Assert.Equal(D(2026, 3, 15), DueDays.In(15, M(2026, 3), Calendar));
        Assert.Equal(D(2026, 2, 28), DueDays.In(31, M(2026, 2), Calendar));
    }

    [Fact]
    public void The_first_month_is_this_month_until_its_due_day_has_passed()
    {
        Assert.Equal(M(2026, 6), DueDays.FirstMonthOnOrAfter(15, D(2026, 6, 15), Calendar));
        Assert.Equal(M(2026, 7), DueDays.FirstMonthOnOrAfter(15, D(2026, 6, 16), Calendar));
    }
}
```

`tests/HomeCoffer.Domain.Tests/Debts/DebtFixture.cs`:

```csharp
using HomeCoffer.Domain.Debts;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Tracking;
using MoneyValue = HomeCoffer.Domain.Monetary.Money;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Debts;

/// <summary>A TRY debt to "Brother" of 12,000, started January 2026; optionally 5,000 a month on the 15th.</summary>
internal static class DebtFixture
{
    public static PersonalDebt NewDebt(decimal total = 12000, decimal? monthly = null, int? day = null, DateOnly? due = null,
        BudgetMonth? start = null, DebtDirection direction = DebtDirection.Debt) =>
        new(PersonalDebtId.New(), direction, "Brother", Try, TL(total), TL(total), start ?? M(2026, 1))
        {
            MonthlyAmount = monthly is { } amount ? TL(amount) : null,
            PaymentDay = day,
            DueDate = due,
        };

    /// <summary>A realized debt cell: paid <paramref name="paid"/> against the frozen plan <paramref name="plan"/>.</summary>
    public static CellRecord Paid(PersonalDebt debt, BudgetMonth month, MoneyValue paid, MoneyValue? plan = null) =>
        CellRecord.Start(debt.Id, debt.Currency, month, plan, new SubEntry(paid, new DateOnly(month.Year, month.Month, 1)));
}
```

`tests/HomeCoffer.Domain.Tests/Debts/PersonalDebtTests.cs`:

```csharp
using HomeCoffer.Domain.Debts;
using HomeCoffer.Domain.Tracking;
using static HomeCoffer.Domain.Tests.Debts.DebtFixture;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Debts;

public sealed class PersonalDebtTests
{
    [Fact]
    public void A_debt_id_is_a_line_id()
    {
        var id = PersonalDebtId.New();
        LineId line = id;

        Assert.Equal(id.Value, line.Value);
    }

    [Fact]
    public void A_debt_needs_a_person_and_positive_amounts_in_its_currency()
    {
        var id = PersonalDebtId.New();

        Assert.Throws<ArgumentException>(() => new PersonalDebt(id, DebtDirection.Debt, " ", Try, TL(100), TL(100), M(2026, 1)));
        Assert.Throws<ArgumentException>(() => new PersonalDebt(id, DebtDirection.Debt, "Brother", Try, TL(0), TL(0), M(2026, 1)));
        Assert.Throws<ArgumentException>(() => new PersonalDebt(id, DebtDirection.Debt, "Brother", Try, Dollars(100), Dollars(100), M(2026, 1)));
    }

    [Fact]
    public void What_is_left_at_the_start_is_positive_and_not_above_the_total()
    {
        var id = PersonalDebtId.New();

        Assert.Throws<ArgumentException>(() => new PersonalDebt(id, DebtDirection.Debt, "Brother", Try, TL(100), TL(0), M(2026, 1)));
        Assert.Throws<ArgumentException>(() => new PersonalDebt(id, DebtDirection.Debt, "Brother", Try, TL(100), TL(101), M(2026, 1)));
        Assert.Equal(TL(60), new PersonalDebt(id, DebtDirection.Debt, "Brother", Try, TL(100), TL(60), M(2026, 1)).StartRemaining);
    }

    [Fact]
    public void Optional_fields_are_checked()
    {
        var debt = NewDebt();

        Assert.Throws<ArgumentException>(() => debt with { MonthlyAmount = TL(0) });
        Assert.Throws<ArgumentException>(() => debt with { MonthlyAmount = Dollars(5) });
        Assert.Throws<ArgumentOutOfRangeException>(() => debt with { PaymentDay = 32 });
        Assert.Throws<ArgumentOutOfRangeException>(() => debt with { InterestRate = -1m });
    }

    [Fact]
    public void A_monthly_plan_needs_both_the_amount_and_the_day()
    {
        Assert.True(NewDebt(monthly: 5000, day: 15).HasMonthlyPlan);
        Assert.False(NewDebt(monthly: 5000).HasMonthlyPlan);
        Assert.False(NewDebt(day: 15).HasMonthlyPlan);
    }

    [Fact]
    public void An_increase_is_a_positive_amount()
    {
        var debt = PersonalDebtId.New();

        Assert.Throws<ArgumentException>(() => new DebtIncrease(Guid.NewGuid(), debt, D(2026, 3, 1), TL(0)));
        Assert.Equal(TL(500), new DebtIncrease(Guid.NewGuid(), debt, D(2026, 3, 1), TL(500)).Amount);
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test --project tests/HomeCoffer.Domain.Tests`
Expected: build FAILS — `DueDays`, `HomeCoffer.Domain.Debts` do not exist.

- [ ] **Step 3: Write `DueDays` and use it in `Card`**

`src/HomeCoffer.Domain/Scheduling/DueDays.cs`:

```csharp
using HomeCoffer.Domain.Periods;

namespace HomeCoffer.Domain.Scheduling;

/// <summary>
/// A day of the month (1–31) as a due date, by the item schedule rule, so items, cards and personal debts agree on due
/// dates (short months, custom month start days).
/// </summary>
public static class DueDays
{
    /// <summary>The due date of <paramref name="day"/> in <paramref name="month"/>; the last day in shorter months.</summary>
    public static DateOnly In(int day, BudgetMonth month, PeriodCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(calendar);
        return Schedule.MonthBased(Frequency.Monthly, month, day, ScheduleEnd.AfterOccurrences(1))
            .OccurrencesIn(calendar, calendar.YearOf(month))
            .Single()
            .DueDate!.Value;
    }

    /// <summary>The budget month of the first due date on or after <paramref name="today"/>.</summary>
    public static BudgetMonth FirstMonthOnOrAfter(int day, DateOnly today, PeriodCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(calendar);
        var month = calendar.MonthOf(today);
        return In(day, month, calendar) >= today ? month : month.Next();
    }
}
```

In `src/HomeCoffer.Domain/Cards/Card.cs` replace everything from `public DateOnly DueDateIn(` to the end of the class with:

```csharp
    public DateOnly DueDateIn(BudgetMonth month, PeriodCalendar calendar) => DueDays.In(DueDay, month, calendar);

    /// <summary>The budget month of the first due date on or after <paramref name="today"/>.</summary>
    public static BudgetMonth StartMonthFor(int dueDay, DateOnly today, PeriodCalendar calendar) =>
        DueDays.FirstMonthOnOrAfter(dueDay, today, calendar);
}
```

(`using HomeCoffer.Domain.Scheduling;` is already at the top of `Card.cs`.)

- [ ] **Step 4: Write the model**

`src/HomeCoffer.Domain/Debts/PersonalDebt.cs`:

```csharp
using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.Domain.Debts;

public readonly record struct PersonalDebtId(Guid Value)
{
    public static PersonalDebtId New() => new(Guid.NewGuid());

    public static implicit operator LineId(PersonalDebtId id) => new(id.Value);
}

/// <summary>Who owes: <see cref="Debt"/> — I owe the person; <see cref="Receivable"/> — the person owes me.</summary>
public enum DebtDirection
{
    Debt,
    Receivable,
}

/// <summary>
/// Money owed to or by a person outside any bank. Its payments (or collections) are cells of the ASSET, DEBT AND
/// RECEIVABLE MOVEMENTS section, never part of the totals. What is left and the monthly plan are computed
/// by DebtPlan, never stored.
/// </summary>
public sealed record PersonalDebt
{
    public PersonalDebt(PersonalDebtId Id, DebtDirection Direction, string Counterparty, Currency Currency, Money Total,
        Money StartRemaining, BudgetMonth StartMonth)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(Counterparty);
        if (Total.Currency != Currency || Total.Amount <= 0)
        {
            throw new ArgumentException($"The total must be a positive amount in {Currency}.", nameof(Total));
        }

        if (StartRemaining.Currency != Currency || StartRemaining.Amount <= 0 || StartRemaining > Total)
        {
            throw new ArgumentException($"What is left at the start must be positive, in {Currency} and not above the total.",
                nameof(StartRemaining));
        }

        this.Id = Id;
        this.Direction = Direction;
        this.Counterparty = Counterparty;
        this.Currency = Currency;
        this.Total = Total;
        this.StartRemaining = StartRemaining;
        this.StartMonth = StartMonth;
    }

    public PersonalDebtId Id { get; init; }

    public DebtDirection Direction { get; init; }

    /// <summary>The person: "to" for a debt, "from" for a receivable.</summary>
    public string Counterparty { get; init; }

    public Currency Currency { get; init; }

    /// <summary>The amount originally borrowed or lent (increases come on top).</summary>
    public Money Total { get; init; }

    /// <summary>What was left on the day the record was entered.</summary>
    public Money StartRemaining { get; init; }

    /// <summary>The first month that can have a plan; earlier months never do.</summary>
    public BudgetMonth StartMonth { get; init; }

    public Money? MonthlyAmount
    {
        get;
        init => field = value is { } amount && (amount.Currency != Currency || amount.Amount <= 0)
            ? throw new ArgumentException($"The monthly amount must be positive in {Currency}.", nameof(MonthlyAmount))
            : value;
    }

    /// <summary>Day of month (1–31) of the monthly payment; the last day in shorter months.</summary>
    public int? PaymentDay
    {
        get;
        init => field = value is < 1 or > 31 ? throw new ArgumentOutOfRangeException(nameof(PaymentDay)) : value;
    }

    /// <summary>A single repayment date (used for the plan only without a monthly plan).</summary>
    public DateOnly? DueDate { get; init; }

    /// <summary>Informational interest rate in percent; never used in a calculation.</summary>
    public decimal? InterestRate
    {
        get;
        init => field = value is < 0 ? throw new ArgumentOutOfRangeException(nameof(InterestRate)) : value;
    }

    public InterestPeriod InterestPeriod { get; init; }

    public string? Note { get; init; }

    /// <summary>Both the monthly amount and the payment day are given.</summary>
    public bool HasMonthlyPlan => MonthlyAmount is not null && PaymentDay is not null;
}

/// <summary>Borrowed or lent more: raises the total and what is left. Never a grid cell.</summary>
public sealed record DebtIncrease
{
    public DebtIncrease(Guid Id, PersonalDebtId Debt, DateOnly Date, Money Amount)
    {
        if (Amount.Amount <= 0)
        {
            throw new ArgumentException("An increase must be a positive amount.", nameof(Amount));
        }

        this.Id = Id;
        this.Debt = Debt;
        this.Date = Date;
        this.Amount = Amount;
    }

    public Guid Id { get; init; }

    public PersonalDebtId Debt { get; init; }

    public DateOnly Date { get; init; }

    public Money Amount { get; init; }
}
```

- [ ] **Step 5: Run the tests to verify they pass**

Run: `dotnet test --project tests/HomeCoffer.Domain.Tests`
Expected: PASS (all, including the existing card tests that now go through `DueDays`).

- [ ] **Step 6: Commit**

```bash
git add src/HomeCoffer.Domain tests/HomeCoffer.Domain.Tests
git commit -m "Add the personal debt model and a shared due-day rule"
```

---

### Task 2: Debt plan — what is left and the monthly plan

**Files:**
- Create: `src/HomeCoffer.Domain/Debts/DebtPlan.cs`
- Test: `tests/HomeCoffer.Domain.Tests/Debts/DebtPlanTests.cs`

**Interfaces:**
- Consumes: Task 1 (`PersonalDebt`, `DebtIncrease`, `DueDays`), `CellRecord` (`Line`, `Month`, `Actual`).
- Produces:
  - `DebtState` (record): `Debt : PersonalDebt`, `Total : Money`, `Left : Money`, `Records : IReadOnlyDictionary<BudgetMonth, CellRecord>`, `IsClosed : bool`, `Paid : Money`, `RecordOf(BudgetMonth) : CellRecord?`; factory `DebtState.Of(PersonalDebt debt, IEnumerable<DebtIncrease> increases, IEnumerable<CellRecord> records)` (records and increases of other lines are ignored).
  - `DebtMonthPlan(BudgetMonth Month, Money Amount, DateOnly DueDate)`
  - `DebtPlan.StartMonthFor(int? paymentDay, DateOnly today, PeriodCalendar calendar) : BudgetMonth`
  - `DebtPlan.DueDateIn(PersonalDebt debt, BudgetMonth month, PeriodCalendar calendar) : DateOnly?`
  - `DebtPlan.PlanOf(DebtState state, BudgetMonth month, PeriodCalendar calendar) : Money?` — the current plan of the month as if it were unrealized (what a first entry freezes); null when nothing is planned.
  - `DebtPlan.NextPlanned(DebtState state, PeriodCalendar calendar) : DebtMonthPlan?` — the earliest unrealized month with a plan.

- [ ] **Step 1: Write the failing tests**

`tests/HomeCoffer.Domain.Tests/Debts/DebtPlanTests.cs`:

```csharp
using HomeCoffer.Domain.Debts;
using HomeCoffer.Domain.Tracking;
using static HomeCoffer.Domain.Tests.Debts.DebtFixture;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Debts;

public sealed class DebtPlanTests
{
    private static DebtState State(PersonalDebt debt, IEnumerable<CellRecord>? records = null, IEnumerable<DebtIncrease>? increases = null) =>
        DebtState.Of(debt, increases ?? [], records ?? []);

    [Fact]
    public void Left_is_the_start_plus_increases_minus_every_payment()
    {
        var debt = NewDebt(total: 12000);
        var increase = new DebtIncrease(Guid.NewGuid(), debt.Id, D(2026, 2, 1), TL(3000));

        var state = State(debt, [Paid(debt, M(2026, 1), TL(4000)), Paid(debt, M(2025, 12), TL(1000))], [increase]);

        Assert.Equal(TL(15000), state.Total);
        Assert.Equal(TL(5000), state.Paid);
        Assert.Equal(TL(10000), state.Left);
        Assert.False(state.IsClosed);
    }

    [Fact]
    public void Records_and_increases_of_other_lines_are_ignored()
    {
        var debt = NewDebt();
        var other = NewDebt();

        var state = State(debt, [Paid(other, M(2026, 1), TL(4000))], [new DebtIncrease(Guid.NewGuid(), other.Id, D(2026, 1, 1), TL(1))]);

        Assert.Equal(TL(12000), state.Left);
        Assert.Empty(state.Records);
    }

    [Fact]
    public void Nothing_left_closes_the_debt()
    {
        var debt = NewDebt(total: 12000);

        Assert.True(State(debt, [Paid(debt, M(2026, 1), TL(12000))]).IsClosed);
    }

    [Fact]
    public void A_monthly_plan_never_exceeds_what_is_left()
    {
        var state = State(NewDebt(total: 12000, monthly: 5000, day: 15));

        Assert.Equal(TL(5000), DebtPlan.PlanOf(state, M(2026, 1), Calendar));
        Assert.Equal(TL(5000), DebtPlan.PlanOf(state, M(2026, 2), Calendar));
        Assert.Equal(TL(2000), DebtPlan.PlanOf(state, M(2026, 3), Calendar));
        Assert.Null(DebtPlan.PlanOf(state, M(2026, 4), Calendar));
        Assert.Null(DebtPlan.PlanOf(state, M(2025, 12), Calendar)); // before the start month
    }

    [Fact]
    public void A_partial_payment_extends_the_plan_instead_of_carrying_over()
    {
        var debt = NewDebt(total: 12000, monthly: 5000, day: 15);

        var state = State(debt, [Paid(debt, M(2026, 1), TL(3000), plan: TL(5000))]);

        Assert.Equal(TL(9000), state.Left);
        Assert.Equal(TL(5000), DebtPlan.PlanOf(state, M(2026, 2), Calendar));
        Assert.Equal(TL(4000), DebtPlan.PlanOf(state, M(2026, 3), Calendar));
        Assert.Null(DebtPlan.PlanOf(state, M(2026, 4), Calendar));
    }

    [Fact]
    public void Unpaid_earlier_months_take_their_share_first()
    {
        var debt = NewDebt(total: 12000, monthly: 5000, day: 15);

        // March was paid early (5,000); January and February are still unpaid.
        var state = State(debt, [Paid(debt, M(2026, 3), TL(5000), plan: TL(2000))]);

        Assert.Equal(TL(5000), DebtPlan.PlanOf(state, M(2026, 1), Calendar));
        Assert.Equal(TL(2000), DebtPlan.PlanOf(state, M(2026, 2), Calendar));
        Assert.Null(DebtPlan.PlanOf(state, M(2026, 4), Calendar));
    }

    [Fact]
    public void A_due_date_without_a_monthly_plan_plans_everything_left_in_its_month()
    {
        var debt = NewDebt(total: 8000, due: D(2026, 9, 20));

        var state = State(debt, [Paid(debt, M(2026, 2), TL(1000))]);

        Assert.Equal(TL(7000), DebtPlan.PlanOf(state, M(2026, 9), Calendar));
        Assert.Null(DebtPlan.PlanOf(state, M(2026, 8), Calendar));
        Assert.Equal(D(2026, 9, 20), DebtPlan.DueDateIn(debt, M(2026, 9), Calendar));
        Assert.Null(DebtPlan.DueDateIn(debt, M(2026, 8), Calendar));
    }

    [Fact]
    public void A_due_date_before_the_start_month_plans_nothing()
    {
        var state = State(NewDebt(due: D(2025, 12, 1), start: M(2026, 1)));

        Assert.Null(DebtPlan.PlanOf(state, M(2025, 12), Calendar));
        Assert.Null(DebtPlan.NextPlanned(state, Calendar));
    }

    [Fact]
    public void Without_a_plan_or_a_due_date_nothing_is_planned()
    {
        var state = State(NewDebt());

        Assert.Null(DebtPlan.PlanOf(state, M(2026, 1), Calendar));
        Assert.Null(DebtPlan.NextPlanned(state, Calendar));
    }

    [Fact]
    public void A_closed_debt_plans_nothing()
    {
        var debt = NewDebt(total: 12000, monthly: 5000, day: 15);

        var state = State(debt, [Paid(debt, M(2026, 1), TL(12000), plan: TL(5000))]);

        Assert.Null(DebtPlan.PlanOf(state, M(2026, 2), Calendar));
        Assert.Null(DebtPlan.NextPlanned(state, Calendar));
    }

    [Fact]
    public void The_next_planned_month_is_the_earliest_unpaid_month_with_a_plan()
    {
        var debt = NewDebt(total: 12000, monthly: 5000, day: 31);

        var next = DebtPlan.NextPlanned(State(debt, [Paid(debt, M(2026, 1), TL(5000), plan: TL(5000))]), Calendar);

        Assert.Equal(new DebtMonthPlan(M(2026, 2), TL(5000), D(2026, 2, 28)), next);
    }

    [Fact]
    public void The_start_month_is_the_month_of_the_first_payment_day_from_today()
    {
        Assert.Equal(M(2026, 7), DebtPlan.StartMonthFor(5, D(2026, 6, 10), Calendar));
        Assert.Equal(M(2026, 6), DebtPlan.StartMonthFor(15, D(2026, 6, 10), Calendar));
        Assert.Equal(M(2026, 6), DebtPlan.StartMonthFor(null, D(2026, 6, 10), Calendar));
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test --project tests/HomeCoffer.Domain.Tests`
Expected: build FAILS — `DebtState`, `DebtPlan`, `DebtMonthPlan` do not exist.

- [ ] **Step 3: Write `DebtPlan.cs`**

`src/HomeCoffer.Domain/Debts/DebtPlan.cs`:

```csharp
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Scheduling;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.Domain.Debts;

/// <summary>A personal debt with what changes it: increases and recorded payments (its realized cells).</summary>
public sealed record DebtState
{
    private DebtState(PersonalDebt debt, Money total, Money paid, IReadOnlyDictionary<BudgetMonth, CellRecord> records)
    {
        Debt = debt;
        Total = total;
        Paid = paid;
        Records = records;
    }

    public PersonalDebt Debt { get; }

    /// <summary>The original total plus every increase.</summary>
    public Money Total { get; }

    /// <summary>Every recorded payment, in any month.</summary>
    public Money Paid { get; }

    /// <summary>The realized cells of this debt by month.</summary>
    public IReadOnlyDictionary<BudgetMonth, CellRecord> Records { get; }

    /// <summary>Remaining at start plus increases minus every recorded payment. Never stored.</summary>
    public Money Left => Debt.StartRemaining + (Total - Debt.Total) - Paid;

    public bool IsClosed => Left.IsZero;

    public CellRecord? RecordOf(BudgetMonth month) => Records.GetValueOrDefault(month);

    /// <summary>Builds the state; increases and records of other lines are ignored.</summary>
    public static DebtState Of(PersonalDebt debt, IEnumerable<DebtIncrease> increases, IEnumerable<CellRecord> records)
    {
        ArgumentNullException.ThrowIfNull(debt);
        ArgumentNullException.ThrowIfNull(increases);
        ArgumentNullException.ThrowIfNull(records);
        LineId line = debt.Id;
        var own = records.Where(r => r.Line == line).ToDictionary(r => r.Month);
        var added = Money.Sum(increases.Where(i => i.Debt == debt.Id).Select(i => i.Amount), debt.Currency);
        var paid = Money.Sum(own.Values.Select(r => r.Actual), debt.Currency);
        return new DebtState(debt, debt.Total + added, paid, own);
    }
}

/// <summary>The plan of one unrealized month and its due date.</summary>
public sealed record DebtMonthPlan(BudgetMonth Month, Money Amount, DateOnly DueDate);

/// <summary>
/// The monthly plan of a personal debt. Realized months keep their frozen plan (see <see cref="CellRecord"/>); this
/// computes the plan of unrealized months from what is left:
/// <list type="bullet">
/// <item>With a monthly plan, the unrealized months from the start month, in order, each take the monthly amount or what
/// is still unassigned of what is left, whichever is smaller. Unpaid earlier (overdue) months come first; a partial
/// payment makes the plan run longer instead of carrying over.</item>
/// <item>Otherwise, with a due date, the month of the due date plans all that is left.</item>
/// <item>Otherwise nothing is planned.</item>
/// </list>
/// </summary>
public static class DebtPlan
{
    /// <summary>The month of the first payment day on or after today; without a payment day, this month.</summary>
    public static BudgetMonth StartMonthFor(int? paymentDay, DateOnly today, PeriodCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(calendar);
        return paymentDay is { } day ? DueDays.FirstMonthOnOrAfter(day, today, calendar) : calendar.MonthOf(today);
    }

    /// <summary>The payment day in the month (monthly plan), or the due date if it falls in the month; otherwise null.</summary>
    public static DateOnly? DueDateIn(PersonalDebt debt, BudgetMonth month, PeriodCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(debt);
        ArgumentNullException.ThrowIfNull(calendar);
        if (debt.HasMonthlyPlan)
        {
            return DueDays.In(debt.PaymentDay!.Value, month, calendar);
        }

        return debt.DueDate is { } due && calendar.MonthOf(due) == month ? due : null;
    }

    /// <summary>
    /// The current plan of <paramref name="month"/> as if it were unrealized — what a first payment freezes. Null when
    /// nothing is planned.
    /// </summary>
    public static Money? PlanOf(DebtState state, BudgetMonth month, PeriodCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(calendar);
        var debt = state.Debt;
        if (month < debt.StartMonth || state.IsClosed)
        {
            return null;
        }

        if (debt.HasMonthlyPlan)
        {
            var unassigned = state.Left;
            for (var earlier = debt.StartMonth; earlier < month && !unassigned.IsZero; earlier = earlier.Next())
            {
                if (state.RecordOf(earlier) is null)
                {
                    unassigned -= Smaller(debt.MonthlyAmount!.Value, unassigned);
                }
            }

            return unassigned.IsZero ? null : Smaller(debt.MonthlyAmount!.Value, unassigned);
        }

        return debt.DueDate is { } due && calendar.MonthOf(due) == month ? state.Left : null;
    }

    /// <summary>The earliest unrealized month with a plan, or null when nothing is planned.</summary>
    public static DebtMonthPlan? NextPlanned(DebtState state, PeriodCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(calendar);
        var debt = state.Debt;
        if (state.IsClosed)
        {
            return null;
        }

        BudgetMonth month;
        if (debt.HasMonthlyPlan)
        {
            // Realized months are finite, so an unrealized month comes after at most that many.
            month = debt.StartMonth;
            while (state.RecordOf(month) is not null)
            {
                month = month.Next();
            }
        }
        else if (debt.DueDate is { } due && calendar.MonthOf(due) >= debt.StartMonth && state.RecordOf(calendar.MonthOf(due)) is null)
        {
            month = calendar.MonthOf(due);
        }
        else
        {
            return null;
        }

        return PlanOf(state, month, calendar) is { } amount
            ? new DebtMonthPlan(month, amount, DueDateIn(debt, month, calendar)!.Value)
            : null;
    }

    private static Money Smaller(Money a, Money b) => a < b ? a : b;
}
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test --project tests/HomeCoffer.Domain.Tests`
Expected: PASS.

- [ ] **Step 5: Commit**

```bash
git add src/HomeCoffer.Domain/Debts tests/HomeCoffer.Domain.Tests/Debts
git commit -m "Compute what is left and the monthly plan of a personal debt"
```

---

### Task 3: Debt cells and the movements rows

**Files:**
- Create: `src/HomeCoffer.Domain/Debts/DebtCell.cs`, `src/HomeCoffer.Domain/Debts/DebtRows.cs`
- Test: `tests/HomeCoffer.Domain.Tests/Debts/DebtEvaluatorTests.cs`, `tests/HomeCoffer.Domain.Tests/Debts/DebtRowsTests.cs`

**Interfaces:**
- Consumes: Task 2 (`DebtState`, `DebtPlan.PlanOf`, `DebtPlan.DueDateIn`), `CellStatus` (Tracking).
- Produces:
  - `DebtCell(PersonalDebtId Debt, CellStatus Status, Money? Planned, Money? Actual, Money Effective, bool AdverseDeviation, Money? Deviation)`
  - `DebtEvaluator.Evaluate(DebtState state, BudgetMonth month, DateOnly today, PeriodCalendar calendar) : DebtCell`
  - `DebtEvaluator.OverdueAmount(DebtState state, DateOnly today, PeriodCalendar calendar) : Money`
  - `DebtRow(DebtState State, IReadOnlyList<DebtCell> Cells, Money AnnualTotal)` with `Debt : PersonalDebt`
  - `DebtSections(IReadOnlyList<DebtRow> Debts, IReadOnlyList<DebtRow> Receivables)` with `IsEmpty : bool`
  - `DebtRows.Build(BudgetYear year, IReadOnlyList<DebtState> states, DateOnly today, PeriodCalendar calendar, bool showAll = false) : DebtSections`

- [ ] **Step 1: Write the failing tests**

`tests/HomeCoffer.Domain.Tests/Debts/DebtEvaluatorTests.cs`:

```csharp
using HomeCoffer.Domain.Debts;
using HomeCoffer.Domain.Tracking;
using static HomeCoffer.Domain.Tests.Debts.DebtFixture;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Debts;

/// <summary>Brother: 12,000, 5,000 a month on the 15th from January 2026.</summary>
public sealed class DebtEvaluatorTests
{
    private readonly PersonalDebt _debt = NewDebt(total: 12000, monthly: 5000, day: 15);

    private DebtCell Evaluate(int month, DateOnly today, params CellRecord[] records) =>
        DebtEvaluator.Evaluate(DebtState.Of(_debt, [], records), M(2026, month), today, Calendar);

    [Fact]
    public void A_month_is_planned_until_its_payment_day_then_overdue()
    {
        Assert.Equal(CellStatus.Planned, Evaluate(1, D(2026, 1, 15)).Status);
        Assert.Equal(CellStatus.Overdue, Evaluate(1, D(2026, 1, 16)).Status);
        Assert.Equal(TL(5000), Evaluate(1, D(2026, 1, 16)).Planned);
    }

    [Fact]
    public void A_due_date_month_is_overdue_once_the_month_has_ended()
    {
        var debt = NewDebt(total: 8000, due: D(2026, 9, 20));

        var cell = DebtEvaluator.Evaluate(DebtState.Of(debt, [], []), M(2026, 9), D(2026, 10, 1), Calendar);

        Assert.Equal(CellStatus.Overdue, cell.Status);
        Assert.Equal(TL(8000), cell.Effective);
    }

    [Fact]
    public void Paying_less_than_the_plan_is_an_adverse_deviation_but_more_is_not()
    {
        var less = Evaluate(1, D(2026, 6, 1), Paid(_debt, M(2026, 1), TL(3000), plan: TL(5000)));
        var more = Evaluate(1, D(2026, 6, 1), Paid(_debt, M(2026, 1), TL(6000), plan: TL(5000)));

        Assert.Equal(CellStatus.Realized, less.Status);
        Assert.True(less.AdverseDeviation);
        Assert.Equal(TL(-2000), less.Deviation);
        Assert.Equal(TL(3000), less.Effective);
        Assert.False(more.AdverseDeviation);
    }

    [Fact]
    public void A_month_without_a_plan_is_empty()
    {
        var cell = Evaluate(4, D(2026, 1, 1)); // 5,000 + 5,000 + 2,000 end in March

        Assert.Equal(CellStatus.Empty, cell.Status);
        Assert.Null(cell.Planned);
        Assert.Equal(TL(0), cell.Effective);
    }

    [Fact]
    public void The_overdue_amount_sums_the_plans_of_overdue_months()
    {
        var state = DebtState.Of(_debt, [], []);

        Assert.Equal(TL(10000), DebtEvaluator.OverdueAmount(state, D(2026, 2, 20), Calendar));
        Assert.Equal(TL(0), DebtEvaluator.OverdueAmount(state, D(2026, 1, 10), Calendar));
    }
}
```

`tests/HomeCoffer.Domain.Tests/Debts/DebtRowsTests.cs`:

```csharp
using HomeCoffer.Domain.Debts;
using HomeCoffer.Domain.Periods;
using static HomeCoffer.Domain.Tests.Debts.DebtFixture;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Debts;

public sealed class DebtRowsTests
{
    private static readonly BudgetYear Year2026 = new(2026, 1);

    [Fact]
    public void Debts_and_receivables_go_to_their_own_subgroup_in_the_given_order()
    {
        var debt = NewDebt(total: 12000, monthly: 5000, day: 15);
        var receivable = NewDebt(total: 8000, due: D(2026, 9, 20), direction: DebtDirection.Receivable);

        var sections = DebtRows.Build(Year2026, [DebtState.Of(debt, [], []), DebtState.Of(receivable, [], [])], D(2026, 1, 1), Calendar);

        Assert.Equal(debt, Assert.Single(sections.Debts).Debt);
        Assert.Equal(receivable, Assert.Single(sections.Receivables).Debt);
        Assert.Equal(12, sections.Debts[0].Cells.Count);
        Assert.Equal(TL(12000), sections.Debts[0].AnnualTotal);
        Assert.False(sections.IsEmpty);
    }

    [Fact]
    public void A_record_with_nothing_in_the_year_is_hidden_unless_show_all_is_on()
    {
        var states = new[] { DebtState.Of(NewDebt(), [], []) }; // no plan, no payment

        Assert.True(DebtRows.Build(Year2026, states, D(2026, 1, 1), Calendar).IsEmpty);
        Assert.Single(DebtRows.Build(Year2026, states, D(2026, 1, 1), Calendar, showAll: true).Debts);
    }

    [Fact]
    public void Past_payments_of_a_closed_record_stay_visible()
    {
        var debt = NewDebt(total: 12000);
        var state = DebtState.Of(debt, [], [Paid(debt, M(2026, 3), TL(12000))]);

        var row = Assert.Single(DebtRows.Build(Year2026, [state], D(2026, 6, 1), Calendar).Debts);

        Assert.Equal(TL(12000), row.AnnualTotal);
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test --project tests/HomeCoffer.Domain.Tests`
Expected: build FAILS — `DebtEvaluator`, `DebtRows` do not exist.

- [ ] **Step 3: Write the evaluator**

`src/HomeCoffer.Domain/Debts/DebtCell.cs`:

```csharp
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.Domain.Debts;

/// <summary>Everything the grid and the cell dialog need to show one personal debt cell.</summary>
/// <param name="Debt">The record this cell belongs to.</param>
/// <param name="Status">Empty, planned, overdue or realized.</param>
/// <param name="Planned">The current plan, or the one frozen at realization; null when nothing is planned.</param>
/// <param name="Actual">The sum of the entries if realized; otherwise null.</param>
/// <param name="Effective">The actual amount if realized, else the plan, else zero. Never part of the totals.</param>
/// <param name="AdverseDeviation">Paid or collected less than the plan.</param>
/// <param name="Deviation">Actual minus the frozen plan if realized; otherwise null.</param>
public sealed record DebtCell(
    PersonalDebtId Debt,
    CellStatus Status,
    Money? Planned,
    Money? Actual,
    Money Effective,
    bool AdverseDeviation,
    Money? Deviation);

/// <summary>Applies the personal debt rules to one month. Status follows the card rules with the debt's due date.</summary>
public static class DebtEvaluator
{
    public static DebtCell Evaluate(DebtState state, BudgetMonth month, DateOnly today, PeriodCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(calendar);
        var debt = state.Debt;
        if (state.RecordOf(month) is { SubEntries.Count: > 0 } record)
        {
            var actual = record.Actual;
            var planned = record.PlannedAtRealization;
            return new DebtCell(debt.Id, CellStatus.Realized, planned, actual, actual,
                AdverseDeviation: planned is { } p && actual < p,
                Deviation: planned is { } basis ? actual - basis : null);
        }

        if (DebtPlan.PlanOf(state, month, calendar) is not { } plan)
        {
            return new DebtCell(debt.Id, CellStatus.Empty, null, null, Money.Zero(debt.Currency), false, null);
        }

        var overdue = today > calendar.RangeOf(month).End || DebtPlan.DueDateIn(debt, month, calendar) < today;
        return new DebtCell(debt.Id, overdue ? CellStatus.Overdue : CellStatus.Planned, plan, null, plan, false, null);
    }

    /// <summary>The plans of every overdue month added up (zero when none is overdue).</summary>
    public static Money OverdueAmount(DebtState state, DateOnly today, PeriodCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(calendar);
        var overdue = Money.Zero(state.Debt.Currency);
        for (var month = state.Debt.StartMonth; month <= calendar.MonthOf(today); month = month.Next())
        {
            if (Evaluate(state, month, today, calendar) is { Status: CellStatus.Overdue, Planned: { } planned })
            {
                overdue += planned;
            }
        }

        return overdue;
    }
}
```

- [ ] **Step 4: Write the rows**

`src/HomeCoffer.Domain/Debts/DebtRows.cs`:

```csharp
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.Domain.Debts;

public sealed record DebtRow(DebtState State, IReadOnlyList<DebtCell> Cells, Money AnnualTotal)
{
    public PersonalDebt Debt => State.Debt;
}

/// <summary>The two subgroups of the movements section: personal debt payments and receivable collections.</summary>
public sealed record DebtSections(IReadOnlyList<DebtRow> Debts, IReadOnlyList<DebtRow> Receivables)
{
    public bool IsEmpty => Debts.Count == 0 && Receivables.Count == 0;
}

/// <summary>The personal debt rows of one budget year, in the given order.</summary>
public static class DebtRows
{
    /// <param name="year">The budget year whose twelve months are built.</param>
    /// <param name="states">Every record with its increases and all its payments (any year: the plan walks from the start month).</param>
    /// <param name="today">The day used to decide planned versus overdue.</param>
    /// <param name="calendar">The period calendar of the budget.</param>
    /// <param name="showAll">Keep records with nothing in the year.</param>
    public static DebtSections Build(BudgetYear year, IReadOnlyList<DebtState> states, DateOnly today, PeriodCalendar calendar,
        bool showAll = false)
    {
        ArgumentNullException.ThrowIfNull(states);
        var debts = new List<DebtRow>();
        var receivables = new List<DebtRow>();
        foreach (var state in states)
        {
            var cells = year.Months.Select(m => DebtEvaluator.Evaluate(state, m, today, calendar)).ToArray();
            if (showAll || cells.Any(c => c.Status != CellStatus.Empty))
            {
                var row = new DebtRow(state, cells, Money.Sum(cells.Select(c => c.Effective), state.Debt.Currency));
                (state.Debt.Direction == DebtDirection.Debt ? debts : receivables).Add(row);
            }
        }

        return new DebtSections(debts, receivables);
    }
}
```

- [ ] **Step 5: Run the tests to verify they pass**

Run: `dotnet test --project tests/HomeCoffer.Domain.Tests`
Expected: PASS.

- [ ] **Step 6: Commit**

```bash
git add src/HomeCoffer.Domain/Debts tests/HomeCoffer.Domain.Tests/Debts
git commit -m "Evaluate personal debt cells and build the movements rows"
```

---

### Task 4: Debt draft — the dialog's values and validation

**Files:**
- Create: `src/HomeCoffer.Domain/Debts/DebtDraft.cs`
- Test: `tests/HomeCoffer.Domain.Tests/Debts/DebtDraftTests.cs`

**Interfaces:**
- Consumes: Task 1 (`PersonalDebt`, `PersonalDebtId`, `DebtDirection`), `InterestPeriod`.
- Produces:
  - `enum DebtField { Counterparty, Total, StartRemaining, MonthlyAmount, PaymentDay, InterestRate }`
  - `enum DebtProblem { Required, MustBePositive, Negative, OutOfRange, AboveTotal }`
  - `readonly record struct DebtDraftError(DebtField Field, DebtProblem Problem)`
  - `DebtDraft` (record, init properties): `Direction`, `Counterparty : string`, `Currency`, `Total : decimal?`, `StartRemaining : decimal?` (blank = same as the total), `MonthlyAmount : decimal?`, `PaymentDay : int?`, `DueDate : DateOnly?`, `InterestRate : decimal?`, `InterestPeriod`, `Note : string?`
  - `DebtDraft.New(DebtDirection, Currency)`, `DebtDraft.FromDebt(PersonalDebt)`, `Validate() : IReadOnlyList<DebtDraftError>`, `ToDebt(PersonalDebtId id, BudgetMonth startMonth) : PersonalDebt`, `ChangesPlanOf(PersonalDebt existing) : bool`

- [ ] **Step 1: Write the failing tests**

`tests/HomeCoffer.Domain.Tests/Debts/DebtDraftTests.cs`:

```csharp
using HomeCoffer.Domain.Debts;
using static HomeCoffer.Domain.Tests.Debts.DebtFixture;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Debts;

public sealed class DebtDraftTests
{
    private static readonly DebtDraft Valid = DebtDraft.New(DebtDirection.Debt, Try) with { Counterparty = "  Brother ", Total = 20000 };

    private static IEnumerable<DebtDraftError> ErrorsOf(DebtDraft draft) => draft.Validate();

    [Fact]
    public void A_person_and_a_total_are_enough()
    {
        Assert.Empty(Valid.Validate());
        var debt = Valid.ToDebt(PersonalDebtId.New(), M(2026, 6));
        Assert.Equal("Brother", debt.Counterparty);
        Assert.Equal(TL(20000), debt.StartRemaining); // blank start remaining = the total
        Assert.Equal(M(2026, 6), debt.StartMonth);
    }

    [Fact]
    public void Missing_or_non_positive_values_are_refused()
    {
        var blank = DebtDraft.New(DebtDirection.Debt, Try);

        Assert.Contains(new DebtDraftError(DebtField.Counterparty, DebtProblem.Required), ErrorsOf(blank));
        Assert.Contains(new DebtDraftError(DebtField.Total, DebtProblem.Required), ErrorsOf(blank));
        Assert.Contains(new DebtDraftError(DebtField.Total, DebtProblem.MustBePositive), ErrorsOf(Valid with { Total = 0 }));
        Assert.Contains(new DebtDraftError(DebtField.StartRemaining, DebtProblem.MustBePositive), ErrorsOf(Valid with { StartRemaining = 0 }));
        Assert.Contains(new DebtDraftError(DebtField.StartRemaining, DebtProblem.AboveTotal), ErrorsOf(Valid with { StartRemaining = 20001 }));
        Assert.Contains(new DebtDraftError(DebtField.InterestRate, DebtProblem.Negative), ErrorsOf(Valid with { InterestRate = -1 }));
    }

    [Fact]
    public void A_monthly_amount_and_a_payment_day_come_together()
    {
        Assert.Contains(new DebtDraftError(DebtField.PaymentDay, DebtProblem.Required), ErrorsOf(Valid with { MonthlyAmount = 5000 }));
        Assert.Contains(new DebtDraftError(DebtField.MonthlyAmount, DebtProblem.Required), ErrorsOf(Valid with { PaymentDay = 15 }));
        Assert.Contains(new DebtDraftError(DebtField.PaymentDay, DebtProblem.OutOfRange), ErrorsOf(Valid with { MonthlyAmount = 5000, PaymentDay = 32 }));
        Assert.Contains(new DebtDraftError(DebtField.MonthlyAmount, DebtProblem.MustBePositive), ErrorsOf(Valid with { MonthlyAmount = 0, PaymentDay = 15 }));
        Assert.Empty(ErrorsOf(Valid with { MonthlyAmount = 5000, PaymentDay = 15 }));
    }

    [Fact]
    public void A_draft_with_errors_cannot_become_a_debt()
    {
        Assert.Throws<InvalidOperationException>(() => (Valid with { Total = null }).ToDebt(PersonalDebtId.New(), M(2026, 6)));
    }

    [Fact]
    public void A_draft_from_a_debt_round_trips_and_knows_when_the_plan_changes()
    {
        var debt = NewDebt(monthly: 5000, day: 15) with { InterestRate = 2m, Note = "For the car" };
        var draft = DebtDraft.FromDebt(debt);

        Assert.Equal(debt, draft.ToDebt(debt.Id, debt.StartMonth));
        Assert.False(draft.ChangesPlanOf(debt));
        Assert.True((draft with { MonthlyAmount = 4000 }).ChangesPlanOf(debt));
        Assert.True((draft with { PaymentDay = 20 }).ChangesPlanOf(debt));
    }

    [Fact]
    public void A_blank_note_is_no_note()
    {
        Assert.Null((Valid with { Note = "  " }).ToDebt(PersonalDebtId.New(), M(2026, 6)).Note);
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test --project tests/HomeCoffer.Domain.Tests`
Expected: build FAILS — `DebtDraft` does not exist.

- [ ] **Step 3: Write the draft**

`src/HomeCoffer.Domain/Debts/DebtDraft.cs`:

```csharp
using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;

namespace HomeCoffer.Domain.Debts;

public enum DebtField
{
    Counterparty,
    Total,
    StartRemaining,
    MonthlyAmount,
    PaymentDay,
    InterestRate,
}

public enum DebtProblem
{
    Required,
    MustBePositive,
    Negative,
    OutOfRange,
    AboveTotal,
}

public readonly record struct DebtDraftError(DebtField Field, DebtProblem Problem);

/// <summary>The values of the debt / receivable dialog as entered. A blank "remaining at start" means the whole total.</summary>
public sealed record DebtDraft
{
    public DebtDirection Direction { get; init; }

    public string Counterparty { get; init; } = "";

    public Currency Currency { get; init; }

    public decimal? Total { get; init; }

    public decimal? StartRemaining { get; init; }

    public decimal? MonthlyAmount { get; init; }

    public int? PaymentDay { get; init; }

    public DateOnly? DueDate { get; init; }

    public decimal? InterestRate { get; init; }

    public InterestPeriod InterestPeriod { get; init; }

    public string? Note { get; init; }

    public static DebtDraft New(DebtDirection direction, Currency currency) => new() { Direction = direction, Currency = currency };

    public static DebtDraft FromDebt(PersonalDebt debt)
    {
        ArgumentNullException.ThrowIfNull(debt);
        return new DebtDraft
        {
            Direction = debt.Direction,
            Counterparty = debt.Counterparty,
            Currency = debt.Currency,
            Total = debt.Total.Amount,
            StartRemaining = debt.StartRemaining.Amount,
            MonthlyAmount = debt.MonthlyAmount?.Amount,
            PaymentDay = debt.PaymentDay,
            DueDate = debt.DueDate,
            InterestRate = debt.InterestRate,
            InterestPeriod = debt.InterestPeriod,
            Note = debt.Note,
        };
    }

    public IReadOnlyList<DebtDraftError> Validate()
    {
        var errors = new List<DebtDraftError>();
        if (string.IsNullOrWhiteSpace(Counterparty))
        {
            errors.Add(new(DebtField.Counterparty, DebtProblem.Required));
        }

        if (Total is null)
        {
            errors.Add(new(DebtField.Total, DebtProblem.Required));
        }
        else if (Total <= 0)
        {
            errors.Add(new(DebtField.Total, DebtProblem.MustBePositive));
        }

        if (StartRemaining <= 0)
        {
            errors.Add(new(DebtField.StartRemaining, DebtProblem.MustBePositive));
        }
        else if (StartRemaining > Total && Total > 0)
        {
            errors.Add(new(DebtField.StartRemaining, DebtProblem.AboveTotal));
        }

        if (MonthlyAmount <= 0)
        {
            errors.Add(new(DebtField.MonthlyAmount, DebtProblem.MustBePositive));
        }
        else if (MonthlyAmount is null && PaymentDay is not null)
        {
            errors.Add(new(DebtField.MonthlyAmount, DebtProblem.Required));
        }

        if (PaymentDay is < 1 or > 31)
        {
            errors.Add(new(DebtField.PaymentDay, DebtProblem.OutOfRange));
        }
        else if (PaymentDay is null && MonthlyAmount is not null)
        {
            errors.Add(new(DebtField.PaymentDay, DebtProblem.Required));
        }

        if (InterestRate < 0)
        {
            errors.Add(new(DebtField.InterestRate, DebtProblem.Negative));
        }

        return errors;
    }

    /// <exception cref="InvalidOperationException">The draft has errors.</exception>
    public PersonalDebt ToDebt(PersonalDebtId id, BudgetMonth startMonth)
    {
        if (Validate().Count > 0)
        {
            throw new InvalidOperationException("The debt draft has errors.");
        }

        Money M(decimal amount) => new(amount, Currency);
        return new PersonalDebt(id, Direction, Counterparty.Trim(), Currency, M(Total!.Value), M(StartRemaining ?? Total.Value), startMonth)
        {
            MonthlyAmount = MonthlyAmount is { } monthly ? M(monthly) : null,
            PaymentDay = PaymentDay,
            DueDate = DueDate,
            InterestRate = InterestRate,
            InterestPeriod = InterestPeriod,
            Note = string.IsNullOrWhiteSpace(Note) ? null : Note.Trim(),
        };
    }

    /// <summary>The monthly amount or the payment day differs: the plan starts again from the next payment day.</summary>
    public bool ChangesPlanOf(PersonalDebt existing)
    {
        ArgumentNullException.ThrowIfNull(existing);
        return MonthlyAmount != existing.MonthlyAmount?.Amount || PaymentDay != existing.PaymentDay;
    }
}
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test --project tests/HomeCoffer.Domain.Tests`
Expected: PASS.

- [ ] **Step 5: Commit**

```bash
git add src/HomeCoffer.Domain/Debts/DebtDraft.cs tests/HomeCoffer.Domain.Tests/Debts/DebtDraftTests.cs
git commit -m "Validate the personal debt dialog values"
```

---

### Task 5: Schema version 3 and storing debts and increases

**Files:**
- Modify: `src/HomeCoffer.Data/Migrations.cs` (append script 3 to `Scripts`)
- Modify: `src/HomeCoffer.Data/BudgetStore.cs:32-34` (`IsEmpty`)
- Modify: `src/HomeCoffer.Data/BudgetStore.Records.cs` (`ReadRecords` join)
- Create: `src/HomeCoffer.Data/BudgetStore.Debts.cs`
- Modify: `tests/HomeCoffer.Data.Tests/BudgetDatabaseTests.cs:25-26`, `tests/HomeCoffer.Data.Tests/MigrationTests.cs` (version 3)
- Test: `tests/HomeCoffer.Data.Tests/DebtStorageTests.cs`

**Interfaces:**
- Consumes: Tasks 1–2 (`PersonalDebt`, `DebtIncrease`, `DebtState.Of`), the existing private store helpers `Write(kind, payload, apply)`, `Add`, `Text`, `Int`, `ReadRecords(condition, bind)`, `HasRealizedCells(LineId)`, `Codec.*`, `Payload.Write`, `Payload.WriteNumberOrNull`.
- Produces (all on `BudgetStore`):
  - `IReadOnlyList<PersonalDebt> LoadDebts()` — every record (open and closed) in the order added
  - `PersonalDebt LoadDebt(PersonalDebtId id)` — `KeyNotFoundException` if missing
  - `IReadOnlyList<DebtIncrease> LoadIncreases(PersonalDebtId id)` — by date
  - `DebtState LoadDebtState(PersonalDebtId id)`; `IReadOnlyList<DebtState> LoadDebtStates()` (in `LoadDebts` order)
  - `void AddDebt(PersonalDebt debt)`; `void UpdateDebt(PersonalDebt debt)`; `void DeleteDebt(PersonalDebtId id)`
  - `void AddDebtIncrease(DebtIncrease increase)`; `void DeleteDebtIncrease(Guid increaseId)`
  - private `PersonalDebt? FindDebt(Guid id)` (Task 6 uses it)

- [ ] **Step 1: Write the failing tests**

`tests/HomeCoffer.Data.Tests/DebtStorageTests.cs`:

```csharp
using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Debts;
using static HomeCoffer.Data.Tests.StoreFixture;

namespace HomeCoffer.Data.Tests;

public sealed class DebtStorageTests : IDisposable
{
    private readonly BudgetDatabase _database = BudgetDatabase.OpenInMemory();
    private readonly BudgetStore _store;
    private readonly PersonalDebt _debt = new(PersonalDebtId.New(), DebtDirection.Debt, "Brother", Try, TL(20000), TL(15000), M(2026, 6))
    {
        MonthlyAmount = TL(5000), PaymentDay = 15, DueDate = D(2026, 12, 31), InterestRate = 1.5m,
        InterestPeriod = InterestPeriod.Yearly, Note = "For the car",
    };

    public DebtStorageTests()
    {
        _store = NewStore(_database);
        _store.AddDebt(_debt);
    }

    public void Dispose() => _database.Dispose();

    [Fact]
    public void A_debt_round_trips_with_every_field()
    {
        Assert.Equal(_debt, Assert.Single(_store.LoadDebts()));
        Assert.Equal(_debt, _store.LoadDebt(_debt.Id));
        Assert.Equal("DebtAdded", Assert.Single(Log(_database)).Kind);
    }

    [Fact]
    public void A_store_with_only_a_debt_is_not_empty()
    {
        Assert.Empty(_store.LoadItems());
        Assert.Empty(_store.LoadCards());
        Assert.False(_store.IsEmpty);
    }

    [Fact]
    public void Debts_load_in_the_order_they_were_added()
    {
        var friend = new PersonalDebt(PersonalDebtId.New(), DebtDirection.Receivable, "Friend", Try, TL(8000), TL(8000), M(2026, 6));
        _store.AddDebt(friend);

        Assert.Equal(new[] { "Brother", "Friend" }, _store.LoadDebts().Select(d => d.Counterparty));
    }

    [Fact]
    public void A_monthly_amount_without_a_payment_day_is_refused()
    {
        var half = new PersonalDebt(PersonalDebtId.New(), DebtDirection.Debt, "Neighbour", Try, TL(100), TL(100), M(2026, 6))
        {
            MonthlyAmount = TL(10),
        };

        Assert.Throws<ArgumentException>(() => _store.AddDebt(half));
        Assert.Throws<ArgumentException>(() => _store.UpdateDebt(_debt with { PaymentDay = null }));
    }

    [Fact]
    public void An_update_replaces_the_fields_but_keeps_the_direction()
    {
        var changed = _debt with { Counterparty = "Older brother", Note = null, Direction = DebtDirection.Receivable, StartMonth = M(2026, 7) };

        _store.UpdateDebt(changed);

        Assert.Equal(changed with { Direction = DebtDirection.Debt }, _store.LoadDebt(_debt.Id));
        Assert.Equal("DebtChanged", Log(_database).Last().Kind);
    }

    [Fact]
    public void An_unchanged_update_writes_nothing()
    {
        _store.UpdateDebt(_debt);

        Assert.Single(Log(_database));
    }

    [Fact]
    public void Increases_raise_the_total_and_what_is_left()
    {
        var increase = new DebtIncrease(Guid.NewGuid(), _debt.Id, D(2026, 7, 1), TL(2500));

        _store.AddDebtIncrease(increase);

        Assert.Equal(increase, Assert.Single(_store.LoadIncreases(_debt.Id)));
        var state = _store.LoadDebtState(_debt.Id);
        Assert.Equal(TL(22500), state.Total);
        Assert.Equal(TL(17500), state.Left);
        Assert.Equal("DebtIncreaseAdded", Log(_database).Last().Kind);
    }

    [Fact]
    public void An_increase_can_be_deleted()
    {
        var increase = new DebtIncrease(Guid.NewGuid(), _debt.Id, D(2026, 7, 1), TL(2500));
        _store.AddDebtIncrease(increase);

        _store.DeleteDebtIncrease(increase.Id);

        Assert.Empty(_store.LoadIncreases(_debt.Id));
        Assert.Equal("DebtIncreaseDeleted", Log(_database).Last().Kind);
    }

    [Fact]
    public void An_increase_of_an_unknown_debt_is_refused()
    {
        Assert.Throws<KeyNotFoundException>(() =>
            _store.AddDebtIncrease(new DebtIncrease(Guid.NewGuid(), PersonalDebtId.New(), D(2026, 7, 1), TL(1))));
    }

    [Fact]
    public void Deleting_a_debt_without_payments_removes_it_and_its_increases()
    {
        _store.AddDebtIncrease(new DebtIncrease(Guid.NewGuid(), _debt.Id, D(2026, 7, 1), TL(2500)));

        _store.DeleteDebt(_debt.Id);

        Assert.Empty(_store.LoadDebts());
        Assert.Equal(0L, _database.Scalar("SELECT COUNT(*) FROM debt_increases;"));
        Assert.Equal("DebtDeleted", Log(_database).Last().Kind);
        Assert.True(_store.IsEmpty);
    }

    [Fact]
    public void States_come_in_the_order_of_the_debts()
    {
        var friend = new PersonalDebt(PersonalDebtId.New(), DebtDirection.Receivable, "Friend", Try, TL(8000), TL(8000), M(2026, 6));
        _store.AddDebt(friend);

        Assert.Equal(new[] { _debt.Id, friend.Id }, _store.LoadDebtStates().Select(s => s.Debt.Id));
        Assert.Equal(TL(15000), _store.LoadDebtStates()[0].Left);
    }
}
```

Append to `tests/HomeCoffer.Data.Tests/MigrationTests.cs` (inside the class, before `private static void Exec`):

```csharp
    [Fact]
    public void Version_2_cards_and_cells_survive_the_migration_to_version_3()
    {
        var card = Guid.NewGuid();
        Directory.CreateDirectory(_folder);
        using (var raw = new SqliteConnection($"Data Source={DbPath};Pooling=False"))
        {
            raw.Open();
            Exec(raw, "PRAGMA foreign_keys = ON;");
            Exec(raw, Migrations.Scripts[0]);
            Exec(raw, Migrations.Scripts[1]);
            Exec(raw, "PRAGMA user_version = 2;");
            Exec(raw, $"""
                INSERT INTO cards (id, name, currency, due_day, estimated_statement, start_month, closing_day, credit_limit,
                                   future_installments, interest_rate, interest_period, closed_month, sort_order)
                VALUES ('{card}', 'Everyday card', 'TRY', 15, '12000', '2026-01', NULL, NULL, NULL, NULL, 'Monthly', NULL, 1);
                INSERT INTO cell_records (line_id, month, planned_at_realization) VALUES ('{card}', '2026-01', '12000');
                INSERT INTO sub_entries (id, line_id, month, amount, date, seq)
                VALUES ('{Guid.NewGuid()}', '{card}', '2026-01', '12000', '2026-01-15', 1);
                """);
        }

        using var database = BudgetDatabase.OpenFile(DbPath);
        var store = NewStore(database);

        Assert.Equal(3L, database.Scalar("PRAGMA user_version;"));
        Assert.Equal("Everyday card", Assert.Single(store.LoadCards()).Name);
        Assert.Equal(TL(12000), Assert.Single(store.LoadRecords(new Domain.Periods.BudgetYear(2026, 1))).Actual);
        Assert.Empty(store.LoadDebts());
    }
```

In the same file change `Assert.Equal(2L, database.Scalar("PRAGMA user_version;"));` to `Assert.Equal(3L, …)` and the class summary to `/// <summary>Opening an older file brings it to the latest version without changing any stored cell.</summary>`.

In `tests/HomeCoffer.Data.Tests/BudgetDatabaseTests.cs` change `Assert.Equal(2, BudgetDatabase.LatestVersion);` to `3` and `Assert.Equal(2L, database.Scalar("PRAGMA user_version;"));` to `3L`.

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test --project tests/HomeCoffer.Data.Tests`
Expected: build FAILS — `AddDebt`, `LoadDebts` … do not exist.

- [ ] **Step 3: Add migration script 3**

In `src/HomeCoffer.Data/Migrations.cs`, after script 2's closing `""",` and before `];`, add:

```csharp
        """
        CREATE TABLE personal_debts (
            id TEXT PRIMARY KEY NOT NULL,
            direction TEXT NOT NULL,
            counterparty TEXT NOT NULL,
            currency TEXT NOT NULL,
            total TEXT NOT NULL,
            start_remaining TEXT NOT NULL,
            monthly_amount TEXT NULL,
            payment_day INTEGER NULL,
            due_date TEXT NULL,
            interest_rate TEXT NULL,
            interest_period TEXT NOT NULL,
            note TEXT NULL,
            start_month TEXT NOT NULL,
            sort_order INTEGER NOT NULL);

        CREATE TABLE debt_increases (
            id TEXT PRIMARY KEY NOT NULL,
            debt_id TEXT NOT NULL REFERENCES personal_debts (id) ON DELETE CASCADE,
            date TEXT NOT NULL,
            amount TEXT NOT NULL);
        CREATE INDEX debt_increases_by_debt ON debt_increases (debt_id, date);
        """,
```

- [ ] **Step 4: Count debts in `IsEmpty` and join their currency in record reads**

`src/HomeCoffer.Data/BudgetStore.cs`, `IsEmpty`:

```csharp
    public bool IsEmpty => Convert.ToInt64(
        _database.Scalar("SELECT (SELECT COUNT(*) FROM items) + (SELECT COUNT(*) FROM cards) + (SELECT COUNT(*) FROM personal_debts);"),
        CultureInfo.InvariantCulture) == 0;
```

(Update its XML summary, if any, to say "no items, cards or personal debts".)

`src/HomeCoffer.Data/BudgetStore.Records.cs`, in `ReadRecords` replace the join line with:

```sql
            JOIN (SELECT id, currency FROM items UNION ALL SELECT id, currency FROM cards
                  UNION ALL SELECT id, currency FROM personal_debts) l ON l.id = c.line_id
```

- [ ] **Step 5: Write `BudgetStore.Debts.cs`**

`src/HomeCoffer.Data/BudgetStore.Debts.cs`:

```csharp
using System.Globalization;
using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Debts;
using HomeCoffer.Domain.Monetary;
using Microsoft.Data.Sqlite;

namespace HomeCoffer.Data;

public sealed partial class BudgetStore
{
    private const string DebtColumns =
        "id, direction, counterparty, currency, total, start_remaining, monthly_amount, payment_day, due_date, interest_rate, interest_period, note, start_month";

    private const string IncreaseQuery =
        "SELECT i.id, i.debt_id, i.date, i.amount, d.currency FROM debt_increases i JOIN personal_debts d ON d.id = i.debt_id";

    /// <summary>Every personal debt and receivable, open and closed, in the order added.</summary>
    public IReadOnlyList<PersonalDebt> LoadDebts()
    {
        using var command = _database.Command($"SELECT {DebtColumns} FROM personal_debts ORDER BY sort_order;");
        return ReadDebts(command);
    }

    /// <exception cref="KeyNotFoundException">No personal debt has this id.</exception>
    public PersonalDebt LoadDebt(PersonalDebtId id) =>
        FindDebt(id.Value) ?? throw new KeyNotFoundException($"No personal debt with id {id.Value}.");

    /// <summary>The increases of one record, by date.</summary>
    public IReadOnlyList<DebtIncrease> LoadIncreases(PersonalDebtId id)
    {
        using var command = _database.Command($"{IncreaseQuery} WHERE i.debt_id = $debt ORDER BY i.date, i.rowid;");
        Add(command, "$debt", Codec.Id(id.Value));
        return ReadIncreases(command);
    }

    /// <summary>One record with its increases and all its payments.</summary>
    /// <exception cref="KeyNotFoundException">No personal debt has this id.</exception>
    public DebtState LoadDebtState(PersonalDebtId id)
    {
        var debt = LoadDebt(id);
        var records = ReadRecords("c.line_id = $line", command => Add(command, "$line", Codec.Id(id.Value)));
        return DebtState.Of(debt, LoadIncreases(id), records);
    }

    /// <summary>Every record with its increases and all its payments, in the order added.</summary>
    public IReadOnlyList<DebtState> LoadDebtStates()
    {
        var debts = LoadDebts();
        if (debts.Count == 0)
        {
            return [];
        }

        using var command = _database.Command($"{IncreaseQuery} ORDER BY i.date, i.rowid;");
        var increases = ReadIncreases(command);
        var records = ReadRecords("c.line_id IN (SELECT id FROM personal_debts)", _ => { });
        return debts.Select(d => DebtState.Of(d, increases, records)).ToArray();
    }

    /// <exception cref="ArgumentException">Only one of the monthly amount and the payment day is given.</exception>
    public void AddDebt(PersonalDebt debt)
    {
        ArgumentNullException.ThrowIfNull(debt);
        RequirePlanPair(debt);
        Write("DebtAdded", DebtPayload(debt), transaction =>
        {
            using var command = _database.Command(
                $"""
                INSERT INTO personal_debts ({DebtColumns}, sort_order)
                VALUES ($id, $direction, $counterparty, $currency, $total, $startRemaining, $monthly, $paymentDay, $dueDate, $rate,
                        $period, $note, $start, (SELECT COALESCE(MAX(sort_order), 0) + 1 FROM personal_debts));
                """, transaction);
            BindDebt(command, debt);
            command.ExecuteNonQuery();
        });
    }

    /// <summary>Replaces a record's fields (start month included); its direction stays as stored.</summary>
    /// <exception cref="KeyNotFoundException">No personal debt has this id.</exception>
    /// <exception cref="ArgumentException">Only one of the monthly amount and the payment day is given.</exception>
    /// <exception cref="InvalidOperationException">
    /// The currency changed after a payment was recorded, or what is left would go below zero.
    /// </exception>
    public void UpdateDebt(PersonalDebt debt)
    {
        ArgumentNullException.ThrowIfNull(debt);
        RequirePlanPair(debt);
        var current = LoadDebt(debt.Id);
        var updated = debt with { Direction = current.Direction };
        if (updated == current)
        {
            return;
        }

        if (updated.Currency != current.Currency)
        {
            if (HasRealizedCells(debt.Id))
            {
                throw new InvalidOperationException($"'{current.Counterparty}' has recorded payments; its currency cannot change.");
            }
        }
        else if (LeftAfter(updated).Amount < 0)
        {
            throw new InvalidOperationException($"More than that has already been paid on '{current.Counterparty}'.");
        }

        Write("DebtChanged", DebtPayload(updated), transaction =>
        {
            using var command = _database.Command(
                """
                UPDATE personal_debts
                SET counterparty = $counterparty, currency = $currency, total = $total, start_remaining = $startRemaining,
                    monthly_amount = $monthly, payment_day = $paymentDay, due_date = $dueDate, interest_rate = $rate,
                    interest_period = $period, note = $note, start_month = $start, direction = $direction
                WHERE id = $id;
                """, transaction);
            BindDebt(command, updated);
            command.ExecuteNonQuery();
        });
    }

    /// <summary>Deletes a record that has no recorded payment, with its increases.</summary>
    /// <exception cref="InvalidOperationException">The record has recorded payments.</exception>
    public void DeleteDebt(PersonalDebtId id)
    {
        var debt = LoadDebt(id);
        if (HasRealizedCells(id))
        {
            throw new InvalidOperationException($"'{debt.Counterparty}' has recorded payments; it cannot be deleted.");
        }

        var payload = Payload.Write(w => w.WriteString("debtId", Codec.Id(id.Value)));
        Write("DebtDeleted", payload, transaction =>
        {
            using var command = _database.Command("DELETE FROM personal_debts WHERE id = $id;", transaction); // increases cascade
            Add(command, "$id", Codec.Id(id.Value));
            command.ExecuteNonQuery();
        });
    }

    /// <exception cref="KeyNotFoundException">No personal debt has this id.</exception>
    /// <exception cref="ArgumentException">The amount is not in the record's currency.</exception>
    public void AddDebtIncrease(DebtIncrease increase)
    {
        ArgumentNullException.ThrowIfNull(increase);
        var debt = LoadDebt(increase.Debt);
        if (increase.Amount.Currency != debt.Currency)
        {
            throw new ArgumentException($"The increase must be in {debt.Currency}.", nameof(increase));
        }

        var payload = Payload.Write(w =>
        {
            w.WriteString("id", Codec.Id(increase.Id));
            w.WriteString("debtId", Codec.Id(increase.Debt.Value));
            w.WriteString("date", Codec.Date(increase.Date));
            w.WriteString("amount", Codec.Amount(increase.Amount.Amount));
        });
        Write("DebtIncreaseAdded", payload, transaction =>
        {
            using var command = _database.Command(
                "INSERT INTO debt_increases (id, debt_id, date, amount) VALUES ($id, $debt, $date, $amount);", transaction);
            Add(command, "$id", Codec.Id(increase.Id));
            Add(command, "$debt", Codec.Id(increase.Debt.Value));
            Add(command, "$date", Codec.Date(increase.Date));
            Add(command, "$amount", Codec.Amount(increase.Amount.Amount));
            command.ExecuteNonQuery();
        });
    }

    /// <exception cref="KeyNotFoundException">No increase has this id.</exception>
    /// <exception cref="InvalidOperationException">What is left would go below zero.</exception>
    public void DeleteDebtIncrease(Guid increaseId)
    {
        using var find = _database.Command($"{IncreaseQuery} WHERE i.id = $id;");
        Add(find, "$id", Codec.Id(increaseId));
        var increase = ReadIncreases(find).SingleOrDefault() ?? throw new KeyNotFoundException($"No increase with id {increaseId}.");
        if (LoadDebtState(increase.Debt).Left < increase.Amount)
        {
            throw new InvalidOperationException("More than that has already been paid; the increase cannot be deleted.");
        }

        var payload = Payload.Write(w =>
        {
            w.WriteString("id", Codec.Id(increase.Id));
            w.WriteString("debtId", Codec.Id(increase.Debt.Value));
        });
        Write("DebtIncreaseDeleted", payload, transaction =>
        {
            using var command = _database.Command("DELETE FROM debt_increases WHERE id = $id;", transaction);
            Add(command, "$id", Codec.Id(increaseId));
            command.ExecuteNonQuery();
        });
    }

    private PersonalDebt? FindDebt(Guid id)
    {
        using var command = _database.Command($"SELECT {DebtColumns} FROM personal_debts WHERE id = $id;");
        Add(command, "$id", Codec.Id(id));
        return ReadDebts(command).SingleOrDefault();
    }

    /// <summary>What would be left with <paramref name="updated"/>'s amounts and the stored increases and payments.</summary>
    private Money LeftAfter(PersonalDebt updated)
    {
        var stored = LoadDebtState(updated.Id);
        return DebtState.Of(updated, LoadIncreases(updated.Id), stored.Records.Values).Left;
    }

    private static void RequirePlanPair(PersonalDebt debt)
    {
        if ((debt.MonthlyAmount is null) != (debt.PaymentDay is null))
        {
            throw new ArgumentException("A monthly amount and a payment day are given together.", nameof(debt));
        }
    }

    private static void BindDebt(SqliteCommand command, PersonalDebt debt)
    {
        Add(command, "$id", Codec.Id(debt.Id.Value));
        Add(command, "$direction", debt.Direction.ToString());
        Add(command, "$counterparty", debt.Counterparty);
        Add(command, "$currency", debt.Currency.Code);
        Add(command, "$total", Codec.Amount(debt.Total.Amount));
        Add(command, "$startRemaining", Codec.Amount(debt.StartRemaining.Amount));
        Add(command, "$monthly", debt.MonthlyAmount is { } monthly ? Codec.Amount(monthly.Amount) : null);
        Add(command, "$paymentDay", debt.PaymentDay);
        Add(command, "$dueDate", debt.DueDate is { } due ? Codec.Date(due) : null);
        Add(command, "$rate", debt.InterestRate is { } rate ? Codec.Amount(rate) : null);
        Add(command, "$period", debt.InterestPeriod.ToString());
        Add(command, "$note", debt.Note);
        Add(command, "$start", Codec.Month(debt.StartMonth));
    }

    private static List<PersonalDebt> ReadDebts(SqliteCommand command)
    {
        using var reader = command.ExecuteReader();
        var debts = new List<PersonalDebt>();
        while (reader.Read())
        {
            var currency = Currency.Parse(reader.GetString(3));
            Money M(string text) => new(Codec.ParseAmount(text), currency);
            debts.Add(new PersonalDebt(new PersonalDebtId(Guid.Parse(reader.GetString(0))),
                Codec.ParseEnum<DebtDirection>(reader.GetString(1)), reader.GetString(2), currency,
                M(reader.GetString(4)), M(reader.GetString(5)), Codec.ParseMonth(reader.GetString(12)))
            {
                MonthlyAmount = Text(reader, 6) is { } monthly ? M(monthly) : null,
                PaymentDay = Int(reader, 7),
                DueDate = Text(reader, 8) is { } due ? Codec.ParseDate(due) : null,
                InterestRate = Text(reader, 9) is { } rate ? Codec.ParseAmount(rate) : null,
                InterestPeriod = Codec.ParseEnum<InterestPeriod>(reader.GetString(10)),
                Note = Text(reader, 11),
            });
        }

        return debts;
    }

    private static List<DebtIncrease> ReadIncreases(SqliteCommand command)
    {
        using var reader = command.ExecuteReader();
        var increases = new List<DebtIncrease>();
        while (reader.Read())
        {
            var currency = Currency.Parse(reader.GetString(4));
            increases.Add(new DebtIncrease(Guid.Parse(reader.GetString(0)), new PersonalDebtId(Guid.Parse(reader.GetString(1))),
                Codec.ParseDate(reader.GetString(2)), new Money(Codec.ParseAmount(reader.GetString(3)), currency)));
        }

        return increases;
    }

    private static string DebtPayload(PersonalDebt debt) => Payload.Write(w =>
    {
        w.WriteString("id", Codec.Id(debt.Id.Value));
        w.WriteString("direction", debt.Direction.ToString());
        w.WriteString("counterparty", debt.Counterparty);
        w.WriteString("currency", debt.Currency.Code);
        w.WriteString("total", Codec.Amount(debt.Total.Amount));
        w.WriteString("startRemaining", Codec.Amount(debt.StartRemaining.Amount));
        w.WriteString("monthlyAmount", debt.MonthlyAmount is { } monthly ? Codec.Amount(monthly.Amount) : null);
        Payload.WriteNumberOrNull(w, "paymentDay", debt.PaymentDay);
        w.WriteString("dueDate", debt.DueDate is { } due ? Codec.Date(due) : null);
        w.WriteString("interestRate", debt.InterestRate is { } rate ? rate.ToString(CultureInfo.InvariantCulture) : null);
        w.WriteString("interestPeriod", debt.InterestPeriod.ToString());
        w.WriteString("note", debt.Note);
        w.WriteString("startMonth", Codec.Month(debt.StartMonth));
    });
}
```

- [ ] **Step 6: Run the tests to verify they pass**

Run: `dotnet test --project tests/HomeCoffer.Data.Tests`
Expected: PASS (new tests and all existing ones, including the version-1 migration test now reaching version 3).

- [ ] **Step 7: Commit**

```bash
git add src/HomeCoffer.Data tests/HomeCoffer.Data.Tests
git commit -m "Store personal debts and their increases (schema version 3)"
```

---

### Task 6: Payments on personal debt lines

**Files:**
- Modify: `src/HomeCoffer.Data/BudgetStore.Records.cs` (`AddEntry`, `UndoRealization`, `ResolveLine`, `LineKey`)
- Test: `tests/HomeCoffer.Data.Tests/DebtPaymentStorageTests.cs`

**Interfaces:**
- Consumes: Task 2 (`DebtPlan.PlanOf`, `DebtState.Left`), Task 5 (`LoadDebtState`, `FindDebt`, `UpdateDebt`, `DeleteDebt`, `DeleteDebtIncrease`).
- Produces: `AddEntry(LineId, BudgetMonth, Money, DateOnly)` and `UndoRealization(LineId, BudgetMonth)` accept a `PersonalDebtId` (via `LineId`):
  - first payment freezes `DebtPlan.PlanOf(state, month, Calendar)`;
  - `ArgumentException` for an amount ≤ 0 or in another currency; `InvalidOperationException` for an amount above what is left; nothing is written then;
  - change-log payloads use the key `debtId`.

- [ ] **Step 1: Write the failing tests**

`tests/HomeCoffer.Data.Tests/DebtPaymentStorageTests.cs`:

```csharp
using HomeCoffer.Domain.Debts;
using static HomeCoffer.Data.Tests.StoreFixture;

namespace HomeCoffer.Data.Tests;

/// <summary>Brother: 12,000 left of 12,000, 5,000 a month on the 15th from June 2026.</summary>
public sealed class DebtPaymentStorageTests : IDisposable
{
    private readonly BudgetDatabase _database = BudgetDatabase.OpenInMemory();
    private readonly BudgetStore _store;
    private readonly PersonalDebt _debt = new(PersonalDebtId.New(), DebtDirection.Debt, "Brother", Try, TL(12000), TL(12000), M(2026, 6))
    {
        MonthlyAmount = TL(5000), PaymentDay = 15,
    };

    public DebtPaymentStorageTests()
    {
        _store = NewStore(_database);
        _store.AddDebt(_debt);
    }

    public void Dispose() => _database.Dispose();

    [Fact]
    public void The_first_payment_freezes_the_current_plan_and_lowers_what_is_left()
    {
        _store.AddEntry(_debt.Id, M(2026, 7), TL(3000), D(2026, 7, 15));

        var record = _store.RecordOf(_debt.Id, M(2026, 7))!;
        Assert.Equal(TL(5000), record.PlannedAtRealization);
        Assert.Equal(TL(9000), _store.LoadDebtState(_debt.Id).Left);
        var log = Log(_database).Last();
        Assert.Equal("SubEntryAdded", log.Kind);
        Assert.Contains("\"debtId\"", log.Payload, StringComparison.Ordinal);
    }

    [Fact]
    public void A_payment_above_what_is_left_is_refused_and_nothing_is_written()
    {
        _store.AddEntry(_debt.Id, M(2026, 6), TL(10000), D(2026, 6, 15));

        Assert.Throws<InvalidOperationException>(() => _store.AddEntry(_debt.Id, M(2026, 7), TL(2001), D(2026, 7, 15)));
        Assert.Null(_store.RecordOf(_debt.Id, M(2026, 7)));
        _store.AddEntry(_debt.Id, M(2026, 7), TL(2000), D(2026, 7, 15));
        Assert.True(_store.LoadDebtState(_debt.Id).IsClosed);
    }

    [Fact]
    public void A_payment_must_be_positive_and_in_the_debts_currency()
    {
        Assert.Throws<ArgumentException>(() => _store.AddEntry(_debt.Id, M(2026, 6), TL(0), D(2026, 6, 15)));
        Assert.Throws<ArgumentException>(() => _store.AddEntry(_debt.Id, M(2026, 6), TL(-5), D(2026, 6, 15)));
        Assert.Throws<ArgumentException>(() => _store.AddEntry(_debt.Id, M(2026, 6), Dollars(5), D(2026, 6, 15)));
        Assert.Single(Log(_database));
    }

    [Fact]
    public void Undoing_a_payment_reopens_the_debt()
    {
        _store.AddEntry(_debt.Id, M(2026, 6), TL(12000), D(2026, 6, 15));

        _store.UndoRealization(_debt.Id, M(2026, 6));

        Assert.Equal(TL(12000), _store.LoadDebtState(_debt.Id).Left);
        var log = Log(_database).Last();
        Assert.Equal("RealizationUndone", log.Kind);
        Assert.Contains("\"debtId\"", log.Payload, StringComparison.Ordinal);
    }

    [Fact]
    public void A_debt_with_payments_cannot_be_deleted_or_change_currency()
    {
        _store.AddEntry(_debt.Id, M(2026, 6), TL(5000), D(2026, 6, 15));

        Assert.Throws<InvalidOperationException>(() => _store.DeleteDebt(_debt.Id));
        var dollars = _debt with { Currency = Usd, Total = Dollars(12000), StartRemaining = Dollars(12000), MonthlyAmount = Dollars(5000) };
        Assert.Throws<InvalidOperationException>(() => _store.UpdateDebt(dollars));
    }

    [Fact]
    public void Remaining_at_start_cannot_drop_below_what_was_paid()
    {
        _store.AddEntry(_debt.Id, M(2026, 6), TL(5000), D(2026, 6, 15));

        Assert.Throws<InvalidOperationException>(() => _store.UpdateDebt(_debt with { StartRemaining = TL(4999) }));
        _store.UpdateDebt(_debt with { StartRemaining = TL(5000) });
        Assert.True(_store.LoadDebtState(_debt.Id).IsClosed);
    }

    [Fact]
    public void An_increase_cannot_be_deleted_once_it_has_been_paid_off()
    {
        var increase = new DebtIncrease(Guid.NewGuid(), _debt.Id, D(2026, 6, 1), TL(1000));
        _store.AddDebtIncrease(increase);
        _store.AddEntry(_debt.Id, M(2026, 6), TL(12500), D(2026, 6, 15)); // 500 left

        Assert.Throws<InvalidOperationException>(() => _store.DeleteDebtIncrease(increase.Id));
        Assert.Single(_store.LoadIncreases(_debt.Id));
    }

    [Fact]
    public void States_include_every_payment_of_any_year()
    {
        _store.AddEntry(_debt.Id, M(2025, 12), TL(1000), D(2025, 12, 1));
        _store.AddEntry(_debt.Id, M(2026, 6), TL(5000), D(2026, 6, 15));

        Assert.Equal(TL(6000), Assert.Single(_store.LoadDebtStates()).Paid);
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test --project tests/HomeCoffer.Data.Tests`
Expected: FAIL — `KeyNotFoundException: No item or card with id …` from `AddEntry`.

- [ ] **Step 3: Resolve debt lines**

In `src/HomeCoffer.Data/BudgetStore.Records.cs` add `using HomeCoffer.Domain.Debts;` and replace `ResolveLine` and `LineKey` with:

```csharp
    /// <summary>The item, card or personal debt a line id belongs to.</summary>
    /// <exception cref="KeyNotFoundException">None has this id.</exception>
    private (Item? Item, Card? Card, PersonalDebt? Debt) ResolveLine(LineId line) =>
        FindItem(line.Value) is { } item ? (item, null, null)
        : FindCard(line.Value) is { } card ? (null, card, null)
        : FindDebt(line.Value) is { } debt ? (null, null, debt)
        : throw new KeyNotFoundException($"No item, card or personal debt with id {line.Value}.");

    /// <summary>Change-log payload key of the line: "itemId", "cardId" or "debtId".</summary>
    private static string LineKey(Item? item, Card? card) => item is not null ? "itemId" : card is not null ? "cardId" : "debtId";
```

In `UndoRealization` replace

```csharp
        var (item, _) = ResolveLine(line);
        var payload = Payload.Write(w =>
        {
            w.WriteString(LineKey(item), Codec.Id(line.Value));
```

with

```csharp
        var (item, card, _) = ResolveLine(line);
        var payload = Payload.Write(w =>
        {
            w.WriteString(LineKey(item, card), Codec.Id(line.Value));
```

and its summary with `/// <summary>Undoes the realization of a cell: the record and all its entries go. Does nothing if the cell is not realized.</summary>`.

- [ ] **Step 4: Check and freeze debt payments in `AddEntry`**

Replace the summary, the exception docs and the beginning of `AddEntry` — from its `/// <summary>` down to and including the line `var planned = frozen is { } plan ? Codec.Amount(plan.Amount) : null;` — with:

```csharp
    /// <summary>
    /// Adds an actual payment or receipt to an item, card or personal debt cell. The first one realizes the cell and
    /// freezes the plan valid now (card: statement, else estimate plus carry-over; personal debt: its share of what is
    /// left); later ones join it in order.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// The amount is not in the line's currency, or is not positive on a personal debt line.
    /// </exception>
    /// <exception cref="InvalidOperationException">The amount is more than what is left of the personal debt.</exception>
    /// <exception cref="KeyNotFoundException">No item, card or personal debt has this id.</exception>
    public void AddEntry(LineId line, BudgetMonth month, Money amount, DateOnly date)
    {
        var (item, card, debt) = ResolveLine(line);
        var state = debt is null ? null : CheckDebtPayment(debt, amount);
        var entry = new SubEntry(amount, date);
        var existing = RecordOf(line, month);
        var realizes = existing is null;
        // Let the domain validate the entry (currency) and decide the frozen plan before anything is written.
        var frozen = existing is not null ? AddForValidation(existing, entry)
            : item is not null ? CellRecord.WithSubEntry(item, month, entry, Calendar).PlannedAtRealization
            : card is not null ? CellRecord.Start(line, card.Currency, month,
                CardPlan.PlanOf(card, month, StatementOf(card.Id, month), RecordOf(line, month.Previous()))?.Amount, entry).PlannedAtRealization
            : CellRecord.Start(line, debt!.Currency, month, DebtPlan.PlanOf(state!, month, Calendar), entry).PlannedAtRealization;
        var planned = frozen is { } plan ? Codec.Amount(plan.Amount) : null;
```

In the payload lambda of `AddEntry` change `w.WriteString(LineKey(item), Codec.Id(line.Value));` to `w.WriteString(LineKey(item, card), Codec.Id(line.Value));`.

Add below `AddForValidation`:

```csharp
    /// <summary>A personal debt payment is positive, in its currency and not above what is left.</summary>
    private DebtState CheckDebtPayment(PersonalDebt debt, Money amount)
    {
        if (amount.Currency != debt.Currency || amount.Amount <= 0)
        {
            throw new ArgumentException($"A payment on '{debt.Counterparty}' must be a positive amount in {debt.Currency}.", nameof(amount));
        }

        var state = LoadDebtState(debt.Id);
        if (amount > state.Left)
        {
            throw new InvalidOperationException($"Only {state.Left} is left of '{debt.Counterparty}'; more cannot be entered.");
        }

        return state;
    }
```

- [ ] **Step 5: Run the tests to verify they pass**

Run: `dotnet test --project tests/HomeCoffer.Data.Tests`
Expected: PASS (new tests and the existing record and card tests).

- [ ] **Step 6: Commit**

```bash
git add src/HomeCoffer.Data/BudgetStore.Records.cs tests/HomeCoffer.Data.Tests/DebtPaymentStorageTests.cs
git commit -m "Record payments on personal debts, never above what is left"
```

---

### Task 7: The movements section in payment tracking

**Files:**
- Modify: `src/HomeCoffer.App/ViewModels/PaymentTrackingViewModel.cs` (`Rebuild`, new methods, new row record)
- Modify: `src/HomeCoffer.App/ViewModels/LineRowViewModel.cs` (add `ForDebt`), `src/HomeCoffer.App/ViewModels/CellViewModel.cs` (add `ForDebt`)
- Create: `src/HomeCoffer.App/ViewModels/DebtCellDetailsViewModel.cs`
- Modify: `src/HomeCoffer.App/Views/PaymentTrackingView.axaml` (row template, dialog template)
- Modify: `src/HomeCoffer.App/Resources/Strings.resx`, `Strings.tr.resx`
- Test: `tests/HomeCoffer.App.Tests/DebtMovementsTests.cs`

**Interfaces:**
- Consumes: Task 3 (`DebtRows.Build`, `DebtRow`, `DebtCell`, `DebtEvaluator.Evaluate`), Task 5 (`LoadDebtStates`, `LoadDebtState`, `LoadDebt`), Task 6 (`AddEntry` on debt lines), `DebtPlan.DueDateIn`.
- Produces:
  - `PaymentTrackingViewModel.OpenDebtDetails(PersonalDebtId, BudgetMonth)` and `QuickRealizeDebt(PersonalDebtId, BudgetMonth)` (internal)
  - `SubheadingRowViewModel(string Title)` (public record, in `PaymentTrackingViewModel.cs`)
  - `LineRowViewModel.ForDebt(DebtRow, IReadOnlyList<BudgetMonth>, PaymentTrackingViewModel)`; `CellViewModel.ForDebt(PersonalDebt, BudgetMonth, DebtCell, PaymentTrackingViewModel)`
  - `DebtCellDetailsViewModel` with `Title`, `DueText`, `ExcludedText`, `StatusText`, `PlannedText`, `ActualText`, `LeftText`, `DeviationText`, `OverdueText`, `CanRealizeAsPlanned`, `CanUndo`, `AmountInput`, `EntryDate`, `Error`, `Entries`, and commands `RealizeAsPlannedCommand`, `AddEntryCommand`, `UndoCommand`, `OpenDebtsCommand`
  - Strings `Section_Movements`, `Section_PersonalDebtPayments`, `Section_ReceivableCollections`, `Debt_RowSubtitle`, `Debt_AboveLeft`, `Modal_DebtExcluded`, `Modal_ReceivableExcluded`, `Modal_Left`, `Modal_DebtUnpaidStays` (Task 9 reuses `Debt_AboveLeft`)

- [ ] **Step 1: Write the failing tests**

`tests/HomeCoffer.App.Tests/DebtMovementsTests.cs`:

```csharp
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.App.ViewModels;
using HomeCoffer.Domain.Debts;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;

namespace HomeCoffer.App.Tests;

/// <summary>
/// 10 June 2026. Brother: a debt of 12,000 TRY, 5,000 a month on the 15th from June. Friend: a receivable of 8,000 TRY
/// due 20 September 2026.
/// </summary>
public sealed class DebtMovementsTests : EditorFixture
{
    private static readonly BudgetMonth June = new(2026, 6);

    private readonly PersonalDebt _brother = new(PersonalDebtId.New(), DebtDirection.Debt, "Brother", Try, new Money(12000, Try),
        new Money(12000, Try), June) { MonthlyAmount = new Money(5000, Try), PaymentDay = 15 };

    private readonly PersonalDebt _friend = new(PersonalDebtId.New(), DebtDirection.Receivable, "Friend", Try, new Money(8000, Try),
        new Money(8000, Try), June) { DueDate = new DateOnly(2026, 9, 20) };

    public DebtMovementsTests()
    {
        Store.AddDebt(_brother);
        Store.AddDebt(_friend);
        Screen.Rebuild();
    }

    private LineRowViewModel Row(string label) => Screen.Rows.OfType<LineRowViewModel>().Single(r => r.Label == label);

    private static string TL(decimal amount) => DisplayText.AmountWithCurrency(new Money(amount, Try));

    [Fact]
    public void The_movements_section_comes_last_with_a_subgroup_per_direction()
    {
        var rows = Screen.Rows.ToList();
        var section = rows.FindIndex(r => r is NoteSectionRowViewModel note && note.Title == Strings.Section_Movements);

        Assert.True(section > rows.FindLastIndex(r => r is SectionRowViewModel));
        Assert.Equal(new SubheadingRowViewModel(Strings.Section_PersonalDebtPayments), rows[section + 1]);
        Assert.Same(Row("Brother"), rows[section + 2]);
        Assert.Equal(new SubheadingRowViewModel(Strings.Section_ReceivableCollections), rows[section + 3]);
        Assert.Same(Row("Friend"), rows[section + 4]);
        Assert.Equal(DisplayText.Format(Strings.Debt_RowSubtitle, TL(12000)), Row("Brother").Subtitle);
    }

    [Fact]
    public void Debt_cells_show_the_plan_and_never_change_the_totals()
    {
        var before = Screen.Totals.Select(t => t.Cells[5].Text).ToArray();

        Assert.True(Row("Brother").Cells[5].IsPlanned);
        Assert.Equal(DisplayText.Amount(new Money(5000, Try)), Row("Brother").Cells[5].Text);
        Assert.True(Row("Friend").Cells[8].IsPlanned);
        Screen.QuickRealizeDebt(_brother.Id, June);
        Assert.True(Row("Brother").Cells[5].IsRealized);
        Assert.Equal(before, Screen.Totals.Select(t => t.Cells[5].Text));
    }

    [Fact]
    public void A_record_with_nothing_in_the_year_hides_the_section()
    {
        Store.DeleteDebt(_brother.Id);
        Store.DeleteDebt(_friend.Id);
        Store.AddDebt(new PersonalDebt(PersonalDebtId.New(), DebtDirection.Debt, "Neighbour", Try, new Money(100, Try), new Money(100, Try), June));

        Screen.Rebuild();

        Assert.DoesNotContain(Screen.Rows, r => r is NoteSectionRowViewModel note && note.Title == Strings.Section_Movements);
    }

    [Fact]
    public void The_cell_dialog_refuses_more_than_what_is_left()
    {
        Screen.OpenDebtDetails(_brother.Id, June);
        var details = Assert.IsType<DebtCellDetailsViewModel>(Screen.Details);

        details.AmountInput = "12001";
        details.AddEntryCommand.Execute(null);

        Assert.Equal(DisplayText.Format(Strings.Debt_AboveLeft, TL(12000)), details.Error);
        Assert.Empty(details.Entries);
    }

    [Fact]
    public void A_partial_payment_lowers_what_is_left_and_warns()
    {
        Screen.OpenDebtDetails(_brother.Id, June);
        var details = Assert.IsType<DebtCellDetailsViewModel>(Screen.Details);

        details.AmountInput = "3000";
        details.AddEntryCommand.Execute(null);

        Assert.Null(details.Error);
        Assert.Single(details.Entries);
        Assert.Equal(TL(9000), details.LeftText);
        Assert.NotNull(details.DeviationText);
        Assert.True(details.CanUndo);
        Assert.True(Row("Brother").Cells[5].IsAdverse);
    }

    [Fact]
    public void The_cell_dialog_realizes_the_plan_and_undoes_it()
    {
        Screen.OpenDebtDetails(_friend.Id, new BudgetMonth(2026, 9));
        var details = Assert.IsType<DebtCellDetailsViewModel>(Screen.Details);
        Assert.Equal(Strings.Modal_ReceivableExcluded, details.ExcludedText);
        Assert.True(details.CanRealizeAsPlanned);

        details.RealizeAsPlannedCommand.Execute(null);
        Assert.Equal(TL(0), details.LeftText);
        details.UndoCommand.Execute(null);

        Assert.Equal(TL(8000), details.LeftText);
        Assert.True(Row("Friend").Cells[8].IsPlanned);
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test --project tests/HomeCoffer.App.Tests`
Expected: build FAILS — `SubheadingRowViewModel`, `DebtCellDetailsViewModel`, `Strings.Section_Movements` … do not exist.

- [ ] **Step 3: Add the strings**

Append before `</root>` in `src/HomeCoffer.App/Resources/Strings.resx`:

```xml
  <data name="Section_Movements" xml:space="preserve"><value>ASSET, DEBT AND RECEIVABLE MOVEMENTS</value></data>
  <data name="Section_PersonalDebtPayments" xml:space="preserve"><value>Personal debt payments</value></data>
  <data name="Section_ReceivableCollections" xml:space="preserve"><value>Receivable collections</value></data>
  <data name="Debt_RowSubtitle" xml:space="preserve"><value>{0} left</value></data>
  <data name="Debt_AboveLeft" xml:space="preserve"><value>{0} left; more cannot be entered.</value></data>
  <data name="Modal_DebtExcluded" xml:space="preserve"><value>Paying back a debt is not an expense: the borrowed money was never counted as income. Not included in the totals.</value></data>
  <data name="Modal_ReceivableExcluded" xml:space="preserve"><value>Collecting a receivable is not income: the lent money was never counted as an expense. Not included in the totals.</value></data>
  <data name="Modal_Left" xml:space="preserve"><value>Left</value></data>
  <data name="Modal_DebtUnpaidStays" xml:space="preserve"><value>The rest stays in what is left; the plan runs longer.</value></data>
```

Append before `</root>` in `src/HomeCoffer.App/Resources/Strings.tr.resx`:

```xml
  <data name="Section_Movements" xml:space="preserve"><value>VARLIK, BORÇ VE ALACAK HAREKETLERİ</value></data>
  <data name="Section_PersonalDebtPayments" xml:space="preserve"><value>Kişisel borç ödemeleri</value></data>
  <data name="Section_ReceivableCollections" xml:space="preserve"><value>Alacak tahsilatları</value></data>
  <data name="Debt_RowSubtitle" xml:space="preserve"><value>{0} kaldı</value></data>
  <data name="Debt_AboveLeft" xml:space="preserve"><value>{0} kaldı; daha fazlası girilemez.</value></data>
  <data name="Modal_DebtExcluded" xml:space="preserve"><value>Borç geri ödemesi gider sayılmaz: alınan para gelir sayılmamıştı. Toplamlara katılmaz.</value></data>
  <data name="Modal_ReceivableExcluded" xml:space="preserve"><value>Alacak tahsilatı gelir sayılmaz: verilen para gider sayılmamıştı. Toplamlara katılmaz.</value></data>
  <data name="Modal_Left" xml:space="preserve"><value>Kalan</value></data>
  <data name="Modal_DebtUnpaidStays" xml:space="preserve"><value>Kalan kısım borçta durur; plan uzar.</value></data>
```

- [ ] **Step 4: Add the grid section**

In `src/HomeCoffer.App/ViewModels/PaymentTrackingViewModel.cs` add `using HomeCoffer.Domain.Debts;`. In `Rebuild`, right after the `if (cardRows.Count > 0) { … }` block, add:

```csharp
        var debtSections = DebtRows.Build(SelectedYear, _store.LoadDebtStates(), Today, Calendar, ShowAll);
        if (!debtSections.IsEmpty)
        {
            Rows.Add(new NoteSectionRowViewModel(Strings.Section_Movements, Strings.Section_NotInTotals));
            AddDebtGroup(Strings.Section_PersonalDebtPayments, debtSections.Debts, months);
            AddDebtGroup(Strings.Section_ReceivableCollections, debtSections.Receivables, months);
        }
```

Below `AddSection` add:

```csharp
    private void AddDebtGroup(string title, IReadOnlyList<DebtRow> rows, IReadOnlyList<BudgetMonth> months)
    {
        if (rows.Count == 0)
        {
            return;
        }

        Rows.Add(new SubheadingRowViewModel(title));
        foreach (var row in rows)
        {
            Rows.Add(LineRowViewModel.ForDebt(row, months, this));
        }
    }
```

Below `QuickRealizeCard` add:

```csharp
    internal void OpenDebtDetails(PersonalDebtId debt, BudgetMonth month) =>
        Details = new DebtCellDetailsViewModel(_store, debt, month, this);

    /// <summary>Space on a planned or overdue debt cell: pay (or collect) its plan today.</summary>
    internal void QuickRealizeDebt(PersonalDebtId debt, BudgetMonth month)
    {
        var cell = DebtEvaluator.Evaluate(_store.LoadDebtState(debt), month, Today, Calendar);
        if (cell.Status is CellStatus.Planned or CellStatus.Overdue && cell.Planned is { } planned)
        {
            _store.AddEntry(debt, month, planned, Today);
            Rebuild();
        }
    }
```

Change the `Details` summary to `/// <summary>The open cell dialog: item, card or personal debt cell details.</summary>`. At the end of the file add:

```csharp
/// <summary>A subgroup heading inside a section (Personal debt payments, Receivable collections).</summary>
public sealed record SubheadingRowViewModel(string Title);
```

In `src/HomeCoffer.App/ViewModels/LineRowViewModel.cs` add `using HomeCoffer.Domain.Debts;` and, after `ForCard`:

```csharp
    public static LineRowViewModel ForDebt(DebtRow row, IReadOnlyList<BudgetMonth> months, PaymentTrackingViewModel screen)
    {
        var debt = row.Debt;
        var cells = row.Cells.Select((cell, i) => CellViewModel.ForDebt(debt, months[i], cell, screen)).ToArray();
        var subtitle = DisplayText.Format(Strings.Debt_RowSubtitle, DisplayText.AmountWithCurrency(row.State.Left));
        return new LineRowViewModel(debt.Counterparty, subtitle, 1, cells, DisplayText.Amount(row.AnnualTotal))
        {
            EditCommand = new RelayCommand(screen.ShowDebts),
            EditLabel = DisplayText.Format(Strings.Row_OpenDebts, debt.Counterparty),
        };
    }
```

In `src/HomeCoffer.App/ViewModels/CellViewModel.cs` add `using HomeCoffer.Domain.Debts;` and, after `ForCard`:

```csharp
    /// <summary>A payment can be entered in any month, so every debt cell opens its dialog.</summary>
    public static CellViewModel ForDebt(PersonalDebt debt, BudgetMonth month, DebtCell cell, PaymentTrackingViewModel screen)
    {
        var shown = cell.Actual ?? cell.Planned;
        var text = shown is { } amount ? DisplayText.Amount(amount) : "";
        var spoken = shown is { } value ? DisplayText.AmountWithCurrency(value) : "";
        var name = DisplayText.Format(Strings.Cell_Automation, debt.Counterparty, DisplayText.MonthLong(month), DisplayText.Status(cell.Status), spoken);
        if (cell.AdverseDeviation)
        {
            name += ", " + Strings.Cell_AutomationAdverse;
        }

        return new CellViewModel(text, cell.Status, cell.AdverseDeviation, name)
        {
            OpenCommand = new RelayCommand(() => screen.OpenDebtDetails(debt.Id, month)),
            QuickRealizeCommand = new RelayCommand(() => screen.QuickRealizeDebt(debt.Id, month)),
        };
    }
```

- [ ] **Step 5: Write the cell dialog view model**

`src/HomeCoffer.App/ViewModels/DebtCellDetailsViewModel.cs`:

```csharp
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Data;
using HomeCoffer.Domain.Debts;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.App.ViewModels;

/// <summary>The dialog of one personal debt cell: plan, payments, what is left and warnings.</summary>
public sealed partial class DebtCellDetailsViewModel : ObservableObject
{
    private readonly BudgetStore _store;
    private readonly PersonalDebt _debt;
    private readonly BudgetMonth _month;
    private readonly PaymentTrackingViewModel _screen;

    public DebtCellDetailsViewModel(BudgetStore store, PersonalDebtId debtId, BudgetMonth month, PaymentTrackingViewModel screen)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _screen = screen ?? throw new ArgumentNullException(nameof(screen));
        _debt = store.LoadDebt(debtId);
        _month = month;
        Title = $"{_debt.Counterparty} · {DisplayText.MonthLong(month)}";
        DueText = DebtPlan.DueDateIn(_debt, month, store.Calendar) is { } due ? DisplayText.Date(due) : Strings.Modal_NoDue;
        ExcludedText = _debt.Direction == DebtDirection.Debt ? Strings.Modal_DebtExcluded : Strings.Modal_ReceivableExcluded;
        EntryDate = screen.Today.ToDateTime(TimeOnly.MinValue);
        Refresh();
    }

    public string Title { get; }

    public string DueText { get; }

    public string ExcludedText { get; }

    [ObservableProperty]
    public partial string StatusText { get; private set; } = "";

    [ObservableProperty]
    public partial string PlannedText { get; private set; } = "";

    [ObservableProperty]
    public partial string ActualText { get; private set; } = "";

    [ObservableProperty]
    public partial string LeftText { get; private set; } = "";

    [ObservableProperty]
    public partial string? DeviationText { get; private set; }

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

    private DebtState State() => _store.LoadDebtState(_debt.Id);

    private DebtCell Evaluate(DebtState state) => DebtEvaluator.Evaluate(state, _month, _screen.Today, _store.Calendar);

    private void Refresh()
    {
        var state = State();
        var cell = Evaluate(state);
        StatusText = DisplayText.Status(cell.Status);
        PlannedText = cell.Planned is { } planned ? DisplayText.AmountWithCurrency(planned) : Strings.Modal_Unplanned;
        ActualText = cell.Actual is { } actual ? DisplayText.AmountWithCurrency(actual) : Strings.Modal_NotRealized;
        LeftText = DisplayText.AmountWithCurrency(state.Left);
        DeviationText = cell.AdverseDeviation && cell.Planned is { } p && cell.Actual is { } a
            ? DisplayText.Format(Strings.Modal_DeviationText, DisplayText.AmountWithCurrency(p), DisplayText.AmountWithCurrency(a),
                DisplayText.AmountWithCurrency(a - p)) + " " + Strings.Modal_DebtUnpaidStays
            : null;
        OverdueText = cell.Status == CellStatus.Overdue ? Strings.Modal_OverdueText : null;
        CanRealizeAsPlanned = cell.Status is CellStatus.Planned or CellStatus.Overdue;
        CanUndo = cell.Status == CellStatus.Realized;

        Entries.Clear();
        foreach (var entry in state.RecordOf(_month)?.SubEntries ?? [])
        {
            Entries.Add($"{DisplayText.Date(entry.Date)}   {DisplayText.AmountWithCurrency(entry.Amount)}");
        }
    }

    [RelayCommand]
    private void RealizeAsPlanned()
    {
        if (Evaluate(State()).Planned is { } planned)
        {
            Save(planned);
        }
    }

    [RelayCommand]
    private void AddEntry()
    {
        if (InputNumber.ParseDecimal(AmountInput, out _) is not { } amount || amount <= 0)
        {
            Error = InputNumber.ErrorFor(AmountInput, Strings.Modal_InvalidAmount);
            return;
        }

        if (Save(new Money(amount, _debt.Currency)))
        {
            AmountInput = "";
        }
    }

    [RelayCommand]
    private void Undo()
    {
        _store.UndoRealization(_debt.Id, _month);
        Changed();
    }

    [RelayCommand]
    private void OpenDebts() => _screen.ShowDebts();

    /// <summary>Records the payment unless it is above what is left (then says so).</summary>
    private bool Save(Money amount)
    {
        var left = State().Left;
        if (amount > left)
        {
            Error = DisplayText.Format(Strings.Debt_AboveLeft, DisplayText.AmountWithCurrency(left));
            return false;
        }

        try
        {
            _store.AddEntry(_debt.Id, _month, amount, Date);
        }
        catch (InvalidOperationException)
        {
            Error = DisplayText.Format(Strings.Debt_AboveLeft, DisplayText.AmountWithCurrency(State().Left));
            return false;
        }

        Changed();
        return true;
    }

    private void Changed()
    {
        Error = null;
        Refresh();
        _screen.Rebuild();
    }
}
```

- [ ] **Step 6: Add the templates**

In `src/HomeCoffer.App/Views/PaymentTrackingView.axaml`, inside `<ItemsControl.DataTemplates>` of the rows, after the `NoteSectionRowViewModel` template, add:

```xml
                <DataTemplate DataType="vm:SubheadingRowViewModel">
                  <Border Background="#F9FAFB" BorderBrush="#EEF0F2" BorderThickness="0,0,0,1" Padding="24,6">
                    <TextBlock Text="{Binding Title}" FontSize="12" FontWeight="SemiBold" Foreground="#374151" />
                  </Border>
                </DataTemplate>
```

Inside `<ContentControl Content="{Binding Details}">` → `<ContentControl.DataTemplates>`, after the `CardCellDetailsViewModel` template, add:

```xml
        <DataTemplate DataType="vm:DebtCellDetailsViewModel">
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
                    <StackPanel Spacing="2">
                      <TextBlock Text="{x:Static res:Strings.Modal_Left}" FontSize="12" Foreground="#4B5563" />
                      <TextBlock Text="{Binding LeftText}" FontWeight="SemiBold" />
                    </StackPanel>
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

                  <Border Background="#FFF7ED" BorderBrush="#FDBA74" BorderThickness="1" CornerRadius="8" Padding="12"
                          IsVisible="{Binding DeviationText, Converter={x:Static ObjectConverters.IsNotNull}}">
                    <TextBlock Text="{Binding DeviationText}" Foreground="#7C2D12" FontSize="13" TextWrapping="Wrap" />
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
                  <TextBlock Text="{Binding Error}" Foreground="#B91C1C" FontSize="13" TextWrapping="Wrap"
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

- [ ] **Step 7: Run the tests to verify they pass**

Run: `dotnet build HomeCoffer.slnx && dotnet test --project tests/HomeCoffer.App.Tests`
Expected: build succeeds with no warnings (compiled bindings check the XAML); tests PASS.

- [ ] **Step 8: Commit**

```bash
git add src/HomeCoffer.App tests/HomeCoffer.App.Tests/DebtMovementsTests.cs
git commit -m "Show personal debt payments and receivable collections in the grid"
```

---

### Task 8: Debts screen — sections, boxes and the debt dialog

**Files:**
- Modify: `src/HomeCoffer.App/ViewModels/DebtsViewModel.cs`
- Create: `src/HomeCoffer.App/ViewModels/PersonalDebtBoxViewModel.cs`, `src/HomeCoffer.App/ViewModels/PersonalDebtEditorViewModel.cs`
- Modify: `src/HomeCoffer.App/Views/DebtsView.axaml`
- Modify: `src/HomeCoffer.App/Resources/Strings.resx`, `Strings.tr.resx`
- Test: `tests/HomeCoffer.App.Tests/PersonalDebtsScreenTests.cs`

**Interfaces:**
- Consumes: Task 2 (`DebtPlan.NextPlanned`, `DebtPlan.StartMonthFor`), Task 3 (`DebtEvaluator.OverdueAmount`), Task 4 (`DebtDraft`), Task 5 (store reads/writes), `InterestPeriodOption` (in `CardEditorViewModel.cs`), `CurrencyCatalog`, `InputNumber`.
- Produces:
  - `DebtsViewModel`: `PersonalDebts`, `Receivables` (`ObservableCollection<PersonalDebtBoxViewModel>`), `HasNoPersonalDebts`, `HasNoReceivables`, `DebtEditor : PersonalDebtEditorViewModel?`, `AddDebtCommand`, `AddReceivableCommand`, internal `EditDebt(PersonalDebtId)`, `CloseDebtDialog()`, `DebtsChanged()`; `IsDialogOpen` includes `DebtEditor`
  - `PersonalDebtBoxViewModel(DebtState state, DebtsViewModel screen, PeriodCalendar calendar)` with `Id`, `Name`, `InterestText`, `LeftText`, `PaidPercent : double`, `PlanText`, `OverdueText`, `Note`, `EditCommand`, `EditLabel`
  - `PersonalDebtEditorViewModel.ForNew(BudgetStore, DebtsViewModel, DebtDirection)` / `ForExisting(BudgetStore, DebtsViewModel, PersonalDebtId)`
  - `DebtIncreaseRowViewModel(string Text, IRelayCommand DeleteCommand, string DeleteLabel)`
  - Task 9 adds the Pay/Collect and Add-to commands to the box and two more dialogs to the screen.

- [ ] **Step 1: Write the failing tests**

`tests/HomeCoffer.App.Tests/PersonalDebtsScreenTests.cs`:

```csharp
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.App.ViewModels;
using HomeCoffer.Domain.Debts;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;

namespace HomeCoffer.App.Tests;

/// <summary>The Debts screen's PERSONAL DEBTS and RECEIVABLES sections on 10 June 2026.</summary>
public sealed class PersonalDebtsScreenTests : EditorFixture
{
    private static Money TL(decimal amount) => new(amount, Try);

    private static string Text(decimal amount) => DisplayText.AmountWithCurrency(TL(amount));

    private DebtsViewModel NewScreen() => new(Store, Time);

    private PersonalDebt AddBrother(BudgetMonth? start = null)
    {
        var debt = new PersonalDebt(PersonalDebtId.New(), DebtDirection.Debt, "Brother", Try, TL(20000), TL(15000), start ?? new BudgetMonth(2026, 6))
        {
            MonthlyAmount = TL(5000), PaymentDay = 15, Note = "For the car",
        };
        Store.AddDebt(debt);
        return debt;
    }

    [Fact]
    public void Empty_sections_say_so()
    {
        var screen = NewScreen();

        Assert.True(screen.HasNoPersonalDebts);
        Assert.True(screen.HasNoReceivables);
    }

    [Fact]
    public void A_box_shows_what_is_left_the_plan_and_the_note()
    {
        AddBrother();

        var box = Assert.Single(NewScreen().PersonalDebts);

        Assert.Equal("Brother", box.Name);
        Assert.Equal(DisplayText.Format(Strings.Debt_LeftOfTotal, Text(15000), Text(20000)), box.LeftText);
        Assert.Equal(25d, box.PaidPercent);
        Assert.Equal(DisplayText.Format(Strings.Debt_PlanMonthly, Text(5000), DisplayText.Date(new DateOnly(2026, 6, 15))), box.PlanText);
        Assert.Null(box.OverdueText);
        Assert.Equal("For the car", box.Note);
    }

    [Fact]
    public void Overdue_months_show_a_warning()
    {
        AddBrother(start: new BudgetMonth(2026, 4)); // April and May are unpaid

        var box = Assert.Single(NewScreen().PersonalDebts);

        Assert.Equal(DisplayText.Format(Strings.Debt_Overdue, Text(10000)), box.OverdueText);
    }

    [Fact]
    public void Receivables_have_their_own_section_and_closed_records_leave()
    {
        var friend = new PersonalDebt(PersonalDebtId.New(), DebtDirection.Receivable, "Friend", Try, TL(8000), TL(8000), new BudgetMonth(2026, 6))
        {
            DueDate = new DateOnly(2026, 9, 20),
        };
        Store.AddDebt(friend);
        var brother = AddBrother();
        Store.AddEntry(brother.Id, new BudgetMonth(2026, 6), TL(15000), new DateOnly(2026, 6, 10));

        var screen = NewScreen();

        Assert.True(screen.HasNoPersonalDebts);
        var box = Assert.Single(screen.Receivables);
        Assert.Equal(DisplayText.Format(Strings.Debt_DueOn, DisplayText.Date(new DateOnly(2026, 9, 20))), box.PlanText);
    }

    [Fact]
    public void Adding_a_debt_with_a_monthly_plan_starts_at_the_next_payment_day()
    {
        var screen = NewScreen();
        screen.AddDebtCommand.Execute(null);
        var editor = screen.DebtEditor!;

        Assert.Equal(Strings.DebtEditor_TitleNewDebt, editor.Title);
        editor.CounterpartyText = "Brother";
        editor.TotalText = "12000";
        editor.MonthlyText = "5000";
        editor.PaymentDayText = "5";
        editor.SaveCommand.Execute(null);

        Assert.Null(screen.DebtEditor);
        var debt = Assert.Single(Store.LoadDebts());
        Assert.Equal(new BudgetMonth(2026, 7), debt.StartMonth); // 5 June has passed
        Assert.Equal(TL(12000), debt.StartRemaining);
        Assert.Single(screen.PersonalDebts);
    }

    [Fact]
    public void Adding_a_receivable_uses_its_direction()
    {
        var screen = NewScreen();
        screen.AddReceivableCommand.Execute(null);
        var editor = screen.DebtEditor!;

        Assert.Equal(Strings.DebtEditor_PersonReceivable, editor.PersonLabel);
        editor.CounterpartyText = "Friend";
        editor.TotalText = "8000";
        editor.SaveCommand.Execute(null);

        Assert.Equal(DebtDirection.Receivable, Assert.Single(Store.LoadDebts()).Direction);
        Assert.Single(screen.Receivables);
    }

    [Fact]
    public void The_dialog_explains_what_is_wrong()
    {
        var screen = NewScreen();
        screen.AddDebtCommand.Execute(null);
        var editor = screen.DebtEditor!;

        Assert.Null(editor.CounterpartyError); // nothing typed yet
        editor.CounterpartyText = "Brother";
        editor.TotalText = "100";
        editor.StartRemainingText = "150";
        editor.MonthlyText = "50";

        Assert.Equal(Strings.DebtEditor_AboveTotal, editor.StartRemainingError);
        Assert.Equal(Strings.CardEditor_Required, editor.PaymentDayError);
        Assert.False(editor.CanSave);
        editor.TotalText = "abc";
        Assert.Equal(Strings.CardEditor_NotANumber, editor.TotalError);
    }

    [Fact]
    public void A_debt_with_payments_keeps_its_currency_cannot_be_deleted_and_needs_at_least_what_was_paid()
    {
        var brother = AddBrother();
        Store.AddEntry(brother.Id, new BudgetMonth(2026, 6), TL(5000), new DateOnly(2026, 6, 10));
        var screen = NewScreen();

        screen.EditDebt(brother.Id);
        var editor = screen.DebtEditor!;
        editor.StartRemainingText = "4000";

        Assert.True(editor.IsCurrencyLocked);
        Assert.False(editor.ShowsDeleteButton);
        Assert.True(editor.ShowsDeleteBlocked);
        Assert.Equal(DisplayText.Format(Strings.DebtEditor_BelowPaid, Text(5000)), editor.StartRemainingError);
        Assert.False(editor.CanSave);
    }

    [Fact]
    public void Changing_the_monthly_plan_restarts_it_from_the_next_payment_day()
    {
        var brother = AddBrother(start: new BudgetMonth(2026, 1));
        var screen = NewScreen();

        screen.EditDebt(brother.Id);
        screen.DebtEditor!.MonthlyText = "4000";
        screen.DebtEditor.SaveCommand.Execute(null);

        Assert.Equal(new BudgetMonth(2026, 6), Store.LoadDebt(brother.Id).StartMonth);
        Assert.Equal(TL(4000), Store.LoadDebt(brother.Id).MonthlyAmount);
    }

    [Fact]
    public void Editing_only_the_note_keeps_the_start_month()
    {
        var brother = AddBrother(start: new BudgetMonth(2026, 1));
        var screen = NewScreen();

        screen.EditDebt(brother.Id);
        screen.DebtEditor!.NoteText = "Car";
        screen.DebtEditor.SaveCommand.Execute(null);

        Assert.Equal(brother with { Note = "Car" }, Store.LoadDebt(brother.Id));
    }

    [Fact]
    public void A_debt_without_payments_can_be_deleted_after_confirming()
    {
        var brother = AddBrother();
        var screen = NewScreen();
        screen.EditDebt(brother.Id);
        var editor = screen.DebtEditor!;

        editor.DeleteCommand.Execute(null);
        Assert.True(editor.ConfirmingDelete);
        editor.ConfirmDeleteCommand.Execute(null);

        Assert.Empty(Store.LoadDebts());
        Assert.Null(screen.DebtEditor);
        Assert.True(screen.HasNoPersonalDebts);
    }

    [Fact]
    public void Increases_are_listed_and_can_be_deleted_unless_already_paid()
    {
        var brother = AddBrother();
        Store.AddDebtIncrease(new DebtIncrease(Guid.NewGuid(), brother.Id, new DateOnly(2026, 6, 1), TL(1000)));
        Store.AddDebtIncrease(new DebtIncrease(Guid.NewGuid(), brother.Id, new DateOnly(2026, 6, 2), TL(2000)));
        Store.AddEntry(brother.Id, new BudgetMonth(2026, 6), TL(16500), new DateOnly(2026, 6, 10)); // 1,500 left
        var screen = NewScreen();
        screen.EditDebt(brother.Id);
        var editor = screen.DebtEditor!;

        Assert.Equal(2, editor.Increases.Count);
        editor.Increases[0].DeleteCommand.Execute(null); // 1,000 ≤ 1,500 left
        Assert.Single(editor.Increases);
        editor.Increases[0].DeleteCommand.Execute(null); // 2,000 > 500 left

        Assert.Single(editor.Increases);
        Assert.Equal(Strings.DebtEditor_IncreasePaid, editor.SaveError);
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test --project tests/HomeCoffer.App.Tests`
Expected: build FAILS — `PersonalDebts`, `DebtEditor`, `Strings.Debt_LeftOfTotal` … do not exist.

- [ ] **Step 3: Add the strings**

Append before `</root>` in `Strings.resx`:

```xml
  <data name="Debts_PersonalDebtsSection" xml:space="preserve"><value>PERSONAL DEBTS</value></data>
  <data name="Debts_ReceivablesSection" xml:space="preserve"><value>RECEIVABLES</value></data>
  <data name="Debts_AddDebt" xml:space="preserve"><value>+ Add debt</value></data>
  <data name="Debts_AddReceivable" xml:space="preserve"><value>+ Add receivable</value></data>
  <data name="Debts_NoPersonalDebts" xml:space="preserve"><value>No personal debts.</value></data>
  <data name="Debts_NoReceivables" xml:space="preserve"><value>No receivables.</value></data>
  <data name="Debt_LeftOfTotal" xml:space="preserve"><value>{0} left of {1}</value></data>
  <data name="Debt_PlanMonthly" xml:space="preserve"><value>{0} monthly · next {1}</value></data>
  <data name="Debt_DueOn" xml:space="preserve"><value>Due {0}</value></data>
  <data name="Debt_Overdue" xml:space="preserve"><value>{0} overdue</value></data>
  <data name="DebtEditor_TitleNewDebt" xml:space="preserve"><value>New personal debt</value></data>
  <data name="DebtEditor_TitleNewReceivable" xml:space="preserve"><value>New receivable</value></data>
  <data name="DebtEditor_TitleEditDebt" xml:space="preserve"><value>Edit personal debt</value></data>
  <data name="DebtEditor_TitleEditReceivable" xml:space="preserve"><value>Edit receivable</value></data>
  <data name="DebtEditor_PersonDebt" xml:space="preserve"><value>To whom</value></data>
  <data name="DebtEditor_PersonReceivable" xml:space="preserve"><value>From whom</value></data>
  <data name="DebtEditor_Total" xml:space="preserve"><value>Total amount</value></data>
  <data name="DebtEditor_StartRemaining" xml:space="preserve"><value>Left today (optional)</value></data>
  <data name="DebtEditor_SameAsTotal" xml:space="preserve"><value>Same as the total</value></data>
  <data name="DebtEditor_Monthly" xml:space="preserve"><value>Monthly payment (optional)</value></data>
  <data name="DebtEditor_PaymentDay" xml:space="preserve"><value>Payment day (1–31)</value></data>
  <data name="DebtEditor_DueDate" xml:space="preserve"><value>Due date (optional)</value></data>
  <data name="DebtEditor_Note" xml:space="preserve"><value>Note (optional)</value></data>
  <data name="DebtEditor_Increases" xml:space="preserve"><value>Increases</value></data>
  <data name="DebtEditor_DeleteIncrease" xml:space="preserve"><value>Delete</value></data>
  <data name="DebtEditor_DeleteIncreaseLabel" xml:space="preserve"><value>Delete the increase of {0}</value></data>
  <data name="DebtEditor_PersonRequired" xml:space="preserve"><value>Enter a name.</value></data>
  <data name="DebtEditor_AboveTotal" xml:space="preserve"><value>Cannot be more than the total.</value></data>
  <data name="DebtEditor_BelowPaid" xml:space="preserve"><value>{0} has already been paid; enter at least that.</value></data>
  <data name="DebtEditor_IncreasePaid" xml:space="preserve"><value>This increase has already been paid off; it cannot be deleted.</value></data>
  <data name="DebtEditor_Delete" xml:space="preserve"><value>Delete</value></data>
  <data name="DebtEditor_DeleteConfirm" xml:space="preserve"><value>Delete this record and its increases?</value></data>
  <data name="DebtEditor_DeleteBlocked" xml:space="preserve"><value>It has recorded payments, so it cannot be deleted.</value></data>
```

Append before `</root>` in `Strings.tr.resx`:

```xml
  <data name="Debts_PersonalDebtsSection" xml:space="preserve"><value>KİŞİSEL BORÇLAR</value></data>
  <data name="Debts_ReceivablesSection" xml:space="preserve"><value>ALACAKLAR</value></data>
  <data name="Debts_AddDebt" xml:space="preserve"><value>+ Kişisel borç ekle</value></data>
  <data name="Debts_AddReceivable" xml:space="preserve"><value>+ Alacak ekle</value></data>
  <data name="Debts_NoPersonalDebts" xml:space="preserve"><value>Kişisel borç yok.</value></data>
  <data name="Debts_NoReceivables" xml:space="preserve"><value>Alacak yok.</value></data>
  <data name="Debt_LeftOfTotal" xml:space="preserve"><value>{1} içinden {0} kaldı</value></data>
  <data name="Debt_PlanMonthly" xml:space="preserve"><value>Aylık {0} · sıradaki {1}</value></data>
  <data name="Debt_DueOn" xml:space="preserve"><value>Vade {0}</value></data>
  <data name="Debt_Overdue" xml:space="preserve"><value>{0} gecikmiş</value></data>
  <data name="DebtEditor_TitleNewDebt" xml:space="preserve"><value>Yeni kişisel borç</value></data>
  <data name="DebtEditor_TitleNewReceivable" xml:space="preserve"><value>Yeni alacak</value></data>
  <data name="DebtEditor_TitleEditDebt" xml:space="preserve"><value>Kişisel borcu düzenle</value></data>
  <data name="DebtEditor_TitleEditReceivable" xml:space="preserve"><value>Alacağı düzenle</value></data>
  <data name="DebtEditor_PersonDebt" xml:space="preserve"><value>Kime</value></data>
  <data name="DebtEditor_PersonReceivable" xml:space="preserve"><value>Kimden</value></data>
  <data name="DebtEditor_Total" xml:space="preserve"><value>Toplam tutar</value></data>
  <data name="DebtEditor_StartRemaining" xml:space="preserve"><value>Bugün kalan (isteğe bağlı)</value></data>
  <data name="DebtEditor_SameAsTotal" xml:space="preserve"><value>Toplamla aynı</value></data>
  <data name="DebtEditor_Monthly" xml:space="preserve"><value>Aylık ödeme (isteğe bağlı)</value></data>
  <data name="DebtEditor_PaymentDay" xml:space="preserve"><value>Ödeme günü (1–31)</value></data>
  <data name="DebtEditor_DueDate" xml:space="preserve"><value>Vade tarihi (isteğe bağlı)</value></data>
  <data name="DebtEditor_Note" xml:space="preserve"><value>Not (isteğe bağlı)</value></data>
  <data name="DebtEditor_Increases" xml:space="preserve"><value>Artışlar</value></data>
  <data name="DebtEditor_DeleteIncrease" xml:space="preserve"><value>Sil</value></data>
  <data name="DebtEditor_DeleteIncreaseLabel" xml:space="preserve"><value>{0} artışını sil</value></data>
  <data name="DebtEditor_PersonRequired" xml:space="preserve"><value>Bir isim girin.</value></data>
  <data name="DebtEditor_AboveTotal" xml:space="preserve"><value>Toplamdan fazla olamaz.</value></data>
  <data name="DebtEditor_BelowPaid" xml:space="preserve"><value>{0} zaten ödendi; en az bu kadar girin.</value></data>
  <data name="DebtEditor_IncreasePaid" xml:space="preserve"><value>Bu artış zaten ödendi; silinemez.</value></data>
  <data name="DebtEditor_Delete" xml:space="preserve"><value>Sil</value></data>
  <data name="DebtEditor_DeleteConfirm" xml:space="preserve"><value>Bu kayıt ve artışları silinsin mi?</value></data>
  <data name="DebtEditor_DeleteBlocked" xml:space="preserve"><value>Kayıtlı ödemeleri olduğu için silinemez.</value></data>
```

- [ ] **Step 4: Write the box**

`src/HomeCoffer.App/ViewModels/PersonalDebtBoxViewModel.cs`:

```csharp
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Debts;
using HomeCoffer.Domain.Periods;

namespace HomeCoffer.App.ViewModels;

/// <summary>One open personal debt or receivable on the Debts screen.</summary>
public sealed class PersonalDebtBoxViewModel
{
    public PersonalDebtBoxViewModel(DebtState state, DebtsViewModel screen, PeriodCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(screen);
        ArgumentNullException.ThrowIfNull(calendar);
        var debt = state.Debt;
        Id = debt.Id;
        Name = debt.Counterparty;
        InterestText = debt.InterestRate is { } rate
            ? DisplayText.Format(debt.InterestPeriod == InterestPeriod.Monthly ? Strings.Card_InterestMonthly : Strings.Card_InterestYearly, rate)
            : null;
        LeftText = DisplayText.Format(Strings.Debt_LeftOfTotal, DisplayText.AmountWithCurrency(state.Left), DisplayText.AmountWithCurrency(state.Total));
        PaidPercent = (double)Math.Round((state.Total - state.Left).Amount / state.Total.Amount * 100m, 1);
        var next = DebtPlan.NextPlanned(state, calendar);
        PlanText = debt.HasMonthlyPlan && next is not null
            ? DisplayText.Format(Strings.Debt_PlanMonthly, DisplayText.AmountWithCurrency(debt.MonthlyAmount!.Value), DisplayText.Date(next.DueDate))
            : debt.DueDate is { } due ? DisplayText.Format(Strings.Debt_DueOn, DisplayText.Date(due))
            : null;
        var overdue = DebtEvaluator.OverdueAmount(state, screen.Today, calendar);
        OverdueText = overdue.IsZero ? null : DisplayText.Format(Strings.Debt_Overdue, DisplayText.AmountWithCurrency(overdue));
        Note = debt.Note;
        EditCommand = new RelayCommand(() => screen.EditDebt(debt.Id));
        EditLabel = DisplayText.Format(Strings.Card_EditLabel, debt.Counterparty);
    }

    public PersonalDebtId Id { get; }

    public string Name { get; }

    public string? InterestText { get; }

    /// <summary>"15,000 TRY left of 20,000 TRY".</summary>
    public string LeftText { get; }

    /// <summary>The paid share of the total, 0–100, for the progress bar.</summary>
    public double PaidPercent { get; }

    /// <summary>The monthly plan with the next payment date, or the due date; null without either.</summary>
    public string? PlanText { get; }

    public string? OverdueText { get; }

    public string? Note { get; }

    public IRelayCommand EditCommand { get; }

    public string EditLabel { get; }
}
```

- [ ] **Step 5: Write the dialog**

`src/HomeCoffer.App/ViewModels/PersonalDebtEditorViewModel.cs`:

```csharp
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Data;
using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Debts;
using HomeCoffer.Domain.Monetary;

namespace HomeCoffer.App.ViewModels;

/// <summary>One increase in the debt dialog, with its delete button.</summary>
public sealed record DebtIncreaseRowViewModel(string Text, IRelayCommand DeleteCommand, string DeleteLabel);

/// <summary>Add or edit a personal debt or receivable. Delete and the increases list live here.</summary>
public sealed partial class PersonalDebtEditorViewModel : ObservableObject
{
    private readonly BudgetStore _store;
    private readonly DebtsViewModel _screen;
    private readonly PersonalDebt? _existing;
    private readonly IReadOnlyList<CurrencyOption> _currencies;
    private readonly decimal _paid;
    private readonly bool _ready;
    private decimal _increased;
    private DebtDraft? _draft;

    private PersonalDebtEditorViewModel(BudgetStore store, DebtsViewModel screen, DebtDirection direction, PersonalDebt? existing, DebtDraft draft)
    {
        _store = store;
        _screen = screen;
        _existing = existing;
        var hasPayments = existing is not null && store.HasRealizedCells(existing.Id);
        _paid = existing is null ? 0m : store.LoadDebtState(existing.Id).Paid.Amount;
        _currencies = CurrencyCatalog.Options(store.LoadItems().Select(i => i.Currency)
            .Concat(store.LoadCards().Select(c => c.Currency)).Concat(store.LoadDebts().Select(d => d.Currency)));
        Direction = direction;
        IsNew = existing is null;
        Title = (IsNew, direction) switch
        {
            (true, DebtDirection.Debt) => Strings.DebtEditor_TitleNewDebt,
            (true, _) => Strings.DebtEditor_TitleNewReceivable,
            (false, DebtDirection.Debt) => Strings.DebtEditor_TitleEditDebt,
            _ => Strings.DebtEditor_TitleEditReceivable,
        };
        PersonLabel = direction == DebtDirection.Debt ? Strings.DebtEditor_PersonDebt : Strings.DebtEditor_PersonReceivable;
        IsCurrencyLocked = hasPayments;
        CanDelete = !IsNew && !hasPayments;
        ShowsDeleteBlocked = !IsNew && hasPayments;
        CurrencyChoices = _currencies.Select(c => c.Display).ToArray();
        InterestPeriodOptions = [new(InterestPeriod.Monthly, Strings.CardEditor_Monthly), new(InterestPeriod.Yearly, Strings.CardEditor_Yearly)];

        CounterpartyText = draft.Counterparty;
        CurrencyText = _currencies.FirstOrDefault(c => c.Currency == draft.Currency)?.Display ?? draft.Currency.Code;
        TotalText = Text(draft.Total);
        StartRemainingText = Text(draft.StartRemaining);
        MonthlyText = Text(draft.MonthlyAmount);
        PaymentDayText = draft.PaymentDay?.ToString(CultureInfo.CurrentCulture) ?? "";
        DueDate = draft.DueDate?.ToDateTime(TimeOnly.MinValue);
        InterestText = Text(draft.InterestRate);
        SelectedInterestPeriod = InterestPeriodOptions.Single(o => o.Period == draft.InterestPeriod);
        NoteText = draft.Note ?? "";
        ShowsDeleteButton = CanDelete;
        RefreshIncreases();
        _ready = true;
        Update();
    }

    public static PersonalDebtEditorViewModel ForNew(BudgetStore store, DebtsViewModel screen, DebtDirection direction)
    {
        ArgumentNullException.ThrowIfNull(store);
        var currency = CurrencyCatalog.DefaultFor(store.LoadItems().Select(i => i.Currency));
        return new PersonalDebtEditorViewModel(store, screen, direction, null, DebtDraft.New(direction, currency));
    }

    public static PersonalDebtEditorViewModel ForExisting(BudgetStore store, DebtsViewModel screen, PersonalDebtId id)
    {
        ArgumentNullException.ThrowIfNull(store);
        var debt = store.LoadDebt(id);
        return new PersonalDebtEditorViewModel(store, screen, debt.Direction, debt, DebtDraft.FromDebt(debt));
    }

    public DebtDirection Direction { get; }

    public string Title { get; }

    public string PersonLabel { get; }

    public bool IsNew { get; }

    public bool IsCurrencyLocked { get; }

    public bool CanDelete { get; }

    public bool ShowsDeleteBlocked { get; }

    public IReadOnlyList<string> CurrencyChoices { get; }

    public IReadOnlyList<InterestPeriodOption> InterestPeriodOptions { get; }

    public ObservableCollection<DebtIncreaseRowViewModel> Increases { get; } = [];

    [ObservableProperty] public partial string CounterpartyText { get; set; } = "";
    [ObservableProperty] public partial string CurrencyText { get; set; } = "";
    [ObservableProperty] public partial string TotalText { get; set; } = "";
    [ObservableProperty] public partial string StartRemainingText { get; set; } = "";
    [ObservableProperty] public partial string MonthlyText { get; set; } = "";
    [ObservableProperty] public partial string PaymentDayText { get; set; } = "";
    [ObservableProperty] public partial DateTime? DueDate { get; set; }
    [ObservableProperty] public partial string InterestText { get; set; } = "";
    [ObservableProperty] public partial InterestPeriodOption SelectedInterestPeriod { get; set; } = null!; // set in the constructor
    [ObservableProperty] public partial string NoteText { get; set; } = "";

    [ObservableProperty] public partial string? CounterpartyError { get; private set; }
    [ObservableProperty] public partial string? CurrencyError { get; private set; }
    [ObservableProperty] public partial string? TotalError { get; private set; }
    [ObservableProperty] public partial string? StartRemainingError { get; private set; }
    [ObservableProperty] public partial string? MonthlyError { get; private set; }
    [ObservableProperty] public partial string? PaymentDayError { get; private set; }
    [ObservableProperty] public partial string? InterestError { get; private set; }
    [ObservableProperty] public partial string? SaveError { get; private set; }
    [ObservableProperty] public partial bool CanSave { get; private set; }
    [ObservableProperty] public partial bool HasIncreases { get; private set; }
    [ObservableProperty] public partial bool ConfirmingDelete { get; private set; }
    [ObservableProperty] public partial bool ShowsDeleteButton { get; private set; }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is nameof(CounterpartyText) or nameof(CurrencyText) or nameof(TotalText) or nameof(StartRemainingText)
            or nameof(MonthlyText) or nameof(PaymentDayText) or nameof(DueDate) or nameof(InterestText) or nameof(SelectedInterestPeriod)
            or nameof(NoteText))
        {
            Update();
        }
    }

    partial void OnConfirmingDeleteChanged(bool value) => ShowsDeleteButton = CanDelete && !value;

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
                var start = DebtPlan.StartMonthFor(draft.PaymentDay, _screen.Today, _store.Calendar);
                _store.AddDebt(draft.ToDebt(PersonalDebtId.New(), start));
            }
            else
            {
                var start = draft.ChangesPlanOf(_existing)
                    ? DebtPlan.StartMonthFor(draft.PaymentDay, _screen.Today, _store.Calendar)
                    : _existing.StartMonth;
                _store.UpdateDebt(draft.ToDebt(_existing.Id, start));
            }

            _screen.DebtsChanged();
        }
        catch (InvalidOperationException)
        {
            SaveError = Strings.Editor_SaveFailed;
        }
    }

    [RelayCommand]
    private void Cancel() => _screen.CloseDebtDialog();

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
            _store.DeleteDebt(_existing.Id);
            _screen.DebtsChanged();
        }
        catch (InvalidOperationException)
        {
            SaveError = Strings.Editor_DeleteFailed;
        }
    }

    private void DeleteIncrease(Guid id)
    {
        try
        {
            _store.DeleteDebtIncrease(id);
            RefreshIncreases();
            Update();
        }
        catch (InvalidOperationException)
        {
            SaveError = Strings.DebtEditor_IncreasePaid;
        }
    }

    private void RefreshIncreases()
    {
        Increases.Clear();
        _increased = 0m;
        if (_existing is null)
        {
            return;
        }

        foreach (var increase in _store.LoadIncreases(_existing.Id))
        {
            _increased += increase.Amount.Amount;
            var amount = DisplayText.AmountWithCurrency(increase.Amount);
            Increases.Add(new DebtIncreaseRowViewModel($"{DisplayText.Date(increase.Date)}   {amount}",
                new RelayCommand(() => DeleteIncrease(increase.Id)), DisplayText.Format(Strings.DebtEditor_DeleteIncreaseLabel, amount)));
        }

        HasIncreases = Increases.Count > 0;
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
        var total = InputNumber.ParseDecimal(TotalText, out var totalBad);
        var startRemaining = InputNumber.ParseDecimal(StartRemainingText, out var startBad);
        var monthly = InputNumber.ParseDecimal(MonthlyText, out var monthlyBad);
        var day = InputNumber.ParseInt(PaymentDayText, out var dayBad);
        var interest = InputNumber.ParseDecimal(InterestText, out var interestBad);

        var draft = new DebtDraft
        {
            Direction = Direction,
            Counterparty = CounterpartyText,
            Currency = currency ?? _existing?.Currency ?? CurrencyCatalog.DefaultFor([]),
            Total = total,
            StartRemaining = startRemaining,
            MonthlyAmount = monthly,
            PaymentDay = day,
            DueDate = DueDate is { } due ? DateOnly.FromDateTime(due) : null,
            InterestRate = interest,
            InterestPeriod = SelectedInterestPeriod.Period,
            Note = NoteText,
        };
        var errors = draft.Validate();
        string? ErrorOf(DebtField field, bool notANumber, string? text = null) =>
            notANumber ? InputNumber.ErrorFor(text, Strings.CardEditor_NotANumber) : errors.Where(e => e.Field == field).Select(Message).FirstOrDefault();

        CounterpartyError = ErrorOf(DebtField.Counterparty, false);
        TotalError = ErrorOf(DebtField.Total, totalBad, TotalText);
        StartRemainingError = ErrorOf(DebtField.StartRemaining, startBad, StartRemainingText);
        MonthlyError = ErrorOf(DebtField.MonthlyAmount, monthlyBad, MonthlyText);
        PaymentDayError = ErrorOf(DebtField.PaymentDay, dayBad);
        InterestError = ErrorOf(DebtField.InterestRate, interestBad, InterestText);

        // What was paid beyond the increases must stay covered by what was left at the start.
        var needed = _paid - _increased;
        if (StartRemainingError is null && _existing is not null && needed > 0 && (startRemaining ?? total) < needed)
        {
            StartRemainingError = DisplayText.Format(Strings.DebtEditor_BelowPaid, DisplayText.AmountWithCurrency(new Money(needed, draft.Currency)));
        }

        // A pristine new dialog shows no "required" errors until the user has typed something.
        if (IsNew && string.IsNullOrEmpty(CounterpartyText) && string.IsNullOrEmpty(TotalText))
        {
            CounterpartyError = TotalError = null;
        }

        var anyInvalid = totalBad || startBad || monthlyBad || dayBad || interestBad || StartRemainingError is not null;
        _draft = errors.Count == 0 && currency is not null && !anyInvalid ? draft : null;
        CanSave = _draft is not null;
    }

    private static string Message(DebtDraftError error) => error.Problem switch
    {
        DebtProblem.Required when error.Field == DebtField.Counterparty => Strings.DebtEditor_PersonRequired,
        DebtProblem.Required => Strings.CardEditor_Required,
        DebtProblem.OutOfRange => Strings.CardEditor_DayRange,
        DebtProblem.Negative => Strings.CardEditor_NotNegative,
        DebtProblem.AboveTotal => Strings.DebtEditor_AboveTotal,
        _ => Strings.CardEditor_Positive,
    };

    private static string Text(decimal? value) => value?.ToString(CultureInfo.CurrentCulture) ?? "";
}
```

- [ ] **Step 6: Wire the screen**

In `src/HomeCoffer.App/ViewModels/DebtsViewModel.cs` add `using HomeCoffer.Domain.Debts;`, change the class summary to `/// <summary>The Debts screen: CREDIT CARDS, PERSONAL DEBTS and RECEIVABLES, one box per open record.</summary>`, and add:

```csharp
    public ObservableCollection<PersonalDebtBoxViewModel> PersonalDebts { get; } = [];

    public ObservableCollection<PersonalDebtBoxViewModel> Receivables { get; } = [];

    [ObservableProperty]
    public partial bool HasNoPersonalDebts { get; private set; }

    [ObservableProperty]
    public partial bool HasNoReceivables { get; private set; }

    [ObservableProperty]
    public partial PersonalDebtEditorViewModel? DebtEditor { get; set; }

    partial void OnDebtEditorChanged(PersonalDebtEditorViewModel? value) => OnPropertyChanged(nameof(IsDialogOpen));

    [RelayCommand]
    private void AddDebt() => DebtEditor = PersonalDebtEditorViewModel.ForNew(_store, this, DebtDirection.Debt);

    [RelayCommand]
    private void AddReceivable() => DebtEditor = PersonalDebtEditorViewModel.ForNew(_store, this, DebtDirection.Receivable);

    internal void EditDebt(PersonalDebtId debt) => DebtEditor = PersonalDebtEditorViewModel.ForExisting(_store, this, debt);

    /// <summary>Closes whichever personal debt dialog is open.</summary>
    internal void CloseDebtDialog() => DebtEditor = null;

    /// <summary>After a save, payment or delete: close the dialog and redraw.</summary>
    internal void DebtsChanged()
    {
        CloseDebtDialog();
        Refresh();
    }
```

Change `IsDialogOpen` to:

```csharp
    public bool IsDialogOpen => Editor is not null || StatementEditor is not null || DebtEditor is not null;
```

At the end of `Refresh()` add:

```csharp
        PersonalDebts.Clear();
        Receivables.Clear();
        foreach (var state in _store.LoadDebtStates().Where(s => !s.IsClosed))
        {
            var box = new PersonalDebtBoxViewModel(state, this, _store.Calendar);
            (state.Debt.Direction == DebtDirection.Debt ? PersonalDebts : Receivables).Add(box);
        }

        HasNoPersonalDebts = PersonalDebts.Count == 0;
        HasNoReceivables = Receivables.Count == 0;
```

- [ ] **Step 7: Add the sections and the dialog to the view**

In `src/HomeCoffer.App/Views/DebtsView.axaml`, inside the scrolled `StackPanel` after the cards `ItemsControl`, add:

```xml
          <Grid ColumnDefinitions="*,Auto" Margin="0,18,0,0">
            <TextBlock Text="{x:Static res:Strings.Debts_PersonalDebtsSection}" FontSize="12" FontWeight="Bold" LetterSpacing="1"
                       Foreground="#1E3A5F" VerticalAlignment="Center" />
            <Button Grid.Column="1" Content="{x:Static res:Strings.Debts_AddDebt}" Command="{Binding AddDebtCommand}"
                    Height="32" Padding="12,0" FontSize="13" FontWeight="SemiBold" Foreground="#1E3A5F" Background="White"
                    BorderBrush="#C3CCD9" BorderThickness="1" CornerRadius="6" VerticalContentAlignment="Center" />
          </Grid>
          <TextBlock Text="{x:Static res:Strings.Debts_NoPersonalDebts}" IsVisible="{Binding HasNoPersonalDebts}" Foreground="#4B5563" />
          <ItemsControl ItemsSource="{Binding PersonalDebts}" ItemTemplate="{StaticResource PersonalDebtBox}">
            <ItemsControl.ItemsPanel>
              <ItemsPanelTemplate><StackPanel Spacing="10" /></ItemsPanelTemplate>
            </ItemsControl.ItemsPanel>
          </ItemsControl>

          <Grid ColumnDefinitions="*,Auto" Margin="0,18,0,0">
            <TextBlock Text="{x:Static res:Strings.Debts_ReceivablesSection}" FontSize="12" FontWeight="Bold" LetterSpacing="1"
                       Foreground="#1E3A5F" VerticalAlignment="Center" />
            <Button Grid.Column="1" Content="{x:Static res:Strings.Debts_AddReceivable}" Command="{Binding AddReceivableCommand}"
                    Height="32" Padding="12,0" FontSize="13" FontWeight="SemiBold" Foreground="#1E3A5F" Background="White"
                    BorderBrush="#C3CCD9" BorderThickness="1" CornerRadius="6" VerticalContentAlignment="Center" />
          </Grid>
          <TextBlock Text="{x:Static res:Strings.Debts_NoReceivables}" IsVisible="{Binding HasNoReceivables}" Foreground="#4B5563" />
          <ItemsControl ItemsSource="{Binding Receivables}" ItemTemplate="{StaticResource PersonalDebtBox}">
            <ItemsControl.ItemsPanel>
              <ItemsPanelTemplate><StackPanel Spacing="10" /></ItemsPanelTemplate>
            </ItemsControl.ItemsPanel>
          </ItemsControl>
```

Add a `<UserControl.Resources>` block right after `</UserControl.Styles>` with the shared box template:

```xml
  <UserControl.Resources>
    <DataTemplate x:Key="PersonalDebtBox" x:DataType="vm:PersonalDebtBoxViewModel">
      <Border Background="White" BorderBrush="#E5E7EB" BorderThickness="1" CornerRadius="10" Padding="16">
        <StackPanel Spacing="10">
          <Grid ColumnDefinitions="*,Auto">
            <StackPanel Spacing="2">
              <TextBlock Text="{Binding Name}" FontSize="16" FontWeight="Bold" Foreground="#111827" />
              <TextBlock Classes="caption" Text="{Binding InterestText}"
                         IsVisible="{Binding InterestText, Converter={x:Static ObjectConverters.IsNotNull}}" />
            </StackPanel>
            <StackPanel Grid.Column="1" Orientation="Horizontal" Spacing="8" x:Name="DebtActions">
              <Button Content="{x:Static res:Strings.Card_Edit}" Command="{Binding EditCommand}"
                      AutomationProperties.Name="{Binding EditLabel}" />
            </StackPanel>
          </Grid>
          <StackPanel Spacing="4">
            <TextBlock Text="{Binding LeftText}" FontWeight="SemiBold" />
            <ProgressBar Value="{Binding PaidPercent}" Minimum="0" Maximum="100" Height="8" MaxWidth="420" HorizontalAlignment="Left"
                         Foreground="#15803D" Background="#E5E7EB" AutomationProperties.Name="{Binding LeftText}" />
          </StackPanel>
          <TextBlock Classes="caption" Text="{Binding PlanText}" IsVisible="{Binding PlanText, Converter={x:Static ObjectConverters.IsNotNull}}" />
          <Border Background="#FEF2F2" BorderBrush="#FCA5A5" BorderThickness="1" CornerRadius="8" Padding="12,8"
                  IsVisible="{Binding OverdueText, Converter={x:Static ObjectConverters.IsNotNull}}">
            <TextBlock Text="{Binding OverdueText}" Foreground="#7F1D1D" FontSize="13" FontWeight="SemiBold" TextWrapping="Wrap" />
          </Border>
          <TextBlock Text="{Binding Note}" FontSize="13" Foreground="#374151" TextWrapping="Wrap"
                     IsVisible="{Binding Note, Converter={x:Static ObjectConverters.IsNotNull}}" />
        </StackPanel>
      </Border>
    </DataTemplate>
  </UserControl.Resources>
```

After the statement dialog's `</ContentControl>` (still inside the root `<Panel>`), add the debt dialog:

```xml
    <!-- Personal debt / receivable dialog (modal) -->
    <ContentControl Content="{Binding DebtEditor}">
      <ContentControl.ContentTemplate>
        <DataTemplate x:DataType="vm:PersonalDebtEditorViewModel">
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
                    <StackPanel Spacing="4">
                      <TextBlock Classes="fieldLabel" Text="{Binding PersonLabel}" />
                      <TextBox Text="{Binding CounterpartyText}" AutomationProperties.Name="{Binding PersonLabel}"
                               AttachedToVisualTree="OnFirstFieldAttached" />
                      <TextBlock Classes="fieldError" Text="{Binding CounterpartyError}" IsVisible="{Binding CounterpartyError, Converter={x:Static ObjectConverters.IsNotNull}}" />
                    </StackPanel>
                    <StackPanel Grid.Column="1" Spacing="4">
                      <TextBlock Classes="fieldLabel" Text="{x:Static res:Strings.Editor_Currency}" />
                      <AutoCompleteBox Text="{Binding CurrencyText}" ItemsSource="{Binding CurrencyChoices}" FilterMode="Contains"
                                       IsEnabled="{Binding !IsCurrencyLocked}" AutomationProperties.Name="{x:Static res:Strings.Editor_Currency}" />
                      <TextBlock Classes="fieldError" Text="{Binding CurrencyError}" IsVisible="{Binding CurrencyError, Converter={x:Static ObjectConverters.IsNotNull}}" />
                      <TextBlock Text="{x:Static res:Strings.CardEditor_LockedHint}" IsVisible="{Binding IsCurrencyLocked}" FontSize="12" Foreground="#4B5563" TextWrapping="Wrap" />
                    </StackPanel>

                    <StackPanel Grid.Row="1" Spacing="4">
                      <TextBlock Classes="fieldLabel" Text="{x:Static res:Strings.DebtEditor_Total}" />
                      <TextBox Text="{Binding TotalText}" AutomationProperties.Name="{x:Static res:Strings.DebtEditor_Total}" />
                      <TextBlock Classes="fieldError" Text="{Binding TotalError}" IsVisible="{Binding TotalError, Converter={x:Static ObjectConverters.IsNotNull}}" />
                    </StackPanel>
                    <StackPanel Grid.Row="1" Grid.Column="1" Spacing="4">
                      <TextBlock Classes="fieldLabel" Text="{x:Static res:Strings.DebtEditor_StartRemaining}" />
                      <TextBox Text="{Binding StartRemainingText}" PlaceholderText="{x:Static res:Strings.DebtEditor_SameAsTotal}"
                               AutomationProperties.Name="{x:Static res:Strings.DebtEditor_StartRemaining}" />
                      <TextBlock Classes="fieldError" Text="{Binding StartRemainingError}" IsVisible="{Binding StartRemainingError, Converter={x:Static ObjectConverters.IsNotNull}}" />
                    </StackPanel>

                    <StackPanel Grid.Row="2" Spacing="4">
                      <TextBlock Classes="fieldLabel" Text="{x:Static res:Strings.DebtEditor_Monthly}" />
                      <TextBox Text="{Binding MonthlyText}" AutomationProperties.Name="{x:Static res:Strings.DebtEditor_Monthly}" />
                      <TextBlock Classes="fieldError" Text="{Binding MonthlyError}" IsVisible="{Binding MonthlyError, Converter={x:Static ObjectConverters.IsNotNull}}" />
                    </StackPanel>
                    <StackPanel Grid.Row="2" Grid.Column="1" Spacing="4">
                      <TextBlock Classes="fieldLabel" Text="{x:Static res:Strings.DebtEditor_PaymentDay}" />
                      <TextBox Text="{Binding PaymentDayText}" AutomationProperties.Name="{x:Static res:Strings.DebtEditor_PaymentDay}" />
                      <TextBlock Classes="fieldError" Text="{Binding PaymentDayError}" IsVisible="{Binding PaymentDayError, Converter={x:Static ObjectConverters.IsNotNull}}" />
                    </StackPanel>

                    <StackPanel Grid.Row="3" Spacing="4">
                      <TextBlock Classes="fieldLabel" Text="{x:Static res:Strings.DebtEditor_DueDate}" />
                      <CalendarDatePicker SelectedDate="{Binding DueDate}" HorizontalAlignment="Stretch"
                                          AutomationProperties.Name="{x:Static res:Strings.DebtEditor_DueDate}" />
                    </StackPanel>

                    <StackPanel Grid.Row="4" Spacing="4">
                      <TextBlock Classes="fieldLabel" Text="{x:Static res:Strings.CardEditor_Interest}" />
                      <TextBox Text="{Binding InterestText}" AutomationProperties.Name="{x:Static res:Strings.CardEditor_Interest}" />
                      <TextBlock Classes="fieldError" Text="{Binding InterestError}" IsVisible="{Binding InterestError, Converter={x:Static ObjectConverters.IsNotNull}}" />
                    </StackPanel>
                    <StackPanel Grid.Row="4" Grid.Column="1" Spacing="4">
                      <TextBlock Classes="fieldLabel" Text="{x:Static res:Strings.CardEditor_InterestPeriod}" />
                      <ComboBox ItemsSource="{Binding InterestPeriodOptions}" SelectedItem="{Binding SelectedInterestPeriod}"
                                HorizontalAlignment="Stretch" AutomationProperties.Name="{x:Static res:Strings.CardEditor_InterestPeriod}" />
                    </StackPanel>

                    <StackPanel Grid.Row="5" Grid.ColumnSpan="2" Spacing="4">
                      <TextBlock Classes="fieldLabel" Text="{x:Static res:Strings.DebtEditor_Note}" />
                      <TextBox Text="{Binding NoteText}" AcceptsReturn="True" TextWrapping="Wrap" MinHeight="60"
                               AutomationProperties.Name="{x:Static res:Strings.DebtEditor_Note}" />
                    </StackPanel>
                  </Grid>

                  <StackPanel Spacing="6" IsVisible="{Binding HasIncreases}">
                    <TextBlock Classes="fieldLabel" Text="{x:Static res:Strings.DebtEditor_Increases}" />
                    <ItemsControl ItemsSource="{Binding Increases}">
                      <ItemsControl.ItemTemplate>
                        <DataTemplate x:DataType="vm:DebtIncreaseRowViewModel">
                          <Grid ColumnDefinitions="*,Auto" Margin="0,0,0,4">
                            <TextBlock Text="{Binding Text}" FontSize="13" VerticalAlignment="Center" />
                            <Button Grid.Column="1" Content="{x:Static res:Strings.DebtEditor_DeleteIncrease}" Command="{Binding DeleteCommand}"
                                    AutomationProperties.Name="{Binding DeleteLabel}" Foreground="#B91C1C" Background="Transparent" />
                          </Grid>
                        </DataTemplate>
                      </ItemsControl.ItemTemplate>
                    </ItemsControl>
                  </StackPanel>

                  <TextBlock Classes="fieldError" Text="{Binding SaveError}" IsVisible="{Binding SaveError, Converter={x:Static ObjectConverters.IsNotNull}}" />

                  <Grid ColumnDefinitions="*,Auto" ColumnSpacing="12">
                    <StackPanel VerticalAlignment="Center" Spacing="6">
                      <Button Content="{x:Static res:Strings.DebtEditor_Delete}" Command="{Binding DeleteCommand}" IsVisible="{Binding ShowsDeleteButton}"
                              Foreground="#B91C1C" Background="Transparent" BorderBrush="#FCA5A5" BorderThickness="1" />
                      <StackPanel Orientation="Horizontal" Spacing="8" IsVisible="{Binding ConfirmingDelete}">
                        <TextBlock Text="{x:Static res:Strings.DebtEditor_DeleteConfirm}" VerticalAlignment="Center" FontSize="13" TextWrapping="Wrap" />
                        <Button Content="{x:Static res:Strings.Editor_DeleteConfirmButton}" Command="{Binding ConfirmDeleteCommand}" Background="#B91C1C" Foreground="White" />
                        <Button Content="{x:Static res:Strings.Editor_Keep}" Command="{Binding CancelDeleteCommand}" />
                      </StackPanel>
                      <TextBlock Text="{x:Static res:Strings.DebtEditor_DeleteBlocked}" IsVisible="{Binding ShowsDeleteBlocked}"
                                 FontSize="12" Foreground="#4B5563" TextWrapping="Wrap" />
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
```

- [ ] **Step 8: Run the tests to verify they pass**

Run: `dotnet build HomeCoffer.slnx && dotnet test --project tests/HomeCoffer.App.Tests`
Expected: build succeeds with no warnings; tests PASS (new tests and the existing `DebtsTests`).

- [ ] **Step 9: Commit**

```bash
git add src/HomeCoffer.App tests/HomeCoffer.App.Tests/PersonalDebtsScreenTests.cs
git commit -m "Add personal debts and receivables to the Debts screen"
```

---

### Task 9: Pay / Collect and Add-to dialogs

**Files:**
- Create: `src/HomeCoffer.App/ViewModels/DebtPaymentEditorViewModel.cs`, `src/HomeCoffer.App/ViewModels/DebtIncreaseEditorViewModel.cs`
- Modify: `src/HomeCoffer.App/ViewModels/DebtsViewModel.cs`, `src/HomeCoffer.App/ViewModels/PersonalDebtBoxViewModel.cs`
- Modify: `src/HomeCoffer.App/Views/DebtsView.axaml`
- Modify: `src/HomeCoffer.App/Resources/Strings.resx`, `Strings.tr.resx`
- Test: `tests/HomeCoffer.App.Tests/DebtPaymentDialogTests.cs`

**Interfaces:**
- Consumes: Task 2 (`DebtPlan.NextPlanned`), Task 5 (`LoadDebtState`, `LoadDebt`, `AddDebtIncrease`), Task 6 (`AddEntry` on debt lines), Task 7 (`Strings.Debt_AboveLeft`, `Strings.Modal_Left`), Task 8 (`DebtsViewModel.CloseDebtDialog`, `DebtsChanged`, `PersonalDebtBoxViewModel`, the `PersonalDebtBox` template with its `DebtActions` panel).
- Produces:
  - `DebtsViewModel`: `PaymentEditor : DebtPaymentEditorViewModel?`, `IncreaseEditor : DebtIncreaseEditorViewModel?`, internal `PayDebt(PersonalDebtId)`, `IncreaseDebt(PersonalDebtId)`; `CloseDebtDialog()` closes all three debt dialogs; `IsDialogOpen` includes them
  - `PersonalDebtBoxViewModel`: `PayText`, `PayLabel`, `PayCommand`, `IncreaseText`, `IncreaseLabel`, `IncreaseCommand`
  - `DebtPaymentEditorViewModel(BudgetStore, DebtsViewModel, PersonalDebtId)`: `Title`, `LeftText`, `AmountText`, `Date : DateTime?`, `MonthText`, `AmountError`, `SaveError`, `CanSave`, `SaveCommand`, `CancelCommand`
  - `DebtIncreaseEditorViewModel(BudgetStore, DebtsViewModel, PersonalDebtId)`: `Title`, `AmountText`, `Date : DateTime?`, `AmountError`, `SaveError`, `CanSave`, `SaveCommand`, `CancelCommand`

- [ ] **Step 1: Write the failing tests**

`tests/HomeCoffer.App.Tests/DebtPaymentDialogTests.cs`:

```csharp
using System.Globalization;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.App.ViewModels;
using HomeCoffer.Domain.Debts;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;

namespace HomeCoffer.App.Tests;

/// <summary>10 June 2026. Brother: 12,000 TRY, 5,000 a month on the 15th from June. Friend: 8,000 TRY, no plan.</summary>
public sealed class DebtPaymentDialogTests : EditorFixture
{
    private readonly PersonalDebt _brother = new(PersonalDebtId.New(), DebtDirection.Debt, "Brother", Try, new Money(12000, Try),
        new Money(12000, Try), new BudgetMonth(2026, 6)) { MonthlyAmount = new Money(5000, Try), PaymentDay = 15 };

    private readonly PersonalDebt _friend = new(PersonalDebtId.New(), DebtDirection.Receivable, "Friend", Try, new Money(8000, Try),
        new Money(8000, Try), new BudgetMonth(2026, 6));

    public DebtPaymentDialogTests()
    {
        Store.AddDebt(_brother);
        Store.AddDebt(_friend);
    }

    private DebtsViewModel NewScreen() => new(Store, Time);

    private static string Number(decimal value) => value.ToString(CultureInfo.CurrentCulture);

    [Fact]
    public void Box_actions_name_the_direction()
    {
        var screen = NewScreen();

        Assert.Equal(Strings.Debt_Pay, screen.PersonalDebts[0].PayText);
        Assert.Equal(Strings.Debt_AddToDebt, screen.PersonalDebts[0].IncreaseText);
        Assert.Equal(Strings.Debt_Collect, screen.Receivables[0].PayText);
        Assert.Equal(Strings.Debt_AddToReceivable, screen.Receivables[0].IncreaseText);
    }

    [Fact]
    public void Paying_suggests_the_next_plan_today_and_records_it_in_that_month()
    {
        var screen = NewScreen();
        screen.PersonalDebts[0].PayCommand.Execute(null);
        var dialog = screen.PaymentEditor!;

        Assert.True(screen.IsDialogOpen);
        Assert.Equal(DisplayText.Format(Strings.Debt_PayLabel, "Brother"), dialog.Title);
        Assert.Equal(Number(5000), dialog.AmountText);
        Assert.Equal(new DateTime(2026, 6, 10), dialog.Date);
        dialog.SaveCommand.Execute(null);

        Assert.Null(screen.PaymentEditor);
        Assert.Equal(new Money(5000, Try), Store.RecordOf(_brother.Id, new BudgetMonth(2026, 6))!.Actual);
        Assert.Equal(DisplayText.Format(Strings.Debt_LeftOfTotal, DisplayText.AmountWithCurrency(new Money(7000, Try)),
            DisplayText.AmountWithCurrency(new Money(12000, Try))), screen.PersonalDebts[0].LeftText);
    }

    [Fact]
    public void Collecting_without_a_plan_suggests_everything_left()
    {
        var screen = NewScreen();
        screen.Receivables[0].PayCommand.Execute(null);

        Assert.Equal(DisplayText.Format(Strings.Debt_CollectLabel, "Friend"), screen.PaymentEditor!.Title);
        Assert.Equal(Number(8000), screen.PaymentEditor.AmountText);
    }

    [Fact]
    public void The_payment_goes_into_the_month_its_date_falls_in()
    {
        var screen = NewScreen();
        screen.PayDebt(_brother.Id);
        var dialog = screen.PaymentEditor!;

        dialog.Date = new DateTime(2026, 7, 3);
        Assert.Equal(DisplayText.Format(Strings.PaymentEditor_Month, DisplayText.MonthLong(new BudgetMonth(2026, 7))), dialog.MonthText);
        dialog.SaveCommand.Execute(null);

        Assert.NotNull(Store.RecordOf(_brother.Id, new BudgetMonth(2026, 7)));
    }

    [Fact]
    public void More_than_what_is_left_is_refused()
    {
        var screen = NewScreen();
        screen.PayDebt(_brother.Id);
        var dialog = screen.PaymentEditor!;

        dialog.AmountText = "12001";

        Assert.Equal(DisplayText.Format(Strings.Debt_AboveLeft, DisplayText.AmountWithCurrency(new Money(12000, Try))), dialog.AmountError);
        Assert.False(dialog.CanSave);
        dialog.AmountText = "0";
        Assert.Equal(Strings.CardEditor_Positive, dialog.AmountError);
    }

    [Fact]
    public void Paying_everything_closes_the_record_and_an_increase_reopens_it()
    {
        var screen = NewScreen();
        screen.PayDebt(_brother.Id);
        screen.PaymentEditor!.AmountText = "12000";
        screen.PaymentEditor.SaveCommand.Execute(null);
        Assert.True(screen.HasNoPersonalDebts);

        Store.AddDebtIncrease(new DebtIncrease(Guid.NewGuid(), _brother.Id, new DateOnly(2026, 6, 11), new Money(1000, Try)));
        screen.Refresh();

        Assert.Single(screen.PersonalDebts);
    }

    [Fact]
    public void Adding_to_a_debt_raises_the_total_and_what_is_left()
    {
        var screen = NewScreen();
        screen.PersonalDebts[0].IncreaseCommand.Execute(null);
        var dialog = screen.IncreaseEditor!;

        Assert.False(dialog.CanSave);
        Assert.Null(dialog.AmountError); // nothing typed yet
        dialog.AmountText = "2500";
        dialog.SaveCommand.Execute(null);

        Assert.Null(screen.IncreaseEditor);
        var increase = Assert.Single(Store.LoadIncreases(_brother.Id));
        Assert.Equal(new DateOnly(2026, 6, 10), increase.Date);
        Assert.Equal(new Money(14500, Try), Store.LoadDebtState(_brother.Id).Left);
    }

    [Fact]
    public void An_increase_must_be_positive()
    {
        var screen = NewScreen();
        screen.IncreaseDebt(_friend.Id);

        screen.IncreaseEditor!.AmountText = "-5";

        Assert.Equal(Strings.CardEditor_Positive, screen.IncreaseEditor.AmountError);
        Assert.False(screen.IncreaseEditor.CanSave);
    }

    [Fact]
    public void Cancel_closes_the_dialog_without_saving()
    {
        var screen = NewScreen();
        screen.PayDebt(_brother.Id);

        screen.PaymentEditor!.CancelCommand.Execute(null);

        Assert.Null(screen.PaymentEditor);
        Assert.False(screen.IsDialogOpen);
        Assert.Null(Store.RecordOf(_brother.Id, new BudgetMonth(2026, 6)));
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test --project tests/HomeCoffer.App.Tests`
Expected: build FAILS — `PaymentEditor`, `PayCommand`, `Strings.Debt_Pay` … do not exist.

- [ ] **Step 3: Add the strings**

Append before `</root>` in `Strings.resx`:

```xml
  <data name="Debt_Pay" xml:space="preserve"><value>Pay</value></data>
  <data name="Debt_Collect" xml:space="preserve"><value>Collect</value></data>
  <data name="Debt_AddToDebt" xml:space="preserve"><value>Add to debt</value></data>
  <data name="Debt_AddToReceivable" xml:space="preserve"><value>Add to receivable</value></data>
  <data name="Debt_PayLabel" xml:space="preserve"><value>Pay {0}</value></data>
  <data name="Debt_CollectLabel" xml:space="preserve"><value>Collect from {0}</value></data>
  <data name="Debt_IncreaseDebtLabel" xml:space="preserve"><value>Add to the debt to {0}</value></data>
  <data name="Debt_IncreaseReceivableLabel" xml:space="preserve"><value>Add to the receivable from {0}</value></data>
  <data name="PaymentEditor_Month" xml:space="preserve"><value>Recorded in {0}.</value></data>
```

Append before `</root>` in `Strings.tr.resx`:

```xml
  <data name="Debt_Pay" xml:space="preserve"><value>Öde</value></data>
  <data name="Debt_Collect" xml:space="preserve"><value>Tahsil et</value></data>
  <data name="Debt_AddToDebt" xml:space="preserve"><value>Borcu artır</value></data>
  <data name="Debt_AddToReceivable" xml:space="preserve"><value>Alacağı artır</value></data>
  <data name="Debt_PayLabel" xml:space="preserve"><value>{0} borcunu öde</value></data>
  <data name="Debt_CollectLabel" xml:space="preserve"><value>{0} alacağını tahsil et</value></data>
  <data name="Debt_IncreaseDebtLabel" xml:space="preserve"><value>{0} borcunu artır</value></data>
  <data name="Debt_IncreaseReceivableLabel" xml:space="preserve"><value>{0} alacağını artır</value></data>
  <data name="PaymentEditor_Month" xml:space="preserve"><value>{0} ayına yazılır.</value></data>
```

- [ ] **Step 4: Write the Pay / Collect dialog**

`src/HomeCoffer.App/ViewModels/DebtPaymentEditorViewModel.cs`:

```csharp
using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Data;
using HomeCoffer.Domain.Debts;
using HomeCoffer.Domain.Monetary;

namespace HomeCoffer.App.ViewModels;

/// <summary>
/// Pay a personal debt or collect a receivable: amount (suggested: the earliest planned month's plan, else all that is
/// left) and date (today). The payment goes into the budget month the date falls in.
/// </summary>
public sealed partial class DebtPaymentEditorViewModel : ObservableObject
{
    private readonly BudgetStore _store;
    private readonly DebtsViewModel _screen;
    private readonly PersonalDebt _debt;
    private readonly Money _left;
    private readonly bool _ready;
    private decimal? _amount;

    public DebtPaymentEditorViewModel(BudgetStore store, DebtsViewModel screen, PersonalDebtId id)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _screen = screen ?? throw new ArgumentNullException(nameof(screen));
        var state = store.LoadDebtState(id);
        _debt = state.Debt;
        _left = state.Left;
        Title = DisplayText.Format(_debt.Direction == DebtDirection.Debt ? Strings.Debt_PayLabel : Strings.Debt_CollectLabel, _debt.Counterparty);
        LeftText = DisplayText.AmountWithCurrency(_left);
        var suggested = DebtPlan.NextPlanned(state, store.Calendar)?.Amount ?? _left;
        AmountText = suggested.Amount.ToString(CultureInfo.CurrentCulture);
        Date = screen.Today.ToDateTime(TimeOnly.MinValue);
        _ready = true;
        Validate();
    }

    public string Title { get; }

    public string LeftText { get; }

    [ObservableProperty] public partial string AmountText { get; set; } = "";
    [ObservableProperty] public partial DateTime? Date { get; set; }
    [ObservableProperty] public partial string MonthText { get; private set; } = "";
    [ObservableProperty] public partial string? AmountError { get; private set; }
    [ObservableProperty] public partial string? SaveError { get; private set; }
    [ObservableProperty] public partial bool CanSave { get; private set; }

    private DateOnly Day => Date is { } date ? DateOnly.FromDateTime(date) : _screen.Today;

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (_ready && e.PropertyName is nameof(AmountText) or nameof(Date))
        {
            Validate();
        }
    }

    [RelayCommand]
    private void Save()
    {
        if (!Validate() || _amount is not { } amount)
        {
            return;
        }

        try
        {
            _store.AddEntry(_debt.Id, _store.Calendar.MonthOf(Day), new Money(amount, _debt.Currency), Day);
            _screen.DebtsChanged();
        }
        catch (InvalidOperationException)
        {
            SaveError = Strings.Editor_SaveFailed;
        }
    }

    [RelayCommand]
    private void Cancel() => _screen.CloseDebtDialog();

    private bool Validate()
    {
        SaveError = null;
        MonthText = DisplayText.Format(Strings.PaymentEditor_Month, DisplayText.MonthLong(_store.Calendar.MonthOf(Day)));
        _amount = InputNumber.ParseDecimal(AmountText, out var bad);
        AmountError = bad ? InputNumber.ErrorFor(AmountText, Strings.CardEditor_NotANumber)
            : _amount is null ? null // no "required" nag before typing
            : _amount <= 0 ? Strings.CardEditor_Positive
            : _amount > _left.Amount ? DisplayText.Format(Strings.Debt_AboveLeft, LeftText)
            : null;
        CanSave = !bad && _amount is not null && AmountError is null;
        return CanSave;
    }
}
```

- [ ] **Step 5: Write the Add-to dialog**

`src/HomeCoffer.App/ViewModels/DebtIncreaseEditorViewModel.cs`:

```csharp
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Data;
using HomeCoffer.Domain.Debts;
using HomeCoffer.Domain.Monetary;

namespace HomeCoffer.App.ViewModels;

/// <summary>Borrowed or lent more: an amount and a date that raise the total and what is left.</summary>
public sealed partial class DebtIncreaseEditorViewModel : ObservableObject
{
    private readonly BudgetStore _store;
    private readonly DebtsViewModel _screen;
    private readonly PersonalDebt _debt;
    private readonly bool _ready;
    private decimal? _amount;

    public DebtIncreaseEditorViewModel(BudgetStore store, DebtsViewModel screen, PersonalDebtId id)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _screen = screen ?? throw new ArgumentNullException(nameof(screen));
        _debt = store.LoadDebt(id);
        Title = DisplayText.Format(
            _debt.Direction == DebtDirection.Debt ? Strings.Debt_IncreaseDebtLabel : Strings.Debt_IncreaseReceivableLabel, _debt.Counterparty);
        Date = screen.Today.ToDateTime(TimeOnly.MinValue);
        _ready = true;
        Validate();
    }

    public string Title { get; }

    [ObservableProperty] public partial string AmountText { get; set; } = "";
    [ObservableProperty] public partial DateTime? Date { get; set; }
    [ObservableProperty] public partial string? AmountError { get; private set; }
    [ObservableProperty] public partial string? SaveError { get; private set; }
    [ObservableProperty] public partial bool CanSave { get; private set; }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (_ready && e.PropertyName is nameof(AmountText) or nameof(Date))
        {
            Validate();
        }
    }

    [RelayCommand]
    private void Save()
    {
        if (!Validate() || _amount is not { } amount)
        {
            return;
        }

        var day = Date is { } date ? DateOnly.FromDateTime(date) : _screen.Today;
        try
        {
            _store.AddDebtIncrease(new DebtIncrease(Guid.NewGuid(), _debt.Id, day, new Money(amount, _debt.Currency)));
            _screen.DebtsChanged();
        }
        catch (InvalidOperationException)
        {
            SaveError = Strings.Editor_SaveFailed;
        }
    }

    [RelayCommand]
    private void Cancel() => _screen.CloseDebtDialog();

    private bool Validate()
    {
        SaveError = null;
        _amount = InputNumber.ParseDecimal(AmountText, out var bad);
        AmountError = bad ? InputNumber.ErrorFor(AmountText, Strings.CardEditor_NotANumber)
            : _amount is <= 0 ? Strings.CardEditor_Positive
            : null;
        CanSave = !bad && _amount > 0;
        return CanSave;
    }
}
```

- [ ] **Step 6: Wire the screen and the box**

In `DebtsViewModel.cs` add:

```csharp
    [ObservableProperty]
    public partial DebtPaymentEditorViewModel? PaymentEditor { get; set; }

    [ObservableProperty]
    public partial DebtIncreaseEditorViewModel? IncreaseEditor { get; set; }

    partial void OnPaymentEditorChanged(DebtPaymentEditorViewModel? value) => OnPropertyChanged(nameof(IsDialogOpen));

    partial void OnIncreaseEditorChanged(DebtIncreaseEditorViewModel? value) => OnPropertyChanged(nameof(IsDialogOpen));

    internal void PayDebt(PersonalDebtId debt) => PaymentEditor = new DebtPaymentEditorViewModel(_store, this, debt);

    internal void IncreaseDebt(PersonalDebtId debt) => IncreaseEditor = new DebtIncreaseEditorViewModel(_store, this, debt);
```

and replace `IsDialogOpen` and `CloseDebtDialog` with:

```csharp
    public bool IsDialogOpen =>
        Editor is not null || StatementEditor is not null || DebtEditor is not null || PaymentEditor is not null || IncreaseEditor is not null;
```

```csharp
    /// <summary>Closes whichever personal debt dialog is open.</summary>
    internal void CloseDebtDialog()
    {
        DebtEditor = null;
        PaymentEditor = null;
        IncreaseEditor = null;
    }
```

In `PersonalDebtBoxViewModel.cs`, at the end of the constructor add:

```csharp
        var isDebt = debt.Direction == DebtDirection.Debt;
        PayText = isDebt ? Strings.Debt_Pay : Strings.Debt_Collect;
        PayLabel = DisplayText.Format(isDebt ? Strings.Debt_PayLabel : Strings.Debt_CollectLabel, debt.Counterparty);
        PayCommand = new RelayCommand(() => screen.PayDebt(debt.Id));
        IncreaseText = isDebt ? Strings.Debt_AddToDebt : Strings.Debt_AddToReceivable;
        IncreaseLabel = DisplayText.Format(isDebt ? Strings.Debt_IncreaseDebtLabel : Strings.Debt_IncreaseReceivableLabel, debt.Counterparty);
        IncreaseCommand = new RelayCommand(() => screen.IncreaseDebt(debt.Id));
```

and the properties:

```csharp
    /// <summary>"Pay" for a debt, "Collect" for a receivable.</summary>
    public string PayText { get; }

    public string PayLabel { get; }

    public IRelayCommand PayCommand { get; }

    /// <summary>"Add to debt" or "Add to receivable".</summary>
    public string IncreaseText { get; }

    public string IncreaseLabel { get; }

    public IRelayCommand IncreaseCommand { get; }
```

- [ ] **Step 7: Add the buttons and the dialogs to the view**

In `DebtsView.axaml`, in the `PersonalDebtBox` template, replace the `DebtActions` panel's content with:

```xml
              <Button Content="{Binding PayText}" Command="{Binding PayCommand}" AutomationProperties.Name="{Binding PayLabel}"
                      Background="#1E3A5F" Foreground="White" />
              <Button Content="{Binding IncreaseText}" Command="{Binding IncreaseCommand}" AutomationProperties.Name="{Binding IncreaseLabel}" />
              <Button Content="{x:Static res:Strings.Card_Edit}" Command="{Binding EditCommand}"
                      AutomationProperties.Name="{Binding EditLabel}" />
```

After the debt dialog's `</ContentControl>`, add:

```xml
    <!-- Pay / Collect dialog (modal) -->
    <ContentControl Content="{Binding PaymentEditor}">
      <ContentControl.ContentTemplate>
        <DataTemplate x:DataType="vm:DebtPaymentEditorViewModel">
          <Border Background="#73111827">
            <Border Background="White" CornerRadius="14" MaxWidth="480" Margin="16" Padding="20" VerticalAlignment="Center"
                    BoxShadow="0 20 50 0 #40000000">
              <StackPanel Spacing="14">
                <Grid ColumnDefinitions="*,Auto">
                  <TextBlock Text="{Binding Title}" FontSize="18" FontWeight="Bold" Foreground="#111827" TextWrapping="Wrap" />
                  <Button Grid.Column="1" Content="✕" Width="44" Height="44" Background="Transparent" Command="{Binding CancelCommand}"
                          AutomationProperties.Name="{x:Static res:Strings.Modal_Close}" HotKey="Escape" />
                </Grid>
                <StackPanel Spacing="2">
                  <TextBlock Classes="caption" Text="{x:Static res:Strings.Modal_Left}" />
                  <TextBlock Text="{Binding LeftText}" FontWeight="SemiBold" />
                </StackPanel>
                <StackPanel Spacing="4">
                  <TextBlock Classes="fieldLabel" Text="{x:Static res:Strings.Modal_Amount}" />
                  <TextBox Text="{Binding AmountText}" AutomationProperties.Name="{x:Static res:Strings.Modal_Amount}"
                           AttachedToVisualTree="OnFirstFieldAttached" />
                  <TextBlock Classes="fieldError" Text="{Binding AmountError}" IsVisible="{Binding AmountError, Converter={x:Static ObjectConverters.IsNotNull}}" />
                </StackPanel>
                <StackPanel Spacing="4">
                  <TextBlock Classes="fieldLabel" Text="{x:Static res:Strings.Modal_Date}" />
                  <CalendarDatePicker SelectedDate="{Binding Date}" HorizontalAlignment="Stretch" AutomationProperties.Name="{x:Static res:Strings.Modal_Date}" />
                  <TextBlock Classes="caption" Text="{Binding MonthText}" />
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

    <!-- Add to debt / receivable dialog (modal) -->
    <ContentControl Content="{Binding IncreaseEditor}">
      <ContentControl.ContentTemplate>
        <DataTemplate x:DataType="vm:DebtIncreaseEditorViewModel">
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
                  <TextBlock Classes="fieldLabel" Text="{x:Static res:Strings.Modal_Amount}" />
                  <TextBox Text="{Binding AmountText}" AutomationProperties.Name="{x:Static res:Strings.Modal_Amount}"
                           AttachedToVisualTree="OnFirstFieldAttached" />
                  <TextBlock Classes="fieldError" Text="{Binding AmountError}" IsVisible="{Binding AmountError, Converter={x:Static ObjectConverters.IsNotNull}}" />
                </StackPanel>
                <StackPanel Spacing="4">
                  <TextBlock Classes="fieldLabel" Text="{x:Static res:Strings.Modal_Date}" />
                  <CalendarDatePicker SelectedDate="{Binding Date}" HorizontalAlignment="Stretch" AutomationProperties.Name="{x:Static res:Strings.Modal_Date}" />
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

- [ ] **Step 8: Run the tests to verify they pass**

Run: `dotnet build HomeCoffer.slnx && dotnet test --project tests/HomeCoffer.App.Tests`
Expected: build succeeds with no warnings; tests PASS.

- [ ] **Step 9: Commit**

```bash
git add src/HomeCoffer.App tests/HomeCoffer.App.Tests/DebtPaymentDialogTests.cs
git commit -m "Pay, collect and add to personal debts from the Debts screen"
```

---

### Task 10: Screen switching and demo data

**Files:**
- Modify: `src/HomeCoffer.App/Demo/DemoData.cs`
- Test: `tests/HomeCoffer.App.Tests/ShellTests.cs`

**Interfaces:**
- Consumes: Task 5 (`AddDebt`, `LoadDebtStates`), Task 6 (`AddEntry` on debt lines), Task 7 (`QuickRealizeDebt`, debt rows), Task 9 (`PayDebt`, `PaymentEditor`), `DueDays.In`, the existing `ShellViewModel` (it already rebuilds the grid when showing payment tracking and refreshes Debts when showing Debts).
- Produces: demo data with one personal debt ("Brother" / "Kardeşim": monthly plan, paid every past month of the year, the last one partly) and one receivable ("Friend" / "Arkadaşım": due date in two months, no payment).

- [ ] **Step 1: Write the failing tests**

Add to `tests/HomeCoffer.App.Tests/ShellTests.cs` (add `using HomeCoffer.Domain.Debts;` and `using HomeCoffer.App.Formatting;` and `using HomeCoffer.App.Resources;` at the top):

```csharp
    private PersonalDebt AddBrother(Money? monthly = null)
    {
        var debt = new PersonalDebt(PersonalDebtId.New(), DebtDirection.Debt, "Brother", Try, new Money(12000, Try), new Money(12000, Try),
            new BudgetMonth(2026, 6)) { MonthlyAmount = monthly, PaymentDay = monthly is null ? null : 15 };
        Store.AddDebt(debt);
        return debt;
    }

    [Fact]
    public void A_payment_on_debts_shows_in_the_grid_when_switching_back()
    {
        var debt = AddBrother();
        var shell = new ShellViewModel(Store, Time);
        shell.ShowDebtsCommand.Execute(null);

        shell.Debts.PayDebt(debt.Id);
        shell.Debts.PaymentEditor!.SaveCommand.Execute(null);
        shell.ShowPaymentTrackingCommand.Execute(null);

        var row = shell.PaymentTracking.Rows.OfType<LineRowViewModel>().Single(r => r.Label == "Brother");
        Assert.True(row.Cells[5].IsRealized);
    }

    [Fact]
    public void A_payment_in_the_grid_shows_on_debts_when_switching()
    {
        var debt = AddBrother(new Money(5000, Try));
        var shell = new ShellViewModel(Store, Time);

        shell.PaymentTracking.QuickRealizeDebt(debt.Id, new BudgetMonth(2026, 6));
        shell.ShowDebtsCommand.Execute(null);

        Assert.Equal(DisplayText.Format(Strings.Debt_LeftOfTotal, DisplayText.AmountWithCurrency(new Money(7000, Try)),
            DisplayText.AmountWithCurrency(new Money(12000, Try))), shell.Debts.PersonalDebts[0].LeftText);
    }

    [Fact]
    public void Opening_a_debt_row_header_shows_debts()
    {
        AddBrother(new Money(5000, Try));
        var shell = new ShellViewModel(Store, Time);

        shell.PaymentTracking.Rows.OfType<LineRowViewModel>().Single(r => r.Label == "Brother").EditCommand!.Execute(null);

        Assert.Same(shell.Debts, shell.Current);
    }

    [Fact]
    public void Switching_is_ignored_while_a_debt_dialog_is_open()
    {
        var debt = AddBrother();
        var shell = new ShellViewModel(Store, Time);
        shell.ShowDebtsCommand.Execute(null);
        shell.Debts.PayDebt(debt.Id);

        shell.ShowPaymentTrackingCommand.Execute(null);

        Assert.Same(shell.Debts, shell.Current);
    }

    [Fact]
    public void Demo_data_includes_a_personal_debt_and_a_receivable()
    {
        using var database = BudgetDatabase.OpenInMemory();
        var store = new BudgetStore(database, TimeProvider.System);

        DemoData.Seed(store, new DateOnly(2026, 6, 10));

        var states = store.LoadDebtStates();
        var debt = Assert.Single(states, s => s.Debt.Direction == DebtDirection.Debt);
        var receivable = Assert.Single(states, s => s.Debt.Direction == DebtDirection.Receivable);
        Assert.True(debt.Debt.HasMonthlyPlan);
        Assert.Equal(5, debt.Records.Count); // January–May
        Assert.True(debt.Left.Amount > 0);
        Assert.NotNull(receivable.Debt.DueDate);
        Assert.Empty(receivable.Records);
    }
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test --project tests/HomeCoffer.App.Tests`
Expected: the four switching tests PASS already (the shell refreshes both screens) — that is fine, they pin the behaviour; `Demo_data_includes_a_personal_debt_and_a_receivable` FAILS (no debts seeded).

- [ ] **Step 3: Seed one debt and one receivable**

In `src/HomeCoffer.App/Demo/DemoData.cs` add `using HomeCoffer.Domain.Debts;` and, at the end of `Seed` (after the card loop), add:

```csharp
        // A debt to a relative paid back monthly (last month only partly) and money lent to a friend, due in two months.
        var brother = new PersonalDebt(PersonalDebtId.New(), DebtDirection.Debt, N("Brother", "Kardeşim"), lira, TL(60000), TL(60000), first)
        {
            MonthlyAmount = TL(5000), PaymentDay = 10, Note = N("For the car", "Araba için"),
        };
        store.AddDebt(brother);
        for (var month = first; month < current; month = month.Next())
        {
            var amount = month == current.Previous() ? TL(3000) : TL(5000);
            store.AddEntry(brother.Id, month, amount, DueDays.In(10, month, calendar));
        }

        var friend = new PersonalDebt(PersonalDebtId.New(), DebtDirection.Receivable, N("Friend", "Arkadaşım"), lira, TL(8000), TL(8000), current)
        {
            DueDate = calendar.RangeOf(current.AddMonths(2)).Start.AddDays(19),
        };
        store.AddDebt(friend);
```

(12 monthly payments of 5,000 at most is 60,000, so a payment never exceeds what is left.)

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test --project tests/HomeCoffer.App.Tests`
Expected: PASS.

- [ ] **Step 5: Commit**

```bash
git add src/HomeCoffer.App/Demo/DemoData.cs tests/HomeCoffer.App.Tests/ShellTests.cs
git commit -m "Seed a personal debt and a receivable in the demo data"
```

---

### Task 11: Spec touch-ups and full verification

**Files:**
- Modify: `docs/superpowers/specs/2026-12-03-personal-debts-design.md`

**Interfaces:**
- Consumes: everything above.
- Produces: the spec matches what was built.

- [ ] **Step 1: Record the agreed deviations in the spec**

In `docs/superpowers/specs/2026-12-03-personal-debts-design.md`:

1. Change the status line to `Date: 2026-12-03 · Status: approved; implemented (see "Changes during implementation")`.
2. Append at the end:

```markdown
## Changes during implementation

- In Turkish the increase actions are "Borcu artır" / "Alacağı artır", and the add buttons "+ Kişisel borç ekle" /
  "+ Alacak ekle", so increasing a debt cannot be confused with adding a new one. English is unchanged.
- "Remaining at start" may be left blank in the dialog: it then equals the total.
- Changing the monthly amount or the payment day of an existing record starts its plan again from the next payment
  day (the start month is recomputed); other edits keep the start month. `UpdateDebt` stores the start month it is
  given.
- The store exposes `LoadDebtState(id)` / `LoadDebtStates()` (a `DebtState` carries the total, what is left, what was
  paid and the realized cells) instead of a separate `LeftOf`.
- Cards and personal debts share one due-day rule (`DueDays`, in Scheduling).
- `AddEntry` refuses an amount of zero or less on a personal debt line; a refund is entered by undoing the payment.
- The grid row of a record shows what is left under its name; the Pay / Collect dialog says which month the payment is
  recorded in.
```

- [ ] **Step 2: Run the full verification**

Run: `dotnet build HomeCoffer.slnx -c Release && dotnet test --solution HomeCoffer.slnx -c Release --no-build`
Expected: build succeeds with 0 warnings; every test passes (Domain, Data, App).

- [ ] **Step 3: Commit**

```bash
git add docs/superpowers/specs/2026-12-03-personal-debts-design.md
git commit -m "Record the implementation changes in the personal debts design"
```

---

## Manual checklist (for the user, after merge-ready)

Back up `~/.local/share/HomeCoffer/homecoffer.db` first: the first start migrates it to schema version 3 (two new
tables; nothing existing changes).

1. Start the app; payment tracking opens as before; existing items, cards and payments are unchanged.
2. Debts → PERSONAL DEBTS → "+ Add debt": a person, total 12000, monthly 5000, payment day 15 → a box "12,000 left of
   12,000", "5,000 monthly · next …".
3. Pay: the amount is suggested (5000), today's date; try 20000 → "… left; more cannot be entered."; save 5000 → the
   box shows 7,000 left and the progress bar moves.
4. "Add to debt" 1000 → 8,000 left of 13,000; Edit → the increase is listed and can be deleted.
5. RECEIVABLES → "+ Add receivable" with only a due date → "Due …".
6. Payment tracking → ASSET, DEBT AND RECEIVABLE MOVEMENTS after CARD PAYMENTS, grey heading, "Not included in the
   totals", subgroups "Personal debt payments" and "Receivable collections"; the totals did not change.
7. Click a debt cell: Left, plan, entries; enter more than what is left → refused; Undo → reopens; Space on a planned
   cell pays its plan; click the row name → Debts screen.
8. Pay the rest → the box leaves the Debts screen; its payments stay in the grid.
9. Turkish UI: "+ Kişisel borç ekle", "Borcu artır", "Öde", "Tahsil et"; "4,25" accepted, "4.25" refused with the hint.
10. Edit a debt with payments: the currency is locked and Delete is replaced by the explanation.
