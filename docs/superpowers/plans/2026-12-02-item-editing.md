# Item Adding and Editing Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Let users add, edit, end and delete payment tracking items (and create a group while doing so) from an overlay dialog on the payment tracking screen.

**Architecture:** The domain gets `ItemDraft` (form values → validated `Item`, all frequency-dependent rules) and `ItemRules` (delete / lock / group compatibility checks). `BudgetStore` gets `HasRealizedCells`, `UpdateItem`, `DeleteItem` and enforces the same rules on every write. The app gets a currency catalog, an `ItemEditorViewModel`, and an overlay in `PaymentTrackingView` opened from "+ Add item" on section headings and from item row headers.

**Tech Stack:** .NET 10, C# latest, Avalonia 12.2 (`AutoCompleteBox`, `NumericUpDown`, `CalendarDatePicker`), CommunityToolkit.Mvvm 8.4 (partial-property `[ObservableProperty]`), `Microsoft.Data.Sqlite`, xunit v3.

**Spec:** `docs/superpowers/specs/2026-12-02-item-editing-design.md`

## Global Constraints

- Everything in the repo is English: code, comments, commit messages, docs. UI text goes in `Strings.resx` (English) **and** `Strings.tr.resx` (Turkish); never hard-code UI text.
- No new package dependencies. Currency names come from .NET `RegionInfo`.
- `TreatWarningsAsErrors` and `AnalysisLevel=latest-recommended` are on: the build must be warning-free.
- `HomeCoffer.Domain` references nothing else and does no I/O.
- No schema change, no new migration.
- Every store write runs in one transaction: one `change_log` row plus the state change, or nothing. A refused write throws **before** anything is written.
- Commits: imperative English subject, no type prefix (e.g. "Add item drafts with validation"), ending with the line `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.
- Test names are sentences with underscores (`Update_refuses_a_currency_change_after_realization`).
- Run all tests: `dotnet test --solution HomeCoffer.slnx`. One project: `dotnet test --project tests/HomeCoffer.Data.Tests`.
- Work on branch `item-editing` (already created; the spec is committed there).

## Deviations from the spec (decided while planning)

- **Duplicate group names** are checked among groups with the same parent **and the same kind** (income and expense groups sit in different sections, so they are not siblings on screen).
- **Due field** is a list whose options depend on frequency (month-based: none / day of month; one-time: none / date; weekly and biweekly: the field is hidden), as in the design canvas.
- **App tests:** the spec said "tried by hand". View models are also covered by a new `tests/HomeCoffer.App.Tests` project (plain xunit, no Avalonia platform needed); the view itself is still checked by hand.
- **Cell details overlay** moves from `IsVisible` to a `ContentControl`, like the new editor overlay, so a hidden dialog's Esc hot key cannot fire while the other dialog is open.
- The existing test `A_failed_write_changes_neither_the_data_nor_the_log` used an unknown group to make SQLite fail; the new group check now refuses that before writing, so the test uses a duplicate id instead (still a failure inside the transaction).

## File Map

| File | Change | Responsibility |
|---|---|---|
| `src/HomeCoffer.Domain/Tracking/ItemDraft.cs` | create | form values, validation, `Item` ⇄ draft |
| `src/HomeCoffer.Domain/Tracking/ItemRules.cs` | create | delete / lock / group compatibility / group name checks |
| `tests/HomeCoffer.Domain.Tests/Tracking/ItemDraftTests.cs` | create | |
| `tests/HomeCoffer.Domain.Tests/Tracking/ItemRulesTests.cs` | create | |
| `src/HomeCoffer.Data/BudgetStore.cs` | modify | `HasRealizedCells`, `UpdateItem`, `DeleteItem`, group checks, shared item payload/binding |
| `tests/HomeCoffer.Data.Tests/ItemEditingStorageTests.cs` | create | |
| `tests/HomeCoffer.Data.Tests/ItemStorageTests.cs` | modify | failed-write test uses a duplicate id |
| `src/HomeCoffer.App/Formatting/CurrencyCatalog.cs` | create | ISO currency list, ordering, default, lookup |
| `src/HomeCoffer.App/HomeCoffer.App.csproj` | modify | `InternalsVisibleTo` for tests |
| `tests/HomeCoffer.App.Tests/*` | create | test project, fixture, catalog/editor/screen tests |
| `HomeCoffer.slnx` | modify | add the App test project |
| `src/HomeCoffer.App/ViewModels/EditorOptions.cs` | create | option records for the editor's lists |
| `src/HomeCoffer.App/ViewModels/ItemEditorViewModel.cs` | create | the editor dialog |
| `src/HomeCoffer.App/ViewModels/PaymentTrackingViewModel.cs` | modify | `Editor`, `Notice`, open/close/saved/deleted, section add commands |
| `src/HomeCoffer.App/ViewModels/LineRowViewModel.cs` | modify | `IsItem`, `EditCommand`, `EditLabel` |
| `src/HomeCoffer.App/Resources/Strings.resx`, `Strings.tr.resx` | modify | new UI text |
| `src/HomeCoffer.App/Views/PaymentTrackingView.axaml` | modify | add buttons, clickable row header, notice, editor overlay |

---

### Task 1: Item drafts and item rules (domain)

**Files:**
- Create: `src/HomeCoffer.Domain/Tracking/ItemDraft.cs`
- Create: `src/HomeCoffer.Domain/Tracking/ItemRules.cs`
- Test: `tests/HomeCoffer.Domain.Tests/Tracking/ItemDraftTests.cs`
- Test: `tests/HomeCoffer.Domain.Tests/Tracking/ItemRulesTests.cs`

**Interfaces:**
- Consumes: `Item`, `Group`, `Schedule` (`StartMonth`, `StartDate`, `DueDayOfMonth`, `OneTimeDueDate`, `End`, `Frequency`), `ScheduleEnd`, `PeriodCalendar` (`MonthOf`, `RangeOf`).
- Produces:
  - `enum DueKind { None, DayOfMonth, Date }`, `enum EndKind { Never, OnDate, AfterOccurrences }`
  - `enum DraftField { Name, PlannedAmount, Due, End }`, `enum DraftProblem { Required, MustBePositive, OutOfRange, OutsideStartMonth, BeforeStart }`
  - `readonly record struct DraftError(DraftField Field, DraftProblem Problem)`
  - `sealed record ItemDraft` with init properties `Name, Kind, Currency, Group, Frequency, PlannedAmount (decimal?), StartMonth, StartDate, Due, DueDay (int?), DueDate (DateOnly?), End, EndDate (DateOnly?), EndCount (int?)`; `static ItemDraft New(ItemKind, Currency, DateOnly today, PeriodCalendar)`; `static ItemDraft FromItem(Item, PeriodCalendar)`; `IReadOnlyList<DraftError> Validate(PeriodCalendar)`; `Item ToItem(ItemId, PeriodCalendar)`.
  - `static class ItemRules`: `bool CanDelete(bool hasRealizedCells)`, `bool KindAndCurrencyLocked(bool hasRealizedCells)`, `bool Fits(ItemKind, Currency, Group)`, `IEnumerable<Group> CompatibleGroups(ItemKind, Currency, IEnumerable<Group>)`, `bool IsGroupNameTaken(string name, ItemKind kind, GroupId? parent, IEnumerable<Group> groups)`.

- [ ] **Step 1: Write the failing draft tests**

`tests/HomeCoffer.Domain.Tests/Tracking/ItemDraftTests.cs`:

```csharp
using HomeCoffer.Domain.Scheduling;
using HomeCoffer.Domain.Tracking;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Tracking;

public sealed class ItemDraftTests
{
    private static readonly GroupId Bills = GroupId.New();

    private static readonly Schedule[] Schedules =
    [
        Schedule.OneTime(M(2026, 9)),
        Schedule.OneTime(M(2026, 9), D(2026, 9, 14)),
        Schedule.MonthBased(Frequency.Monthly, M(2025, 1), 5, ScheduleEnd.Never),
        Schedule.MonthBased(Frequency.EveryTwoMonths, M(2026, 1), null, ScheduleEnd.Never),
        Schedule.MonthBased(Frequency.Quarterly, M(2026, 2), 31, ScheduleEnd.OnDate(D(2027, 12, 31))),
        Schedule.MonthBased(Frequency.SemiAnnual, M(2026, 3), 1, ScheduleEnd.AfterOccurrences(4)),
        Schedule.MonthBased(Frequency.Yearly, M(2026, 4), 15, ScheduleEnd.Never),
        Schedule.DayBased(Frequency.Weekly, D(2026, 1, 5), ScheduleEnd.Never),
        Schedule.DayBased(Frequency.Biweekly, D(2026, 1, 9), ScheduleEnd.AfterOccurrences(10)),
    ];

    // A plain loop instead of a theory: Schedule is not xunit-serializable, and the analyzer warning would fail the build.
    [Fact]
    public void Every_schedule_shape_survives_a_round_trip_through_a_draft()
    {
        foreach (var schedule in Schedules)
        {
            var item = new Item(ItemId.New(), "Rent", ItemKind.Expense, Try, TL(15000), schedule) { Group = Bills };

            var draft = ItemDraft.FromItem(item, Calendar);

            Assert.Empty(draft.Validate(Calendar));
            Assert.Equal(item, draft.ToItem(item.Id, Calendar));
        }
    }

    [Fact]
    public void A_new_draft_is_monthly_from_the_current_month_with_no_end()
    {
        var draft = ItemDraft.New(ItemKind.Income, Usd, D(2026, 6, 10), Calendar);

        Assert.Equal(ItemKind.Income, draft.Kind);
        Assert.Equal(Usd, draft.Currency);
        Assert.Equal(Frequency.Monthly, draft.Frequency);
        Assert.Equal(M(2026, 6), draft.StartMonth);
        Assert.Equal(D(2026, 6, 10), draft.StartDate);
        Assert.Equal(DueKind.None, draft.Due);
        Assert.Equal(EndKind.Never, draft.End);
    }

    [Fact]
    public void Name_is_required_and_trimmed()
    {
        var draft = Valid() with { Name = "   " };
        Assert.Contains(new DraftError(DraftField.Name, DraftProblem.Required), draft.Validate(Calendar));

        var item = (Valid() with { Name = "  Rent " }).ToItem(ItemId.New(), Calendar);
        Assert.Equal("Rent", item.Name);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void Planned_amount_must_be_positive(int amount)
    {
        var draft = Valid() with { PlannedAmount = amount };

        Assert.Equal([new DraftError(DraftField.PlannedAmount, DraftProblem.MustBePositive)], draft.Validate(Calendar));
    }

    [Fact]
    public void Planned_amount_is_optional()
    {
        var item = (Valid() with { PlannedAmount = null }).ToItem(ItemId.New(), Calendar);

        Assert.Null(item.PlannedAmount);
    }

    [Theory]
    [InlineData(null, DraftProblem.Required)]
    [InlineData(0, DraftProblem.OutOfRange)]
    [InlineData(32, DraftProblem.OutOfRange)]
    public void A_day_of_month_due_needs_a_day_from_1_to_31(int? day, DraftProblem problem)
    {
        var draft = Valid() with { Due = DueKind.DayOfMonth, DueDay = day };

        Assert.Equal([new DraftError(DraftField.Due, problem)], draft.Validate(Calendar));
    }

    [Fact]
    public void A_one_time_due_date_must_fall_in_its_month()
    {
        var draft = Valid() with { Frequency = Frequency.OneTime, StartMonth = M(2026, 9), Due = DueKind.Date, DueDate = D(2026, 10, 1) };

        Assert.Equal([new DraftError(DraftField.Due, DraftProblem.OutsideStartMonth)], draft.Validate(Calendar));
    }

    [Fact]
    public void A_one_time_date_due_is_required_once_chosen()
    {
        var draft = Valid() with { Frequency = Frequency.OneTime, Due = DueKind.Date, DueDate = null };

        Assert.Equal([new DraftError(DraftField.Due, DraftProblem.Required)], draft.Validate(Calendar));
    }

    [Fact]
    public void Due_settings_that_do_not_apply_to_the_frequency_are_ignored()
    {
        var weekly = Valid() with { Frequency = Frequency.Weekly, StartDate = D(2026, 1, 5), Due = DueKind.DayOfMonth, DueDay = 99 };
        var monthlyWithDate = Valid() with { Due = DueKind.Date, DueDate = null };

        Assert.Empty(weekly.Validate(Calendar));
        Assert.Empty(monthlyWithDate.Validate(Calendar));
        Assert.Null(monthlyWithDate.ToItem(ItemId.New(), Calendar).Schedule.DueDayOfMonth);
    }

    [Fact]
    public void An_end_date_is_required_and_not_before_the_start()
    {
        var missing = Valid() with { End = EndKind.OnDate, EndDate = null };
        var early = Valid() with { StartMonth = M(2026, 3), End = EndKind.OnDate, EndDate = D(2026, 2, 28) };
        var weeklyEarly = Valid() with { Frequency = Frequency.Weekly, StartDate = D(2026, 3, 10), End = EndKind.OnDate, EndDate = D(2026, 3, 9) };

        Assert.Equal([new DraftError(DraftField.End, DraftProblem.Required)], missing.Validate(Calendar));
        Assert.Equal([new DraftError(DraftField.End, DraftProblem.BeforeStart)], early.Validate(Calendar));
        Assert.Equal([new DraftError(DraftField.End, DraftProblem.BeforeStart)], weeklyEarly.Validate(Calendar));
    }

    [Theory]
    [InlineData(null, DraftProblem.Required)]
    [InlineData(0, DraftProblem.MustBePositive)]
    public void An_occurrence_count_is_required_and_at_least_one(int? count, DraftProblem problem)
    {
        var draft = Valid() with { End = EndKind.AfterOccurrences, EndCount = count };

        Assert.Equal([new DraftError(DraftField.End, problem)], draft.Validate(Calendar));
    }

    [Fact]
    public void One_time_items_ignore_the_end()
    {
        var draft = Valid() with { Frequency = Frequency.OneTime, End = EndKind.AfterOccurrences, EndCount = null };

        Assert.Empty(draft.Validate(Calendar));
        Assert.Equal(ScheduleEnd.Never, draft.ToItem(ItemId.New(), Calendar).Schedule.End);
    }

    [Fact]
    public void An_invalid_draft_cannot_become_an_item() =>
        Assert.Throws<InvalidOperationException>(() => (Valid() with { Name = "" }).ToItem(ItemId.New(), Calendar));

    private static ItemDraft Valid() =>
        ItemDraft.New(ItemKind.Expense, Try, D(2026, 1, 15), Calendar) with { Name = "Rent", PlannedAmount = 15000 };
}
```

- [ ] **Step 2: Write the failing rules tests**

`tests/HomeCoffer.Domain.Tests/Tracking/ItemRulesTests.cs`:

```csharp
using HomeCoffer.Domain.Tracking;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Tracking;

public sealed class ItemRulesTests
{
    private static readonly Group Home = new(GroupId.New(), "Home", ItemKind.Expense, Try, Parent: null);
    private static readonly Group Bills = new(GroupId.New(), "Bills", ItemKind.Expense, Try, Parent: Home.Id);
    private static readonly Group Subscriptions = new(GroupId.New(), "Subscriptions", ItemKind.Expense, Usd, Parent: null);
    private static readonly Group Work = new(GroupId.New(), "Work", ItemKind.Income, Try, Parent: null);
    private static readonly Group[] All = [Home, Bills, Subscriptions, Work];

    [Fact]
    public void Only_items_without_realized_cells_can_be_deleted()
    {
        Assert.True(ItemRules.CanDelete(hasRealizedCells: false));
        Assert.False(ItemRules.CanDelete(hasRealizedCells: true));
    }

    [Fact]
    public void Kind_and_currency_lock_once_a_cell_is_realized()
    {
        Assert.False(ItemRules.KindAndCurrencyLocked(hasRealizedCells: false));
        Assert.True(ItemRules.KindAndCurrencyLocked(hasRealizedCells: true));
    }

    [Fact]
    public void Compatible_groups_share_the_kind_and_currency()
    {
        Assert.Equal([Home, Bills], ItemRules.CompatibleGroups(ItemKind.Expense, Try, All));
        Assert.Equal([Subscriptions], ItemRules.CompatibleGroups(ItemKind.Expense, Usd, All));
        Assert.Equal([Work], ItemRules.CompatibleGroups(ItemKind.Income, Try, All));
    }

    [Fact]
    public void A_group_fits_only_its_own_kind_and_currency()
    {
        Assert.True(ItemRules.Fits(ItemKind.Expense, Try, Bills));
        Assert.False(ItemRules.Fits(ItemKind.Income, Try, Bills));
        Assert.False(ItemRules.Fits(ItemKind.Expense, Usd, Bills));
    }

    [Fact]
    public void A_group_name_is_taken_by_a_sibling_ignoring_case_and_spaces()
    {
        Assert.True(ItemRules.IsGroupNameTaken(" bills ", ItemKind.Expense, Home.Id, All));
        Assert.False(ItemRules.IsGroupNameTaken("Bills", ItemKind.Expense, parent: null, All));
        Assert.False(ItemRules.IsGroupNameTaken("Home", ItemKind.Income, parent: null, All));
        Assert.True(ItemRules.IsGroupNameTaken("HOME", ItemKind.Expense, parent: null, All));
    }
}
```

- [ ] **Step 3: Run the tests to verify they fail**

Run: `dotnet test --project tests/HomeCoffer.Domain.Tests`
Expected: build FAILS: `ItemDraft`, `ItemRules`, `DueKind`, `EndKind`, `DraftError` … not found.

- [ ] **Step 4: Implement `ItemDraft`**

`src/HomeCoffer.Domain/Tracking/ItemDraft.cs`:

```csharp
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Scheduling;

namespace HomeCoffer.Domain.Tracking;

/// <summary>How a planned entry's due date is given.</summary>
public enum DueKind
{
    None,

    /// <summary>A day of the month (1–31), for month-based items.</summary>
    DayOfMonth,

    /// <summary>A date inside the item's month, for one-time items.</summary>
    Date,
}

/// <summary>How a repeating item ends.</summary>
public enum EndKind
{
    Never,
    OnDate,
    AfterOccurrences,
}

public enum DraftField
{
    Name,
    PlannedAmount,
    Due,
    End,
}

public enum DraftProblem
{
    Required,
    MustBePositive,
    OutOfRange,
    OutsideStartMonth,
    BeforeStart,
}

public readonly record struct DraftError(DraftField Field, DraftProblem Problem);

/// <summary>
/// The values of the item dialog as entered. Settings that do not apply to the frequency are kept (so switching
/// frequency back and forth loses nothing) but ignored: weekly and biweekly items have no due field, one-time items
/// have no end, a day-of-month due applies only to month-based items and a due date only to one-time items.
/// </summary>
public sealed record ItemDraft
{
    public string Name { get; init; } = "";

    public ItemKind Kind { get; init; }

    public Currency Currency { get; init; }

    public GroupId? Group { get; init; }

    public Frequency Frequency { get; init; } = Frequency.Monthly;

    public decimal? PlannedAmount { get; init; }

    /// <summary>Start of month-based items; the month of one-time items.</summary>
    public BudgetMonth StartMonth { get; init; }

    /// <summary>First date of weekly and biweekly items.</summary>
    public DateOnly StartDate { get; init; }

    public DueKind Due { get; init; }

    public int? DueDay { get; init; }

    public DateOnly? DueDate { get; init; }

    public EndKind End { get; init; }

    public DateOnly? EndDate { get; init; }

    public int? EndCount { get; init; }

    private bool IsOneTime => Frequency == Frequency.OneTime;

    private bool IsDayBased => Frequency is Frequency.Weekly or Frequency.Biweekly;

    private DueKind EffectiveDue => Due switch
    {
        DueKind.DayOfMonth when !IsOneTime && !IsDayBased => DueKind.DayOfMonth,
        DueKind.Date when IsOneTime => DueKind.Date,
        _ => DueKind.None,
    };

    private EndKind EffectiveEnd => IsOneTime ? EndKind.Never : End;

    /// <summary>A blank monthly item starting this month, with no due date and no end.</summary>
    public static ItemDraft New(ItemKind kind, Currency currency, DateOnly today, PeriodCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(calendar);
        return new ItemDraft { Kind = kind, Currency = currency, StartMonth = calendar.MonthOf(today), StartDate = today };
    }

    public static ItemDraft FromItem(Item item, PeriodCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(calendar);
        var schedule = item.Schedule;
        var startMonth = schedule.StartMonth ?? calendar.MonthOf(schedule.StartDate!.Value);
        return new ItemDraft
        {
            Name = item.Name,
            Kind = item.Kind,
            Currency = item.Currency,
            Group = item.Group,
            Frequency = schedule.Frequency,
            PlannedAmount = item.PlannedAmount?.Amount,
            StartMonth = startMonth,
            StartDate = schedule.StartDate ?? calendar.RangeOf(startMonth).Start,
            Due = schedule.DueDayOfMonth is not null ? DueKind.DayOfMonth
                : schedule.OneTimeDueDate is not null ? DueKind.Date
                : DueKind.None,
            DueDay = schedule.DueDayOfMonth,
            DueDate = schedule.OneTimeDueDate,
            End = schedule.End switch
            {
                ScheduleEnd.EndsOnDate => EndKind.OnDate,
                ScheduleEnd.EndsAfterOccurrences => EndKind.AfterOccurrences,
                _ => EndKind.Never,
            },
            EndDate = (schedule.End as ScheduleEnd.EndsOnDate)?.LastDay,
            EndCount = (schedule.End as ScheduleEnd.EndsAfterOccurrences)?.Count,
        };
    }

    /// <summary>Every problem of the draft, at most one per field. Empty when it can become an item.</summary>
    public IReadOnlyList<DraftError> Validate(PeriodCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(calendar);
        var errors = new List<DraftError>();
        if (string.IsNullOrWhiteSpace(Name))
        {
            errors.Add(new DraftError(DraftField.Name, DraftProblem.Required));
        }

        if (PlannedAmount is { } amount && amount <= 0)
        {
            errors.Add(new DraftError(DraftField.PlannedAmount, DraftProblem.MustBePositive));
        }

        DraftProblem? due = EffectiveDue switch
        {
            DueKind.DayOfMonth when DueDay is null => DraftProblem.Required,
            DueKind.DayOfMonth when DueDay is < 1 or > 31 => DraftProblem.OutOfRange,
            DueKind.Date when DueDate is null => DraftProblem.Required,
            DueKind.Date when calendar.MonthOf(DueDate!.Value) != StartMonth => DraftProblem.OutsideStartMonth,
            _ => null,
        };
        if (due is { } dueProblem)
        {
            errors.Add(new DraftError(DraftField.Due, dueProblem));
        }

        DraftProblem? end = EffectiveEnd switch
        {
            EndKind.OnDate when EndDate is null => DraftProblem.Required,
            EndKind.OnDate when EndDate!.Value < FirstDay(calendar) => DraftProblem.BeforeStart,
            EndKind.AfterOccurrences when EndCount is null => DraftProblem.Required,
            EndKind.AfterOccurrences when EndCount < 1 => DraftProblem.MustBePositive,
            _ => null,
        };
        if (end is { } endProblem)
        {
            errors.Add(new DraftError(DraftField.End, endProblem));
        }

        return errors;
    }

    /// <exception cref="InvalidOperationException">The draft has validation errors.</exception>
    public Item ToItem(ItemId id, PeriodCalendar calendar)
    {
        if (Validate(calendar).Count > 0)
        {
            throw new InvalidOperationException("The draft has validation errors.");
        }

        var end = EffectiveEnd switch
        {
            EndKind.OnDate => ScheduleEnd.OnDate(EndDate!.Value),
            EndKind.AfterOccurrences => ScheduleEnd.AfterOccurrences(EndCount!.Value),
            _ => ScheduleEnd.Never,
        };
        var schedule = IsOneTime ? Schedule.OneTime(StartMonth, EffectiveDue == DueKind.Date ? DueDate : null)
            : IsDayBased ? Schedule.DayBased(Frequency, StartDate, end)
            : Schedule.MonthBased(Frequency, StartMonth, EffectiveDue == DueKind.DayOfMonth ? DueDay : null, end);
        var planned = PlannedAmount is { } amount ? new Money(amount, Currency) : (Money?)null;
        return new Item(id, Name.Trim(), Kind, Currency, planned, schedule) { Group = Group };
    }

    private DateOnly FirstDay(PeriodCalendar calendar) => IsDayBased ? StartDate : calendar.RangeOf(StartMonth).Start;
}
```

- [ ] **Step 5: Implement `ItemRules`**

`src/HomeCoffer.Domain/Tracking/ItemRules.cs`:

```csharp
using HomeCoffer.Domain.Monetary;

namespace HomeCoffer.Domain.Tracking;

/// <summary>Rules for changing items and groups, shared by the item dialog and storage.</summary>
public static class ItemRules
{
    /// <summary>An item with realized cells can only be ended, so past figures stay intact.</summary>
    public static bool CanDelete(bool hasRealizedCells) => !hasRealizedCells;

    /// <summary>Realized amounts are kept in the item's currency and counted by its kind, so both lock.</summary>
    public static bool KindAndCurrencyLocked(bool hasRealizedCells) => hasRealizedCells;

    /// <summary>Everything in a group has the group's kind and currency.</summary>
    public static bool Fits(ItemKind kind, Currency currency, Group group)
    {
        ArgumentNullException.ThrowIfNull(group);
        return group.Kind == kind && group.Currency == currency;
    }

    public static IEnumerable<Group> CompatibleGroups(ItemKind kind, Currency currency, IEnumerable<Group> groups)
    {
        ArgumentNullException.ThrowIfNull(groups);
        return groups.Where(g => Fits(kind, currency, g));
    }

    /// <summary>True when a group with the same parent and kind already has this name (ignoring case and spaces).</summary>
    public static bool IsGroupNameTaken(string name, ItemKind kind, GroupId? parent, IEnumerable<Group> groups)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(groups);
        var wanted = name.Trim();
        return groups.Any(g => g.Parent == parent && g.Kind == kind
            && string.Equals(g.Name.Trim(), wanted, StringComparison.OrdinalIgnoreCase));
    }
}
```

- [ ] **Step 6: Run the tests to verify they pass**

Run: `dotnet test --project tests/HomeCoffer.Domain.Tests`
Expected: all PASS, build has no warnings.

- [ ] **Step 7: Commit**

```bash
git add src/HomeCoffer.Domain/Tracking/ItemDraft.cs src/HomeCoffer.Domain/Tracking/ItemRules.cs tests/HomeCoffer.Domain.Tests/Tracking/ItemDraftTests.cs tests/HomeCoffer.Domain.Tests/Tracking/ItemRulesTests.cs
git commit -m "Add item drafts with validation and item rules

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Task 2: Update, delete and guard items in storage

**Files:**
- Modify: `src/HomeCoffer.Data/BudgetStore.cs`
- Modify: `tests/HomeCoffer.Data.Tests/ItemStorageTests.cs` (test `A_failed_write_changes_neither_the_data_nor_the_log`)
- Test: `tests/HomeCoffer.Data.Tests/ItemEditingStorageTests.cs`

**Interfaces:**
- Consumes: `ItemRules.Fits`, `ItemRules.CanDelete`, `ItemRules.KindAndCurrencyLocked`, `ItemRules.IsGroupNameTaken` (Task 1); existing `BudgetStore.AddEntry`, `LoadItem`, `LoadGroups`, `Write`, `Add`.
- Produces on `BudgetStore`:
  - `bool HasRealizedCells(ItemId id)`
  - `void UpdateItem(Item item)` — throws `KeyNotFoundException` (unknown item) or `InvalidOperationException` (rule broken)
  - `void DeleteItem(ItemId id)` — throws `KeyNotFoundException` or `InvalidOperationException`
  - `AddItem` and `AddGroup` now throw `InvalidOperationException` for an unknown/incompatible group or parent and for a duplicate sibling group name.
  - Change-log kinds `ItemChanged` (same payload shape as `ItemAdded`) and `ItemDeleted` (`{"id": "..."}`).

- [ ] **Step 1: Write the failing storage tests**

`tests/HomeCoffer.Data.Tests/ItemEditingStorageTests.cs`:

```csharp
using System.Text.Json;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Scheduling;
using HomeCoffer.Domain.Tracking;
using static HomeCoffer.Data.Tests.StoreFixture;

namespace HomeCoffer.Data.Tests;

public sealed class ItemEditingStorageTests : IDisposable
{
    private readonly BudgetDatabase _database = BudgetDatabase.OpenInMemory();
    private readonly BudgetStore _store;
    private readonly Group _bills = new(GroupId.New(), "Bills", ItemKind.Expense, Try, Parent: null);
    private readonly Item _rent = Monthly("Rent", ItemKind.Expense, TL(15000), dueDay: 5);
    private readonly Item _water;

    public ItemEditingStorageTests()
    {
        _store = NewStore(_database);
        _water = Monthly("Water", ItemKind.Expense, TL(500), dueDay: 15, group: _bills.Id);
        _store.AddGroup(_bills);
        _store.AddItem(_rent);
        _store.AddItem(_water);
    }

    public void Dispose() => _database.Dispose();

    [Fact]
    public void Realized_cells_are_reported_per_item()
    {
        _store.AddEntry(_rent.Id, M(2026, 1), TL(15000), D(2026, 1, 5));

        Assert.True(_store.HasRealizedCells(_rent.Id));
        Assert.False(_store.HasRealizedCells(_water.Id));
    }

    [Fact]
    public void Update_stores_every_field_and_logs_the_whole_item()
    {
        var changed = _rent with
        {
            Name = "Flat rent",
            PlannedAmount = TL(17000),
            Schedule = Schedule.MonthBased(Frequency.Quarterly, M(2026, 2), 10, ScheduleEnd.AfterOccurrences(4)),
        };
        var logBefore = Log(_database).Count;

        _store.UpdateItem(changed);

        Assert.Equal(changed, _store.LoadItem(_rent.Id));
        var log = Log(_database);
        Assert.Equal(logBefore + 1, log.Count);
        Assert.Equal("ItemChanged", log[^1].Kind);
        using var payload = JsonDocument.Parse(log[^1].Payload);
        Assert.Equal("Flat rent", payload.RootElement.GetProperty("name").GetString());
        Assert.Equal("17000", payload.RootElement.GetProperty("plannedAmount").GetString());
        Assert.Equal("Quarterly", payload.RootElement.GetProperty("schedule").GetProperty("frequency").GetString());
    }

    [Fact]
    public void A_new_plan_leaves_realized_cells_with_their_frozen_plan()
    {
        _store.AddEntry(_rent.Id, M(2026, 1), TL(15000), D(2026, 1, 5));

        _store.UpdateItem(_rent with { PlannedAmount = TL(17000) });

        Assert.Equal(TL(15000), _store.RecordOf(_rent.Id, M(2026, 1))!.PlannedAtRealization);
    }

    [Fact]
    public void Update_allows_kind_and_currency_changes_before_realization()
    {
        var changed = _rent with { Kind = ItemKind.Income, Currency = Usd, PlannedAmount = Dollars(100) };

        _store.UpdateItem(changed);

        Assert.Equal(changed, _store.LoadItem(_rent.Id));
    }

    [Fact]
    public void Update_refuses_a_currency_change_after_realization()
    {
        _store.AddEntry(_rent.Id, M(2026, 1), TL(15000), D(2026, 1, 5));

        AssertRefused<InvalidOperationException>(() => _store.UpdateItem(_rent with { Currency = Usd, PlannedAmount = Dollars(100) }));
    }

    [Fact]
    public void Update_refuses_a_kind_change_after_realization()
    {
        _store.AddEntry(_rent.Id, M(2026, 1), TL(15000), D(2026, 1, 5));

        AssertRefused<InvalidOperationException>(() => _store.UpdateItem(_rent with { Kind = ItemKind.Income }));
    }

    [Fact]
    public void Update_refuses_an_unknown_item() =>
        AssertRefused<KeyNotFoundException>(() => _store.UpdateItem(Monthly("Ghost", ItemKind.Expense, TL(1))));

    [Fact]
    public void Update_refuses_a_group_of_another_currency()
    {
        var dollars = new Group(GroupId.New(), "Subscriptions", ItemKind.Expense, Usd, Parent: null);
        _store.AddGroup(dollars);

        AssertRefused<InvalidOperationException>(() => _store.UpdateItem(_rent with { Group = dollars.Id }));
    }

    [Fact]
    public void An_item_moved_into_a_group_goes_last_there()
    {
        _store.UpdateItem(_rent with { Group = _bills.Id });

        var inBills = _store.LoadItems().Where(i => i.Group == _bills.Id).Select(i => i.Name);
        Assert.Equal(["Water", "Rent"], inBills);
    }

    [Fact]
    public void Delete_removes_the_item_and_logs_its_id()
    {
        _store.DeleteItem(_water.Id);

        Assert.DoesNotContain(_store.LoadItems(), i => i.Id == _water.Id);
        var last = Log(_database)[^1];
        Assert.Equal("ItemDeleted", last.Kind);
        using var payload = JsonDocument.Parse(last.Payload);
        Assert.Equal(_water.Id.Value, payload.RootElement.GetProperty("id").GetGuid());
    }

    [Fact]
    public void Delete_refuses_an_item_with_realized_cells()
    {
        _store.AddEntry(_rent.Id, M(2026, 1), TL(15000), D(2026, 1, 5));

        AssertRefused<InvalidOperationException>(() => _store.DeleteItem(_rent.Id));
    }

    [Fact]
    public void Delete_refuses_an_unknown_item() =>
        AssertRefused<KeyNotFoundException>(() => _store.DeleteItem(ItemId.New()));

    [Fact]
    public void Add_refuses_an_item_in_a_group_of_another_kind()
    {
        var salary = Monthly("Salary", ItemKind.Income, TL(50000), group: _bills.Id);

        AssertRefused<InvalidOperationException>(() => _store.AddItem(salary));
    }

    [Fact]
    public void Add_refuses_an_item_in_an_unknown_group() =>
        AssertRefused<InvalidOperationException>(() => _store.AddItem(Monthly("Gas", ItemKind.Expense, TL(1), group: GroupId.New())));

    [Fact]
    public void A_duplicate_sibling_group_name_is_refused() =>
        AssertRefused<InvalidOperationException>(() => _store.AddGroup(new Group(GroupId.New(), " bills", ItemKind.Expense, Try, Parent: null)));

    [Fact]
    public void A_group_under_a_parent_of_another_currency_is_refused() =>
        AssertRefused<InvalidOperationException>(() => _store.AddGroup(new Group(GroupId.New(), "Streaming", ItemKind.Expense, Usd, Parent: _bills.Id)));

    [Fact]
    public void A_group_under_an_unknown_parent_is_refused() =>
        AssertRefused<InvalidOperationException>(() => _store.AddGroup(new Group(GroupId.New(), "Streaming", ItemKind.Expense, Try, Parent: GroupId.New())));

    /// <summary>The call throws and neither the data nor the log changes.</summary>
    private void AssertRefused<TException>(Action write)
        where TException : Exception
    {
        var items = _store.LoadItems();
        var groups = _store.LoadGroups();
        var log = Log(_database).Count;

        Assert.Throws<TException>(write);

        Assert.Equal(items, _store.LoadItems());
        Assert.Equal(groups, _store.LoadGroups());
        Assert.Equal(log, Log(_database).Count);
    }
}
```

Also replace the body of `A_failed_write_changes_neither_the_data_nor_the_log` in `tests/HomeCoffer.Data.Tests/ItemStorageTests.cs` (the unknown group is now refused before writing, so make SQLite fail inside the transaction with a duplicate id):

```csharp
    [Fact]
    public void A_failed_write_changes_neither_the_data_nor_the_log()
    {
        var water = Monthly("Water", ItemKind.Expense, TL(500));
        _store.AddItem(water);

        Assert.Throws<SqliteException>(() => _store.AddItem(water with { Name = "Water again" }));

        Assert.Equal([water], _store.LoadItems());
        Assert.Single(Log(_database));
    }
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test --project tests/HomeCoffer.Data.Tests`
Expected: build FAILS: `HasRealizedCells`, `UpdateItem`, `DeleteItem` not found.

- [ ] **Step 3: Implement in `BudgetStore.cs`**

Replace the whole `AddGroup` method with:

```csharp
    /// <exception cref="InvalidOperationException">
    /// The parent is unknown or of another kind or currency, or a sibling already has this name.
    /// </exception>
    public void AddGroup(Group group)
    {
        ArgumentNullException.ThrowIfNull(group);
        var existing = LoadGroups();
        if (group.Parent is { } parentId)
        {
            var parent = existing.SingleOrDefault(g => g.Id == parentId)
                ?? throw new InvalidOperationException($"Group '{group.Name}' has an unknown parent.");
            if (parent.Kind != group.Kind || parent.Currency != group.Currency)
            {
                throw new InvalidOperationException(
                    $"Group '{group.Name}' ({group.Kind}, {group.Currency}) cannot be under '{parent.Name}' ({parent.Kind}, {parent.Currency}).");
            }
        }

        if (ItemRules.IsGroupNameTaken(group.Name, group.Kind, group.Parent, existing))
        {
            throw new InvalidOperationException($"A group named '{group.Name}' already exists there.");
        }

        var parentText = group.Parent is { } p ? Codec.Id(p.Value) : null;
        var payload = Payload.Write(w =>
        {
            w.WriteString("id", Codec.Id(group.Id.Value));
            w.WriteString("name", group.Name);
            w.WriteString("kind", group.Kind.ToString());
            w.WriteString("currency", group.Currency.Code);
            w.WriteString("parentId", parentText);
        });
        Write("GroupAdded", payload, transaction =>
        {
            using var command = _database.Command(
                """
                INSERT INTO item_groups (id, name, kind, currency, parent_id, sort_order)
                VALUES ($id, $name, $kind, $currency, $parent, (SELECT COALESCE(MAX(sort_order), 0) + 1 FROM item_groups));
                """, transaction);
            Add(command, "$id", Codec.Id(group.Id.Value));
            Add(command, "$name", group.Name);
            Add(command, "$kind", group.Kind.ToString());
            Add(command, "$currency", group.Currency.Code);
            Add(command, "$parent", parentText);
            command.ExecuteNonQuery();
        });
    }
```

Replace the whole `AddItem` method with the following (it moves the payload and parameter binding into helpers shared with `UpdateItem`), and add the new methods right after it:

```csharp
    /// <exception cref="InvalidOperationException">The item's group is unknown or of another kind or currency.</exception>
    public void AddItem(Item item)
    {
        ArgumentNullException.ThrowIfNull(item);
        EnsureGroupFits(item);
        Write("ItemAdded", ItemPayload(item), transaction =>
        {
            using var command = _database.Command(
                $"""
                INSERT INTO items ({ItemColumns}, sort_order)
                VALUES ($id, $name, $kind, $currency, $planned, $group, $frequency, $startMonth, $startDate, $dueDay,
                        $dueDate, $endKind, $endDate, $endCount, (SELECT COALESCE(MAX(sort_order), 0) + 1 FROM items));
                """, transaction);
            BindItem(command, item);
            command.ExecuteNonQuery();
        });
    }

    /// <summary>
    /// Replaces an item's fields. Realized cells keep their frozen plan. An item moved to another group goes last.
    /// </summary>
    /// <exception cref="KeyNotFoundException">No item has this id.</exception>
    /// <exception cref="InvalidOperationException">
    /// Kind or currency changed after a cell was realized, or the group is unknown or of another kind or currency.
    /// </exception>
    public void UpdateItem(Item item)
    {
        ArgumentNullException.ThrowIfNull(item);
        var current = LoadItem(item.Id);
        if (ItemRules.KindAndCurrencyLocked(HasRealizedCells(item.Id))
            && (item.Kind != current.Kind || item.Currency != current.Currency))
        {
            throw new InvalidOperationException($"Item '{current.Name}' has realized cells; its kind and currency cannot change.");
        }

        EnsureGroupFits(item);
        var moveLast = item.Group != current.Group ? ", sort_order = (SELECT COALESCE(MAX(sort_order), 0) + 1 FROM items)" : "";
        Write("ItemChanged", ItemPayload(item), transaction =>
        {
            using var command = _database.Command(
                $"""
                UPDATE items
                SET name = $name, kind = $kind, currency = $currency, planned_amount = $planned, group_id = $group,
                    frequency = $frequency, start_month = $startMonth, start_date = $startDate, due_day = $dueDay,
                    due_date = $dueDate, end_kind = $endKind, end_date = $endDate, end_count = $endCount{moveLast}
                WHERE id = $id;
                """, transaction);
            BindItem(command, item);
            command.ExecuteNonQuery();
        });
    }

    /// <summary>Deletes an item that was never realized. Its planned cells come from its schedule, so they go with it.</summary>
    /// <exception cref="KeyNotFoundException">No item has this id.</exception>
    /// <exception cref="InvalidOperationException">The item has realized cells; end it instead.</exception>
    public void DeleteItem(ItemId id)
    {
        var item = LoadItem(id);
        if (!ItemRules.CanDelete(HasRealizedCells(id)))
        {
            throw new InvalidOperationException($"Item '{item.Name}' has realized cells; it can only be ended.");
        }

        var payload = Payload.Write(w => w.WriteString("id", Codec.Id(id.Value)));
        Write("ItemDeleted", payload, transaction =>
        {
            using var command = _database.Command("DELETE FROM items WHERE id = $id;", transaction);
            Add(command, "$id", Codec.Id(id.Value));
            command.ExecuteNonQuery();
        });
    }

    /// <summary>True when at least one cell of the item is realized.</summary>
    public bool HasRealizedCells(ItemId id)
    {
        using var command = _database.Command("SELECT EXISTS (SELECT 1 FROM cell_records WHERE item_id = $id);");
        Add(command, "$id", Codec.Id(id.Value));
        return Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture) == 1;
    }

    private void EnsureGroupFits(Item item)
    {
        if (item.Group is not { } groupId)
        {
            return;
        }

        var group = LoadGroups().SingleOrDefault(g => g.Id == groupId)
            ?? throw new InvalidOperationException($"Item '{item.Name}' is in an unknown group.");
        if (!ItemRules.Fits(item.Kind, item.Currency, group))
        {
            throw new InvalidOperationException(
                $"Item '{item.Name}' ({item.Kind}, {item.Currency}) cannot be in group '{group.Name}' ({group.Kind}, {group.Currency}).");
        }
    }

    private static string? PlannedText(Item item) => item.PlannedAmount is { } amount ? Codec.Amount(amount.Amount) : null;

    private static string? GroupText(Item item) => item.Group is { } group ? Codec.Id(group.Value) : null;

    /// <summary>The whole item as a change-log payload (ItemAdded and ItemChanged share this shape).</summary>
    private static string ItemPayload(Item item)
    {
        var schedule = ScheduleColumns.From(item.Schedule);
        return Payload.Write(w =>
        {
            w.WriteString("id", Codec.Id(item.Id.Value));
            w.WriteString("name", item.Name);
            w.WriteString("kind", item.Kind.ToString());
            w.WriteString("currency", item.Currency.Code);
            w.WriteString("plannedAmount", PlannedText(item));
            w.WriteString("groupId", GroupText(item));
            Payload.WriteSchedule(w, schedule);
        });
    }

    /// <summary>Binds every item column parameter ($id … $endCount) used by the insert and the update.</summary>
    private static void BindItem(SqliteCommand command, Item item)
    {
        var schedule = ScheduleColumns.From(item.Schedule);
        Add(command, "$id", Codec.Id(item.Id.Value));
        Add(command, "$name", item.Name);
        Add(command, "$kind", item.Kind.ToString());
        Add(command, "$currency", item.Currency.Code);
        Add(command, "$planned", PlannedText(item));
        Add(command, "$group", GroupText(item));
        Add(command, "$frequency", schedule.Frequency);
        Add(command, "$startMonth", schedule.StartMonth);
        Add(command, "$startDate", schedule.StartDate);
        Add(command, "$dueDay", schedule.DueDay);
        Add(command, "$dueDate", schedule.DueDate);
        Add(command, "$endKind", schedule.EndKind);
        Add(command, "$endDate", schedule.EndDate);
        Add(command, "$endCount", schedule.EndCount);
    }
```

- [ ] **Step 4: Run all tests to verify they pass**

Run: `dotnet test --solution HomeCoffer.slnx`
Expected: all PASS (Domain and Data), no warnings. The demo seeding path (`DemoData.Seed`) still adds groups before their items, so it is unaffected.

- [ ] **Step 5: Commit**

```bash
git add src/HomeCoffer.Data/BudgetStore.cs tests/HomeCoffer.Data.Tests/ItemEditingStorageTests.cs tests/HomeCoffer.Data.Tests/ItemStorageTests.cs
git commit -m "Update and delete items in storage and guard groups

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Task 3: Currency catalog and the App test project

**Files:**
- Create: `src/HomeCoffer.App/Formatting/CurrencyCatalog.cs`
- Modify: `src/HomeCoffer.App/HomeCoffer.App.csproj`
- Create: `tests/HomeCoffer.App.Tests/HomeCoffer.App.Tests.csproj`
- Modify: `HomeCoffer.slnx`
- Test: `tests/HomeCoffer.App.Tests/CurrencyCatalogTests.cs`

**Interfaces:**
- Consumes: `Currency.Parse`.
- Produces:
  - `sealed record CurrencyOption(Currency Currency, string Name)` with `string Display` = `"{Code} — {Name}"` (ToString returns `Display`).
  - `static class CurrencyCatalog`: `IReadOnlyList<CurrencyOption> All`; `IReadOnlyList<CurrencyOption> Options(IEnumerable<Currency> used)` (used first by count, then the rest by code); `Currency DefaultFor(IEnumerable<Currency> used)` (most used; else the current region's currency; else USD); `CurrencyOption? Find(IEnumerable<CurrencyOption> options, string? text)` (matches `Display` exactly, or a bare code ignoring case and spaces).
  - Test project `tests/HomeCoffer.App.Tests` with access to `HomeCoffer.App` internals.

- [ ] **Step 1: Create the test project**

`tests/HomeCoffer.App.Tests/HomeCoffer.App.Tests.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <IsPackable>false</IsPackable>
    <!-- Test method names describe behaviour in sentences (Underscore_separated). -->
    <NoWarn>$(NoWarn);CA1707</NoWarn>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="xunit.v3" />
  </ItemGroup>
  <ItemGroup>
    <ProjectReference Include="..\..\src\HomeCoffer.App\HomeCoffer.App.csproj" />
  </ItemGroup>
  <ItemGroup>
    <Using Include="Xunit" />
  </ItemGroup>
</Project>
```

In `HomeCoffer.slnx`, inside `<Folder Name="/tests/">`, add as the first line:

```xml
    <Project Path="tests/HomeCoffer.App.Tests/HomeCoffer.App.Tests.csproj" />
```

In `src/HomeCoffer.App/HomeCoffer.App.csproj`, add before `</Project>`:

```xml
  <ItemGroup>
    <InternalsVisibleTo Include="HomeCoffer.App.Tests" />
  </ItemGroup>
```

- [ ] **Step 2: Write the failing catalog tests**

`tests/HomeCoffer.App.Tests/CurrencyCatalogTests.cs`:

```csharp
using HomeCoffer.App.Formatting;
using HomeCoffer.Domain.Monetary;

namespace HomeCoffer.App.Tests;

public sealed class CurrencyCatalogTests
{
    private static readonly Currency Try = Currency.Parse("TRY");
    private static readonly Currency Usd = Currency.Parse("USD");
    private static readonly Currency Eur = Currency.Parse("EUR");

    [Fact]
    public void The_catalog_lists_common_currencies_once_with_names()
    {
        var codes = CurrencyCatalog.All.Select(o => o.Currency).ToArray();

        Assert.Contains(Try, codes);
        Assert.Contains(Usd, codes);
        Assert.Contains(Eur, codes);
        Assert.Equal(codes.Length, codes.Distinct().Count());
        Assert.All(CurrencyCatalog.All, o => Assert.False(string.IsNullOrWhiteSpace(o.Name)));
    }

    [Fact]
    public void Used_currencies_come_first_most_used_first()
    {
        var options = CurrencyCatalog.Options([Usd, Try, Try, Eur, Try, Usd]);

        Assert.Equal([Try, Usd, Eur], options.Take(3).Select(o => o.Currency));
        Assert.Equal(CurrencyCatalog.All.Count, options.Count);
    }

    [Fact]
    public void A_used_currency_missing_from_the_catalog_is_still_offered()
    {
        var old = Currency.Parse("XTS");

        Assert.Equal(old, CurrencyCatalog.Options([old])[0].Currency);
    }

    [Fact]
    public void The_default_is_the_most_used_currency() =>
        Assert.Equal(Try, CurrencyCatalog.DefaultFor([Usd, Try, Try]));

    [Fact]
    public void Find_accepts_the_display_text_or_a_bare_code()
    {
        var options = CurrencyCatalog.Options([]);
        var lira = options.Single(o => o.Currency == Try);

        Assert.Equal(lira, CurrencyCatalog.Find(options, lira.Display));
        Assert.Equal(lira, CurrencyCatalog.Find(options, " try "));
        Assert.Null(CurrencyCatalog.Find(options, "Turkish"));
        Assert.Null(CurrencyCatalog.Find(options, ""));
        Assert.Null(CurrencyCatalog.Find(options, null));
    }
}
```

- [ ] **Step 3: Run the tests to verify they fail**

Run: `dotnet test --project tests/HomeCoffer.App.Tests`
Expected: build FAILS: `CurrencyCatalog` not found.

- [ ] **Step 4: Implement the catalog**

`src/HomeCoffer.App/Formatting/CurrencyCatalog.cs`:

```csharp
using System.Globalization;
using HomeCoffer.Domain.Monetary;

namespace HomeCoffer.App.Formatting;

/// <summary>A currency in the item dialog's list.</summary>
public sealed record CurrencyOption(Currency Currency, string Name)
{
    public string Display => $"{Currency.Code} — {Name}";

    public override string ToString() => Display;
}

/// <summary>ISO 4217 currencies from .NET's region data, ordered for the item dialog.</summary>
public static class CurrencyCatalog
{
    private static readonly Lazy<IReadOnlyList<CurrencyOption>> Catalog = new(Load);

    /// <summary>Every currency of a known region, by code.</summary>
    public static IReadOnlyList<CurrencyOption> All => Catalog.Value;

    /// <summary>Currencies already used by items first (most used first), then the rest of the catalog by code.</summary>
    public static IReadOnlyList<CurrencyOption> Options(IEnumerable<Currency> used)
    {
        var first = ByUsage(used);
        var known = All.ToDictionary(o => o.Currency);
        return first
            .Select(c => known.GetValueOrDefault(c) ?? new CurrencyOption(c, c.Code))
            .Concat(All.Where(o => !first.Contains(o.Currency)))
            .ToArray();
    }

    /// <summary>The currency for a new item: the most used one, else the current region's, else USD.</summary>
    public static Currency DefaultFor(IEnumerable<Currency> used)
    {
        var first = ByUsage(used);
        if (first.Count > 0)
        {
            return first[0];
        }

        try
        {
            return Currency.Parse(new RegionInfo(CultureInfo.CurrentCulture.Name).ISOCurrencySymbol);
        }
        catch (ArgumentException)
        {
            return Currency.Parse("USD");
        }
    }

    /// <summary>The option whose display text is <paramref name="text"/>, or whose code it is (case and spaces ignored).</summary>
    public static CurrencyOption? Find(IEnumerable<CurrencyOption> options, string? text)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var trimmed = text.Trim();
        return options.FirstOrDefault(o => string.Equals(o.Display, trimmed, StringComparison.Ordinal)
            || string.Equals(o.Currency.Code, trimmed, StringComparison.OrdinalIgnoreCase));
    }

    private static List<Currency> ByUsage(IEnumerable<Currency> used)
    {
        ArgumentNullException.ThrowIfNull(used);
        return used.GroupBy(c => c)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key.Code, StringComparer.Ordinal)
            .Select(g => g.Key)
            .ToList();
    }

    private static IReadOnlyList<CurrencyOption> Load() =>
        CultureInfo.GetCultures(CultureTypes.SpecificCultures)
            .Select(culture =>
            {
                try
                {
                    return new RegionInfo(culture.Name);
                }
                catch (ArgumentException)
                {
                    return null;
                }
            })
            .OfType<RegionInfo>()
            .Where(region => region.ISOCurrencySymbol.Length == 3 && region.ISOCurrencySymbol.All(char.IsAsciiLetterUpper))
            .GroupBy(region => region.ISOCurrencySymbol, StringComparer.Ordinal)
            .Select(g => new CurrencyOption(Currency.Parse(g.Key), g.First().CurrencyEnglishName))
            .OrderBy(o => o.Currency.Code, StringComparer.Ordinal)
            .ToArray();
}
```

- [ ] **Step 5: Run the tests to verify they pass**

Run: `dotnet test --project tests/HomeCoffer.App.Tests`
Expected: all PASS. (If `The_catalog_lists_common_currencies_once_with_names` fails because the machine runs with invariant globalization, check `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT` is not set; the app needs ICU culture data anyway for Turkish UI.)

- [ ] **Step 6: Commit**

```bash
git add src/HomeCoffer.App/Formatting/CurrencyCatalog.cs src/HomeCoffer.App/HomeCoffer.App.csproj tests/HomeCoffer.App.Tests HomeCoffer.slnx
git commit -m "Add a currency catalog and app tests

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Task 4: Item editor view model and screen wiring

**Files:**
- Create: `src/HomeCoffer.App/ViewModels/EditorOptions.cs`
- Create: `src/HomeCoffer.App/ViewModels/ItemEditorViewModel.cs`
- Modify: `src/HomeCoffer.App/ViewModels/PaymentTrackingViewModel.cs`
- Modify: `src/HomeCoffer.App/ViewModels/LineRowViewModel.cs`
- Modify: `src/HomeCoffer.App/Resources/Strings.resx`, `src/HomeCoffer.App/Resources/Strings.tr.resx`
- Test: `tests/HomeCoffer.App.Tests/EditorFixture.cs`, `tests/HomeCoffer.App.Tests/ItemEditorViewModelTests.cs`, `tests/HomeCoffer.App.Tests/PaymentTrackingEditorTests.cs`

**Interfaces:**
- Consumes: `ItemDraft`, `DraftError`, `DraftField`, `DraftProblem`, `DueKind`, `EndKind`, `ItemRules` (Task 1); `BudgetStore.HasRealizedCells/UpdateItem/DeleteItem/AddGroup/AddItem` (Task 2); `CurrencyCatalog`, `CurrencyOption` (Task 3); `DisplayText.Frequency`, `DisplayText.Format`.
- Produces (used by the view in Task 5):
  - Option records: `KindOption(ItemKind Kind, string Label)`, `FrequencyOption(Frequency Frequency, string Label)`, `MonthOption(int Month, string Label)`, `DueOption(DueKind Kind, string Label)`, `EndOption(EndKind Kind, string Label)`, `GroupOption(GroupId? Id, string Label, bool IsNew)`; each `ToString()` returns `Label`.
  - `ItemEditorViewModel` bindable members: `Title`, `IsNew`, `IsLocked`, `CanDelete`, `ShowsDeleteBlocked`, `ShowsDeleteButton`, `ConfirmingDelete`; inputs `Name`, `SelectedKind`, `CurrencyText`, `SelectedGroup`, `NewGroupName`, `SelectedParent`, `SelectedFrequency`, `AmountText`, `SelectedStartMonth`, `StartYear (decimal?)`, `StartDate (DateTime?)`, `SelectedDue`, `DueDayText`, `DueDate (DateTime?)`, `SelectedEnd`, `EndDate (DateTime?)`, `EndCountText`; lists `KindOptions`, `CurrencyChoices (IReadOnlyList<string>)`, `GroupOptions`, `ParentOptions`, `FrequencyOptions`, `MonthOptions`, `DueOptions`, `EndOptions`; visibility `ShowsNewGroup`, `ShowsStartMonth`, `ShowsStartDate`, `ShowsDue`, `ShowsDueDay`, `ShowsDueDate`, `ShowsEnd`, `ShowsEndDate`, `ShowsEndCount`; errors `NameError`, `CurrencyError`, `GroupError`, `AmountError`, `StartError`, `DueError`, `EndError`, `SaveError` (string?); `CanSave`; commands `SaveCommand`, `CancelCommand`, `DeleteCommand`, `ConfirmDeleteCommand`, `CancelDeleteCommand`.
  - `internal static ItemEditorViewModel ForNew(BudgetStore, PaymentTrackingViewModel, ItemKind)` and `ForExisting(BudgetStore, PaymentTrackingViewModel, ItemId)`.
  - `PaymentTrackingViewModel`: `Editor` (`ItemEditorViewModel?`), `Notice` (`string?`), `DismissNoticeCommand`, `internal void AddItem(ItemKind)`, `internal void EditItem(ItemId)`, `internal void CloseEditor()`, `internal void ItemSaved(ItemId)`, `internal void ItemDeleted()`.
  - `SectionRowViewModel(string Title, string AddLabel, IRelayCommand AddCommand)`.
  - `LineRowViewModel`: `IsItem`, `EditCommand` (`IRelayCommand?`), `EditLabel`.

- [ ] **Step 1: Add the UI strings**

Add to `src/HomeCoffer.App/Resources/Strings.resx`, before `</root>`:

```xml
  <data name="Section_AddItem" xml:space="preserve"><value>+ Add item</value></data>
  <data name="Section_AddItemTo" xml:space="preserve"><value>Add an item to {0}</value></data>
  <data name="Row_Edit" xml:space="preserve"><value>Edit {0}</value></data>
  <data name="Notice_HiddenAfterSave" xml:space="preserve"><value>Saved. It has nothing in this year, so it is hidden; turn on Show all to see it.</value></data>
  <data name="Kind_Income" xml:space="preserve"><value>Income</value></data>
  <data name="Kind_Expense" xml:space="preserve"><value>Expense</value></data>
  <data name="Due_None" xml:space="preserve"><value>No due date</value></data>
  <data name="Due_Day" xml:space="preserve"><value>A day of the month</value></data>
  <data name="Due_Date" xml:space="preserve"><value>A specific date</value></data>
  <data name="End_Never" xml:space="preserve"><value>Never</value></data>
  <data name="End_OnDate" xml:space="preserve"><value>On a date</value></data>
  <data name="End_AfterOccurrences" xml:space="preserve"><value>After a number of occurrences</value></data>
  <data name="Editor_NewTitle" xml:space="preserve"><value>New item</value></data>
  <data name="Editor_EditTitle" xml:space="preserve"><value>Edit item: {0}</value></data>
  <data name="Editor_Name" xml:space="preserve"><value>Item name</value></data>
  <data name="Editor_Kind" xml:space="preserve"><value>Type</value></data>
  <data name="Editor_Currency" xml:space="preserve"><value>Currency</value></data>
  <data name="Editor_LockedHint" xml:space="preserve"><value>It has realized entries, so the type and currency cannot be changed. End the item and add a new one if needed.</value></data>
  <data name="Editor_Group" xml:space="preserve"><value>Group</value></data>
  <data name="Editor_NoGroup" xml:space="preserve"><value>No group</value></data>
  <data name="Editor_NewGroup" xml:space="preserve"><value>+ New group…</value></data>
  <data name="Editor_NewGroupName" xml:space="preserve"><value>New group name</value></data>
  <data name="Editor_ParentGroup" xml:space="preserve"><value>Parent group</value></data>
  <data name="Editor_NoParent" xml:space="preserve"><value>No parent group</value></data>
  <data name="Editor_Frequency" xml:space="preserve"><value>Frequency</value></data>
  <data name="Editor_Planned" xml:space="preserve"><value>Planned amount</value></data>
  <data name="Editor_Optional" xml:space="preserve"><value>Optional</value></data>
  <data name="Editor_Start" xml:space="preserve"><value>Start</value></data>
  <data name="Editor_StartMonth" xml:space="preserve"><value>Start month</value></data>
  <data name="Editor_StartYear" xml:space="preserve"><value>Start year</value></data>
  <data name="Editor_Due" xml:space="preserve"><value>Due</value></data>
  <data name="Editor_DueDay" xml:space="preserve"><value>Day (1–31)</value></data>
  <data name="Editor_End" xml:space="preserve"><value>End</value></data>
  <data name="Editor_EndCount" xml:space="preserve"><value>Number of occurrences</value></data>
  <data name="Editor_Save" xml:space="preserve"><value>Save</value></data>
  <data name="Editor_Cancel" xml:space="preserve"><value>Cancel</value></data>
  <data name="Editor_Delete" xml:space="preserve"><value>Delete item</value></data>
  <data name="Editor_DeleteConfirm" xml:space="preserve"><value>Delete this item and its planned entries?</value></data>
  <data name="Editor_DeleteConfirmButton" xml:space="preserve"><value>Delete</value></data>
  <data name="Editor_DeleteBlocked" xml:space="preserve"><value>It has realized entries, so it cannot be deleted, only ended.</value></data>
  <data name="Editor_NameRequired" xml:space="preserve"><value>Enter a name.</value></data>
  <data name="Editor_CurrencyUnknown" xml:space="preserve"><value>Choose a currency from the list.</value></data>
  <data name="Editor_GroupNameRequired" xml:space="preserve"><value>Enter a group name.</value></data>
  <data name="Editor_GroupNameTaken" xml:space="preserve"><value>A group with this name already exists here.</value></data>
  <data name="Editor_InvalidNumber" xml:space="preserve"><value>Enter a number.</value></data>
  <data name="Editor_AmountPositive" xml:space="preserve"><value>The amount must be greater than zero.</value></data>
  <data name="Editor_StartRequired" xml:space="preserve"><value>Choose a start.</value></data>
  <data name="Editor_DueRequired" xml:space="preserve"><value>Enter the due day or date.</value></data>
  <data name="Editor_DueDayRange" xml:space="preserve"><value>The day must be between 1 and 31.</value></data>
  <data name="Editor_DueOutsideMonth" xml:space="preserve"><value>The due date must be in the item's month.</value></data>
  <data name="Editor_EndRequired" xml:space="preserve"><value>Enter the end date or the number of occurrences.</value></data>
  <data name="Editor_EndBeforeStart" xml:space="preserve"><value>The end is before the start.</value></data>
  <data name="Editor_EndCountPositive" xml:space="preserve"><value>Enter at least 1.</value></data>
  <data name="Editor_SaveFailed" xml:space="preserve"><value>Could not save. Close the dialog and try again.</value></data>
```

Add to `src/HomeCoffer.App/Resources/Strings.tr.resx`, before `</root>`:

```xml
  <data name="Section_AddItem" xml:space="preserve"><value>+ Kalem ekle</value></data>
  <data name="Section_AddItemTo" xml:space="preserve"><value>{0} bölümüne kalem ekle</value></data>
  <data name="Row_Edit" xml:space="preserve"><value>{0} kalemini düzenle</value></data>
  <data name="Notice_HiddenAfterSave" xml:space="preserve"><value>Kaydedildi. Bu yılda kaydı olmadığı için gizli; görmek için Tümünü göster'i açın.</value></data>
  <data name="Kind_Income" xml:space="preserve"><value>Gelir</value></data>
  <data name="Kind_Expense" xml:space="preserve"><value>Gider</value></data>
  <data name="Due_None" xml:space="preserve"><value>Vade yok</value></data>
  <data name="Due_Day" xml:space="preserve"><value>Her ayın belirli günü</value></data>
  <data name="Due_Date" xml:space="preserve"><value>Belirli bir tarih</value></data>
  <data name="End_Never" xml:space="preserve"><value>Sonsuz</value></data>
  <data name="End_OnDate" xml:space="preserve"><value>Belirli bir tarih</value></data>
  <data name="End_AfterOccurrences" xml:space="preserve"><value>Tekrar sayısı</value></data>
  <data name="Editor_NewTitle" xml:space="preserve"><value>Yeni kalem</value></data>
  <data name="Editor_EditTitle" xml:space="preserve"><value>Kalemi düzenle: {0}</value></data>
  <data name="Editor_Name" xml:space="preserve"><value>Kalem adı</value></data>
  <data name="Editor_Kind" xml:space="preserve"><value>Tip</value></data>
  <data name="Editor_Currency" xml:space="preserve"><value>Para birimi</value></data>
  <data name="Editor_LockedHint" xml:space="preserve"><value>Gerçekleşmiş kaydı olduğu için tip ve para birimi değiştirilemez. Gerekirse kalemi sonlandırıp yeni kalem açın.</value></data>
  <data name="Editor_Group" xml:space="preserve"><value>Grup</value></data>
  <data name="Editor_NoGroup" xml:space="preserve"><value>Grup yok</value></data>
  <data name="Editor_NewGroup" xml:space="preserve"><value>+ Yeni grup…</value></data>
  <data name="Editor_NewGroupName" xml:space="preserve"><value>Yeni grubun adı</value></data>
  <data name="Editor_ParentGroup" xml:space="preserve"><value>Üst grup</value></data>
  <data name="Editor_NoParent" xml:space="preserve"><value>Üst grup yok</value></data>
  <data name="Editor_Frequency" xml:space="preserve"><value>Periyot</value></data>
  <data name="Editor_Planned" xml:space="preserve"><value>Planlanan tutar</value></data>
  <data name="Editor_Optional" xml:space="preserve"><value>İsteğe bağlı</value></data>
  <data name="Editor_Start" xml:space="preserve"><value>Başlangıç</value></data>
  <data name="Editor_StartMonth" xml:space="preserve"><value>Başlangıç ayı</value></data>
  <data name="Editor_StartYear" xml:space="preserve"><value>Başlangıç yılı</value></data>
  <data name="Editor_Due" xml:space="preserve"><value>Vade</value></data>
  <data name="Editor_DueDay" xml:space="preserve"><value>Gün (1–31)</value></data>
  <data name="Editor_End" xml:space="preserve"><value>Bitiş</value></data>
  <data name="Editor_EndCount" xml:space="preserve"><value>Tekrar sayısı</value></data>
  <data name="Editor_Save" xml:space="preserve"><value>Kaydet</value></data>
  <data name="Editor_Cancel" xml:space="preserve"><value>İptal</value></data>
  <data name="Editor_Delete" xml:space="preserve"><value>Kalemi sil</value></data>
  <data name="Editor_DeleteConfirm" xml:space="preserve"><value>Kalem ve planlı kayıtları silinsin mi?</value></data>
  <data name="Editor_DeleteConfirmButton" xml:space="preserve"><value>Sil</value></data>
  <data name="Editor_DeleteBlocked" xml:space="preserve"><value>Gerçekleşmiş kaydı olduğu için silinemez, yalnızca sonlandırılabilir.</value></data>
  <data name="Editor_NameRequired" xml:space="preserve"><value>Bir ad girin.</value></data>
  <data name="Editor_CurrencyUnknown" xml:space="preserve"><value>Listeden bir para birimi seçin.</value></data>
  <data name="Editor_GroupNameRequired" xml:space="preserve"><value>Grup adı girin.</value></data>
  <data name="Editor_GroupNameTaken" xml:space="preserve"><value>Burada bu adda bir grup zaten var.</value></data>
  <data name="Editor_InvalidNumber" xml:space="preserve"><value>Bir sayı girin.</value></data>
  <data name="Editor_AmountPositive" xml:space="preserve"><value>Tutar sıfırdan büyük olmalı.</value></data>
  <data name="Editor_StartRequired" xml:space="preserve"><value>Başlangıç seçin.</value></data>
  <data name="Editor_DueRequired" xml:space="preserve"><value>Vade gününü ya da tarihini girin.</value></data>
  <data name="Editor_DueDayRange" xml:space="preserve"><value>Gün 1 ile 31 arasında olmalı.</value></data>
  <data name="Editor_DueOutsideMonth" xml:space="preserve"><value>Vade tarihi kalemin ayı içinde olmalı.</value></data>
  <data name="Editor_EndRequired" xml:space="preserve"><value>Bitiş tarihini ya da tekrar sayısını girin.</value></data>
  <data name="Editor_EndBeforeStart" xml:space="preserve"><value>Bitiş, başlangıçtan önce olamaz.</value></data>
  <data name="Editor_EndCountPositive" xml:space="preserve"><value>En az 1 girin.</value></data>
  <data name="Editor_SaveFailed" xml:space="preserve"><value>Kaydedilemedi. Pencereyi kapatıp yeniden deneyin.</value></data>
```

- [ ] **Step 2: Write the test fixture**

`tests/HomeCoffer.App.Tests/EditorFixture.cs`:

```csharp
using HomeCoffer.App.ViewModels;
using HomeCoffer.Data;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Scheduling;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.App.Tests;

/// <summary>
/// An in-memory budget on 10 June 2026: Salary (income, TRY), Rent (expense, TRY, realized in January),
/// Bills (expense group, TRY) with Electricity, and Netflix (expense, USD).
/// Inputs avoid culture-specific separators ("1500", not "1,500.00") so tests pass in any culture.
/// </summary>
public abstract class EditorFixture : IDisposable
{
    protected static readonly Currency Try = Currency.Parse("TRY");
    protected static readonly Currency Usd = Currency.Parse("USD");

    protected EditorFixture()
    {
        Database = BudgetDatabase.OpenInMemory();
        Store = new BudgetStore(Database, new FixedTime(new DateTimeOffset(2026, 6, 10, 12, 0, 0, TimeSpan.Zero)));
        Bills = new Group(GroupId.New(), "Bills", ItemKind.Expense, Try, Parent: null);
        Salary = Monthly("Salary", ItemKind.Income, new Money(50000, Try));
        Rent = Monthly("Rent", ItemKind.Expense, new Money(15000, Try));
        Electricity = Monthly("Electricity", ItemKind.Expense, new Money(900, Try)) with { Group = Bills.Id };
        Netflix = Monthly("Netflix", ItemKind.Expense, new Money(15, Usd));
        Store.AddGroup(Bills);
        Store.AddItem(Salary);
        Store.AddItem(Rent);
        Store.AddItem(Electricity);
        Store.AddItem(Netflix);
        Store.AddEntry(Rent.Id, new BudgetMonth(2026, 1), new Money(15000, Try), new DateOnly(2026, 1, 5));
        Screen = new PaymentTrackingViewModel(Store, new FixedTime(new DateTimeOffset(2026, 6, 10, 12, 0, 0, TimeSpan.Zero)));
    }

    protected BudgetDatabase Database { get; }

    protected BudgetStore Store { get; }

    protected PaymentTrackingViewModel Screen { get; }

    protected Group Bills { get; }

    protected Item Salary { get; }

    protected Item Rent { get; }

    protected Item Electricity { get; }

    protected Item Netflix { get; }

    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (disposing)
        {
            Database.Dispose();
        }
    }

    protected ItemEditorViewModel NewEditor(ItemKind kind)
    {
        Screen.AddItem(kind);
        return Screen.Editor!;
    }

    protected ItemEditorViewModel EditorFor(Item item)
    {
        Screen.EditItem(item.Id);
        return Screen.Editor!;
    }

    private static Item Monthly(string name, ItemKind kind, Money amount) =>
        new(ItemId.New(), name, kind, amount.Currency, amount,
            Schedule.MonthBased(Frequency.Monthly, new BudgetMonth(2026, 1), null, ScheduleEnd.Never));

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
```

- [ ] **Step 3: Write the failing editor tests**

`tests/HomeCoffer.App.Tests/ItemEditorViewModelTests.cs`:

```csharp
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Scheduling;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.App.Tests;

public sealed class ItemEditorViewModelTests : EditorFixture
{
    [Fact]
    public void A_new_item_starts_from_the_section_kind_the_most_used_currency_and_this_month()
    {
        var editor = NewEditor(ItemKind.Income);

        Assert.True(editor.IsNew);
        Assert.Equal(ItemKind.Income, editor.SelectedKind.Kind);
        Assert.StartsWith("TRY", editor.CurrencyText, StringComparison.Ordinal);
        Assert.Equal(Frequency.Monthly, editor.SelectedFrequency.Frequency);
        Assert.Equal(6, editor.SelectedStartMonth.Month);
        Assert.Equal(2026m, editor.StartYear);
        Assert.Null(editor.NameError);
        Assert.False(editor.CanSave);
    }

    [Fact]
    public void Typing_a_name_makes_a_new_item_savable()
    {
        var editor = NewEditor(ItemKind.Expense);

        editor.Name = "Gym";

        Assert.True(editor.CanSave);
    }

    [Fact]
    public void Clearing_the_name_shows_an_error()
    {
        var editor = NewEditor(ItemKind.Expense);
        editor.Name = "Gym";

        editor.Name = " ";

        Assert.NotNull(editor.NameError);
        Assert.False(editor.CanSave);
    }

    [Fact]
    public void A_non_numeric_or_negative_amount_blocks_saving()
    {
        var editor = NewEditor(ItemKind.Expense);
        editor.Name = "Gym";

        editor.AmountText = "abc";
        Assert.NotNull(editor.AmountError);
        Assert.False(editor.CanSave);

        editor.AmountText = "-5";
        Assert.NotNull(editor.AmountError);

        editor.AmountText = "";
        Assert.Null(editor.AmountError);
        Assert.True(editor.CanSave);
    }

    [Fact]
    public void An_unknown_currency_blocks_saving()
    {
        var editor = NewEditor(ItemKind.Expense);
        editor.Name = "Gym";

        editor.CurrencyText = "Lira";

        Assert.NotNull(editor.CurrencyError);
        Assert.False(editor.CanSave);
    }

    [Fact]
    public void Fields_follow_the_frequency()
    {
        var editor = NewEditor(ItemKind.Expense);

        editor.SelectedFrequency = editor.FrequencyOptions.Single(o => o.Frequency == Frequency.Weekly);
        Assert.True(editor.ShowsStartDate);
        Assert.False(editor.ShowsStartMonth);
        Assert.False(editor.ShowsDue);
        Assert.True(editor.ShowsEnd);

        editor.SelectedFrequency = editor.FrequencyOptions.Single(o => o.Frequency == Frequency.OneTime);
        Assert.True(editor.ShowsStartMonth);
        Assert.True(editor.ShowsDue);
        Assert.False(editor.ShowsEnd);
        Assert.Equal([DueKind.None, DueKind.Date], editor.DueOptions.Select(o => o.Kind));

        editor.SelectedFrequency = editor.FrequencyOptions.Single(o => o.Frequency == Frequency.Quarterly);
        Assert.Equal([DueKind.None, DueKind.DayOfMonth], editor.DueOptions.Select(o => o.Kind));
        editor.SelectedDue = editor.DueOptions[1];
        Assert.True(editor.ShowsDueDay);
        Assert.False(editor.ShowsDueDate);
    }

    [Fact]
    public void A_due_day_out_of_range_blocks_saving()
    {
        var editor = NewEditor(ItemKind.Expense);
        editor.Name = "Gym";
        editor.SelectedDue = editor.DueOptions.Single(o => o.Kind == DueKind.DayOfMonth);

        editor.DueDayText = "40";

        Assert.NotNull(editor.DueError);
        Assert.False(editor.CanSave);
    }

    [Fact]
    public void Groups_offered_match_the_kind_and_currency()
    {
        var editor = NewEditor(ItemKind.Expense);
        Assert.Contains(editor.GroupOptions, o => o.Id == Bills.Id);

        editor.SelectedGroup = editor.GroupOptions.Single(o => o.Id == Bills.Id);
        editor.CurrencyText = "USD";

        Assert.DoesNotContain(editor.GroupOptions, o => o.Id == Bills.Id);
        Assert.Null(editor.SelectedGroup.Id);
        Assert.False(editor.SelectedGroup.IsNew);

        editor.CurrencyText = "TRY";
        editor.SelectedKind = editor.KindOptions.Single(o => o.Kind == ItemKind.Income);
        Assert.DoesNotContain(editor.GroupOptions, o => o.Id == Bills.Id);
    }

    [Fact]
    public void Saving_a_new_item_stores_it_and_closes_the_dialog()
    {
        var editor = NewEditor(ItemKind.Expense);
        editor.Name = "Gym";
        editor.AmountText = "1200";
        editor.SelectedDue = editor.DueOptions.Single(o => o.Kind == DueKind.DayOfMonth);
        editor.DueDayText = "3";
        editor.SelectedEnd = editor.EndOptions.Single(o => o.Kind == EndKind.AfterOccurrences);
        editor.EndCountText = "12";

        editor.SaveCommand.Execute(null);

        var gym = Store.LoadItems().Single(i => i.Name == "Gym");
        Assert.Equal(ItemKind.Expense, gym.Kind);
        Assert.Equal(Try, gym.Currency);
        Assert.Equal(1200m, gym.PlannedAmount!.Value.Amount);
        Assert.Equal(Schedule.MonthBased(Frequency.Monthly, new BudgetMonth(2026, 6), 3, ScheduleEnd.AfterOccurrences(12)), gym.Schedule);
        Assert.Null(Screen.Editor);
    }

    [Fact]
    public void Saving_with_a_new_group_creates_the_group_with_the_items_kind_and_currency()
    {
        var editor = NewEditor(ItemKind.Expense);
        editor.Name = "Spotify";
        editor.CurrencyText = "USD";
        editor.SelectedGroup = editor.GroupOptions.Single(o => o.IsNew);
        Assert.True(editor.ShowsNewGroup);
        Assert.NotNull(editor.GroupError);

        editor.NewGroupName = "Subscriptions";
        editor.SaveCommand.Execute(null);

        var group = Store.LoadGroups().Single(g => g.Name == "Subscriptions");
        Assert.Equal(ItemKind.Expense, group.Kind);
        Assert.Equal(Usd, group.Currency);
        Assert.Equal(group.Id, Store.LoadItems().Single(i => i.Name == "Spotify").Group);
    }

    [Fact]
    public void A_new_group_name_already_used_by_a_sibling_is_refused()
    {
        var editor = NewEditor(ItemKind.Expense);
        editor.Name = "Gas";
        editor.SelectedGroup = editor.GroupOptions.Single(o => o.IsNew);

        editor.NewGroupName = "bills";

        Assert.NotNull(editor.GroupError);
        Assert.False(editor.CanSave);
    }

    [Fact]
    public void Editing_fills_the_fields_from_the_item()
    {
        var editor = EditorFor(Electricity);

        Assert.False(editor.IsNew);
        Assert.Equal("Electricity", editor.Name);
        Assert.Equal(Bills.Id, editor.SelectedGroup.Id);
        Assert.Equal("900", editor.AmountText);
        Assert.Equal(1, editor.SelectedStartMonth.Month);
    }

    [Fact]
    public void Saving_an_edit_updates_the_item()
    {
        var editor = EditorFor(Electricity);
        editor.AmountText = "950";

        editor.SaveCommand.Execute(null);

        Assert.Equal(950m, Store.LoadItem(Electricity.Id).PlannedAmount!.Value.Amount);
    }

    [Fact]
    public void A_realized_item_locks_kind_and_currency_and_cannot_be_deleted()
    {
        var editor = EditorFor(Rent);

        Assert.True(editor.IsLocked);
        Assert.False(editor.CanDelete);
        Assert.False(editor.ShowsDeleteButton);
        Assert.True(editor.ShowsDeleteBlocked);
    }

    [Fact]
    public void An_unrealized_item_is_deleted_after_confirmation()
    {
        var editor = EditorFor(Electricity);
        Assert.True(editor.CanDelete);
        Assert.False(editor.IsLocked);

        editor.DeleteCommand.Execute(null);
        Assert.True(editor.ConfirmingDelete);
        Assert.False(editor.ShowsDeleteButton);
        editor.CancelDeleteCommand.Execute(null);
        Assert.False(editor.ConfirmingDelete);

        editor.DeleteCommand.Execute(null);
        editor.ConfirmDeleteCommand.Execute(null);

        Assert.DoesNotContain(Store.LoadItems(), i => i.Id == Electricity.Id);
        Assert.Null(Screen.Editor);
    }

    [Fact]
    public void Cancel_closes_without_saving()
    {
        var editor = EditorFor(Electricity);
        editor.AmountText = "1";

        editor.CancelCommand.Execute(null);

        Assert.Null(Screen.Editor);
        Assert.Equal(900m, Store.LoadItem(Electricity.Id).PlannedAmount!.Value.Amount);
    }
}
```

`tests/HomeCoffer.App.Tests/PaymentTrackingEditorTests.cs`:

```csharp
using HomeCoffer.App.ViewModels;
using HomeCoffer.Domain.Scheduling;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.App.Tests;

public sealed class PaymentTrackingEditorTests : EditorFixture
{
    [Fact]
    public void Each_section_heading_adds_an_item_of_its_kind()
    {
        var sections = Screen.Rows.OfType<SectionRowViewModel>().ToArray();

        sections[0].AddCommand.Execute(null);
        Assert.Equal(ItemKind.Income, Screen.Editor!.SelectedKind.Kind);

        sections[1].AddCommand.Execute(null);
        Assert.Equal(ItemKind.Expense, Screen.Editor!.SelectedKind.Kind);
    }

    [Fact]
    public void An_item_row_opens_its_editor_and_a_group_row_does_not()
    {
        var lines = Screen.Rows.OfType<LineRowViewModel>().ToArray();
        var rent = lines.Single(l => l.Label == "Rent");

        Assert.True(rent.IsItem);
        rent.EditCommand!.Execute(null);
        Assert.Equal("Rent", Screen.Editor!.Name);
        Assert.Null(lines.Single(l => l.Label == "Bills").EditCommand);
    }

    [Fact]
    public void An_item_hidden_in_this_year_is_announced_after_saving()
    {
        var editor = NewEditor(ItemKind.Expense);
        editor.Name = "Car insurance";
        editor.AmountText = "14000";
        editor.SelectedFrequency = editor.FrequencyOptions.Single(o => o.Frequency == Frequency.Yearly);
        editor.StartYear = 2027;

        editor.SaveCommand.Execute(null);

        Assert.NotNull(Screen.Notice);
        Screen.DismissNoticeCommand.Execute(null);
        Assert.Null(Screen.Notice);
    }

    [Fact]
    public void No_notice_when_the_item_is_visible_or_show_all_is_on()
    {
        var visible = NewEditor(ItemKind.Expense);
        visible.Name = "Gym";
        visible.AmountText = "1200";
        visible.SaveCommand.Execute(null);
        Assert.Null(Screen.Notice);

        Screen.ShowAll = true;
        var hidden = NewEditor(ItemKind.Expense);
        hidden.Name = "Repairs";
        hidden.SaveCommand.Execute(null);
        Assert.Null(Screen.Notice);
    }

    [Fact]
    public void Saved_and_deleted_items_show_in_the_grid_right_away()
    {
        var editor = NewEditor(ItemKind.Expense);
        editor.Name = "Gym";
        editor.AmountText = "1200";
        editor.SaveCommand.Execute(null);
        Assert.Contains(Screen.Rows.OfType<LineRowViewModel>(), l => l.Label == "Gym");

        Screen.EditItem(Store.LoadItems().Single(i => i.Name == "Gym").Id);
        Screen.Editor!.DeleteCommand.Execute(null);
        Screen.Editor!.ConfirmDeleteCommand.Execute(null);
        Assert.DoesNotContain(Screen.Rows.OfType<LineRowViewModel>(), l => l.Label == "Gym");
    }
}
```

- [ ] **Step 4: Run the tests to verify they fail**

Run: `dotnet test --project tests/HomeCoffer.App.Tests`
Expected: build FAILS: `AddItem`, `Editor`, `ItemEditorViewModel`, `SectionRowViewModel.AddCommand`, `LineRowViewModel.IsItem` … not found.

- [ ] **Step 5: Add the option records**

`src/HomeCoffer.App/ViewModels/EditorOptions.cs`:

```csharp
using HomeCoffer.Domain.Scheduling;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.App.ViewModels;

// Entries of the item dialog's lists. ToString gives the label, so combo boxes need no item template.

public sealed record KindOption(ItemKind Kind, string Label)
{
    public override string ToString() => Label;
}

public sealed record FrequencyOption(Frequency Frequency, string Label)
{
    public override string ToString() => Label;
}

public sealed record MonthOption(int Month, string Label)
{
    public override string ToString() => Label;
}

public sealed record DueOption(DueKind Kind, string Label)
{
    public override string ToString() => Label;
}

public sealed record EndOption(EndKind Kind, string Label)
{
    public override string ToString() => Label;
}

/// <summary>A group to put the item in; <see cref="Id"/> null with <see cref="IsNew"/> false means no group.</summary>
public sealed record GroupOption(GroupId? Id, string Label, bool IsNew)
{
    public override string ToString() => Label;

    public bool SameChoice(GroupOption? other) => other is not null && other.Id == Id && other.IsNew == IsNew;
}
```

- [ ] **Step 6: Implement `ItemEditorViewModel`**

`src/HomeCoffer.App/ViewModels/ItemEditorViewModel.cs`:

```csharp
using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Data;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Scheduling;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.App.ViewModels;

/// <summary>
/// The item dialog: adds or edits an item, optionally creating its group, and deletes items that were never
/// realized. Every input change re-validates the form through <see cref="ItemDraft"/>.
/// </summary>
public sealed partial class ItemEditorViewModel : ObservableObject
{
    private static readonly HashSet<string> Inputs = new(StringComparer.Ordinal)
    {
        nameof(Name), nameof(SelectedKind), nameof(CurrencyText), nameof(SelectedGroup), nameof(NewGroupName),
        nameof(SelectedParent), nameof(SelectedFrequency), nameof(AmountText), nameof(SelectedStartMonth), nameof(StartYear),
        nameof(StartDate), nameof(SelectedDue), nameof(DueDayText), nameof(DueDate), nameof(SelectedEnd), nameof(EndDate),
        nameof(EndCountText),
    };

    private readonly BudgetStore _store;
    private readonly PaymentTrackingViewModel _screen;
    private readonly ItemId? _itemId;
    private readonly IReadOnlyList<Group> _groups;
    private readonly IReadOnlyList<CurrencyOption> _currencies;
    private Currency _currency;
    private ItemDraft? _draft;
    private bool _nameTouched;
    private bool _ready;

    private ItemEditorViewModel(BudgetStore store, PaymentTrackingViewModel screen, ItemId? itemId, ItemDraft draft, bool hasRealizedCells)
    {
        _store = store;
        _screen = screen;
        _itemId = itemId;
        _groups = store.LoadGroups();
        _currencies = CurrencyCatalog.Options(store.LoadItems().Select(i => i.Currency));
        _currency = draft.Currency;

        IsNew = itemId is null;
        Title = IsNew ? Strings.Editor_NewTitle : DisplayText.Format(Strings.Editor_EditTitle, draft.Name);
        IsLocked = ItemRules.KindAndCurrencyLocked(hasRealizedCells);
        CanDelete = !IsNew && ItemRules.CanDelete(hasRealizedCells);
        ShowsDeleteBlocked = !IsNew && !CanDelete;
        ShowsDeleteButton = CanDelete;
        CurrencyChoices = _currencies.Select(c => c.Display).ToArray();
        KindOptions = [new(ItemKind.Income, Strings.Kind_Income), new(ItemKind.Expense, Strings.Kind_Expense)];
        FrequencyOptions = Enum.GetValues<Frequency>().Select(f => new FrequencyOption(f, DisplayText.Frequency(f))).ToArray();
        MonthOptions = Enumerable.Range(1, 12)
            .Select(m => new MonthOption(m, CultureInfo.CurrentCulture.DateTimeFormat.GetMonthName(m)))
            .ToArray();
        EndOptions =
        [
            new(EndKind.Never, Strings.End_Never),
            new(EndKind.OnDate, Strings.End_OnDate),
            new(EndKind.AfterOccurrences, Strings.End_AfterOccurrences),
        ];

        Name = draft.Name;
        SelectedKind = KindOptions.Single(o => o.Kind == draft.Kind);
        CurrencyText = _currencies.FirstOrDefault(c => c.Currency == draft.Currency)?.Display ?? draft.Currency.Code;
        SelectedFrequency = FrequencyOptions.Single(o => o.Frequency == draft.Frequency);
        AmountText = draft.PlannedAmount?.ToString(CultureInfo.CurrentCulture) ?? "";
        SelectedStartMonth = MonthOptions[draft.StartMonth.Month - 1];
        StartYear = draft.StartMonth.Year;
        StartDate = draft.StartDate.ToDateTime(TimeOnly.MinValue);
        DueDayText = draft.DueDay?.ToString(CultureInfo.CurrentCulture) ?? "";
        DueDate = draft.DueDate?.ToDateTime(TimeOnly.MinValue);
        SelectedEnd = EndOptions.Single(o => o.Kind == draft.End);
        EndDate = draft.EndDate?.ToDateTime(TimeOnly.MinValue);
        EndCountText = draft.EndCount?.ToString(CultureInfo.CurrentCulture) ?? "";
        RebuildGroupOptions(draft.Group is { } g ? new GroupOption(g, "", IsNew: false) : null);
        RebuildDueOptions(draft.Due);

        _ready = true;
        Update();
    }

    public string Title { get; }

    public bool IsNew { get; }

    /// <summary>Kind and currency cannot change: the item has realized cells.</summary>
    public bool IsLocked { get; }

    public bool CanDelete { get; }

    public bool ShowsDeleteBlocked { get; }

    public IReadOnlyList<KindOption> KindOptions { get; }

    public IReadOnlyList<string> CurrencyChoices { get; }

    public IReadOnlyList<FrequencyOption> FrequencyOptions { get; }

    public IReadOnlyList<MonthOption> MonthOptions { get; }

    public IReadOnlyList<EndOption> EndOptions { get; }

    [ObservableProperty]
    public partial IReadOnlyList<GroupOption> GroupOptions { get; private set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<GroupOption> ParentOptions { get; private set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<DueOption> DueOptions { get; private set; } = [];

    [ObservableProperty]
    public partial string Name { get; set; } = "";

    [ObservableProperty]
    public partial KindOption SelectedKind { get; set; } = null!; // set in the constructor

    [ObservableProperty]
    public partial string CurrencyText { get; set; } = "";

    [ObservableProperty]
    public partial GroupOption? SelectedGroup { get; set; }

    [ObservableProperty]
    public partial string NewGroupName { get; set; } = "";

    [ObservableProperty]
    public partial GroupOption? SelectedParent { get; set; }

    [ObservableProperty]
    public partial FrequencyOption SelectedFrequency { get; set; } = null!; // set in the constructor

    [ObservableProperty]
    public partial string AmountText { get; set; } = "";

    [ObservableProperty]
    public partial MonthOption SelectedStartMonth { get; set; } = null!; // set in the constructor

    [ObservableProperty]
    public partial decimal? StartYear { get; set; }

    [ObservableProperty]
    public partial DateTime? StartDate { get; set; }

    [ObservableProperty]
    public partial DueOption? SelectedDue { get; set; }

    [ObservableProperty]
    public partial string DueDayText { get; set; } = "";

    [ObservableProperty]
    public partial DateTime? DueDate { get; set; }

    [ObservableProperty]
    public partial EndOption SelectedEnd { get; set; } = null!; // set in the constructor

    [ObservableProperty]
    public partial DateTime? EndDate { get; set; }

    [ObservableProperty]
    public partial string EndCountText { get; set; } = "";

    [ObservableProperty]
    public partial bool ConfirmingDelete { get; private set; }

    [ObservableProperty]
    public partial bool ShowsDeleteButton { get; private set; }

    [ObservableProperty]
    public partial bool ShowsNewGroup { get; private set; }

    [ObservableProperty]
    public partial bool ShowsStartMonth { get; private set; }

    [ObservableProperty]
    public partial bool ShowsStartDate { get; private set; }

    [ObservableProperty]
    public partial bool ShowsDue { get; private set; }

    [ObservableProperty]
    public partial bool ShowsDueDay { get; private set; }

    [ObservableProperty]
    public partial bool ShowsDueDate { get; private set; }

    [ObservableProperty]
    public partial bool ShowsEnd { get; private set; }

    [ObservableProperty]
    public partial bool ShowsEndDate { get; private set; }

    [ObservableProperty]
    public partial bool ShowsEndCount { get; private set; }

    [ObservableProperty]
    public partial string? NameError { get; private set; }

    [ObservableProperty]
    public partial string? CurrencyError { get; private set; }

    [ObservableProperty]
    public partial string? GroupError { get; private set; }

    [ObservableProperty]
    public partial string? AmountError { get; private set; }

    [ObservableProperty]
    public partial string? StartError { get; private set; }

    [ObservableProperty]
    public partial string? DueError { get; private set; }

    [ObservableProperty]
    public partial string? EndError { get; private set; }

    [ObservableProperty]
    public partial string? SaveError { get; private set; }

    [ObservableProperty]
    public partial bool CanSave { get; private set; }

    internal static ItemEditorViewModel ForNew(BudgetStore store, PaymentTrackingViewModel screen, ItemKind kind)
    {
        var currency = CurrencyCatalog.DefaultFor(store.LoadItems().Select(i => i.Currency));
        return new ItemEditorViewModel(store, screen, null, ItemDraft.New(kind, currency, screen.Today, store.Calendar), hasRealizedCells: false);
    }

    internal static ItemEditorViewModel ForExisting(BudgetStore store, PaymentTrackingViewModel screen, ItemId id) =>
        new(store, screen, id, ItemDraft.FromItem(store.LoadItem(id), store.Calendar), store.HasRealizedCells(id));

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (!_ready || e.PropertyName is not { } name || !Inputs.Contains(name))
        {
            return;
        }

        _ready = false; // list rebuilds below change selections; validate once at the end
        try
        {
            _nameTouched |= name == nameof(Name);
            if (name == nameof(SelectedFrequency))
            {
                RebuildDueOptions(SelectedDue?.Kind ?? DueKind.None);
            }

            if (name is nameof(SelectedKind) or nameof(CurrencyText))
            {
                _currency = CurrencyCatalog.Find(_currencies, CurrencyText)?.Currency ?? _currency;
                RebuildGroupOptions(SelectedGroup);
            }
        }
        finally
        {
            _ready = true;
        }

        Update();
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
            if (SelectedGroup is { IsNew: true })
            {
                var group = new Group(GroupId.New(), NewGroupName.Trim(), draft.Kind, draft.Currency, SelectedParent?.Id);
                _store.AddGroup(group);
                draft = draft with { Group = group.Id };
            }

            var id = _itemId ?? ItemId.New();
            var item = draft.ToItem(id, _store.Calendar);
            if (_itemId is null)
            {
                _store.AddItem(item);
            }
            else
            {
                _store.UpdateItem(item);
            }

            _screen.ItemSaved(id);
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
        if (_itemId is not { } id || !CanDelete)
        {
            return;
        }

        try
        {
            _store.DeleteItem(id);
            _screen.ItemDeleted();
        }
        catch (InvalidOperationException)
        {
            SaveError = Strings.Editor_SaveFailed;
        }
    }

    /// <summary>Recomputes visible fields, errors and the draft from the current inputs.</summary>
    private void Update()
    {
        if (!_ready)
        {
            return;
        }

        var frequency = SelectedFrequency.Frequency;
        var oneTime = frequency == Frequency.OneTime;
        var dayBased = frequency is Frequency.Weekly or Frequency.Biweekly;
        var due = SelectedDue?.Kind ?? DueKind.None;
        ShowsStartMonth = !dayBased;
        ShowsStartDate = dayBased;
        ShowsDue = !dayBased;
        ShowsDueDay = !dayBased && !oneTime && due == DueKind.DayOfMonth;
        ShowsDueDate = oneTime && due == DueKind.Date;
        ShowsEnd = !oneTime;
        ShowsEndDate = ShowsEnd && SelectedEnd.Kind == EndKind.OnDate;
        ShowsEndCount = ShowsEnd && SelectedEnd.Kind == EndKind.AfterOccurrences;
        ShowsNewGroup = SelectedGroup is { IsNew: true };

        CurrencyError = CurrencyCatalog.Find(_currencies, CurrencyText) is null ? Strings.Editor_CurrencyUnknown : null;
        var amount = ParseDecimal(AmountText, out var amountInvalid);
        var dueDay = ParseInt(DueDayText, out var dueDayInvalid);
        var endCount = ParseInt(EndCountText, out var endCountInvalid);
        StartError = (dayBased ? StartDate is null : StartYear is null) ? Strings.Editor_StartRequired : null;

        var draft = new ItemDraft
        {
            Name = Name,
            Kind = SelectedKind.Kind,
            Currency = _currency,
            Group = SelectedGroup is { IsNew: false, Id: { } groupId } ? groupId : null,
            Frequency = frequency,
            PlannedAmount = amount,
            StartMonth = new BudgetMonth(StartYear is { } year ? (int)Math.Clamp(year, 1, 9999) : _screen.Today.Year, SelectedStartMonth.Month),
            StartDate = StartDate is { } start ? DateOnly.FromDateTime(start) : _screen.Today,
            Due = due,
            DueDay = dueDay,
            DueDate = DueDate is { } dueDate ? DateOnly.FromDateTime(dueDate) : null,
            End = SelectedEnd.Kind,
            EndDate = EndDate is { } endDate ? DateOnly.FromDateTime(endDate) : null,
            EndCount = endCount,
        };
        var errors = draft.Validate(_store.Calendar);
        string? ErrorOf(DraftField field) => errors.Where(e => e.Field == field).Select(Message).FirstOrDefault();

        NameError = _nameTouched || !IsNew ? ErrorOf(DraftField.Name) : null;
        AmountError = amountInvalid ? Strings.Editor_InvalidNumber : ErrorOf(DraftField.PlannedAmount);
        DueError = dueDayInvalid && ShowsDueDay ? Strings.Editor_InvalidNumber : ErrorOf(DraftField.Due);
        EndError = endCountInvalid && ShowsEndCount ? Strings.Editor_InvalidNumber : ErrorOf(DraftField.End);
        GroupError = !ShowsNewGroup ? null
            : string.IsNullOrWhiteSpace(NewGroupName) ? Strings.Editor_GroupNameRequired
            : ItemRules.IsGroupNameTaken(NewGroupName, SelectedKind.Kind, SelectedParent?.Id, _groups) ? Strings.Editor_GroupNameTaken
            : null;

        _draft = draft;
        CanSave = errors.Count == 0 && CurrencyError is null && StartError is null && GroupError is null && !amountInvalid
            && !(dueDayInvalid && ShowsDueDay) && !(endCountInvalid && ShowsEndCount);
    }

    /// <summary>Groups that fit the current kind and currency; keeps the selection when it still fits.</summary>
    private void RebuildGroupOptions(GroupOption? current)
    {
        var byId = _groups.ToDictionary(g => g.Id);
        var compatible = ItemRules.CompatibleGroups(SelectedKind.Kind, _currency, _groups)
            .Select(g => new GroupOption(g.Id, PathOf(g, byId), IsNew: false))
            .OrderBy(o => o.Label, StringComparer.CurrentCulture)
            .ToArray();
        var none = new GroupOption(null, Strings.Editor_NoGroup, IsNew: false);
        GroupOptions = [none, .. compatible, new GroupOption(null, Strings.Editor_NewGroup, IsNew: true)];
        SelectedGroup = GroupOptions.FirstOrDefault(o => o.SameChoice(current)) ?? none;

        var previousParent = SelectedParent;
        ParentOptions = [new GroupOption(null, Strings.Editor_NoParent, IsNew: false), .. compatible];
        SelectedParent = ParentOptions.FirstOrDefault(o => o.SameChoice(previousParent)) ?? ParentOptions[0];
    }

    private void RebuildDueOptions(DueKind preferred)
    {
        DueOption[] options = SelectedFrequency.Frequency switch
        {
            Frequency.OneTime => [new(DueKind.None, Strings.Due_None), new(DueKind.Date, Strings.Due_Date)],
            Frequency.Weekly or Frequency.Biweekly => [new(DueKind.None, Strings.Due_None)],
            _ => [new(DueKind.None, Strings.Due_None), new(DueKind.DayOfMonth, Strings.Due_Day)],
        };
        DueOptions = options;
        SelectedDue = options.FirstOrDefault(o => o.Kind == preferred) ?? options[0];
    }

    private static string PathOf(Group group, Dictionary<GroupId, Group> byId)
    {
        var names = new List<string> { group.Name };
        for (var current = group; current.Parent is { } parent && byId.TryGetValue(parent, out var next); current = next)
        {
            names.Insert(0, next.Name);
        }

        return string.Join(" › ", names);
    }

    private static string Message(DraftError error) => (error.Field, error.Problem) switch
    {
        (DraftField.Name, _) => Strings.Editor_NameRequired,
        (DraftField.PlannedAmount, _) => Strings.Editor_AmountPositive,
        (DraftField.Due, DraftProblem.Required) => Strings.Editor_DueRequired,
        (DraftField.Due, DraftProblem.OutOfRange) => Strings.Editor_DueDayRange,
        (DraftField.Due, _) => Strings.Editor_DueOutsideMonth,
        (DraftField.End, DraftProblem.Required) => Strings.Editor_EndRequired,
        (DraftField.End, DraftProblem.BeforeStart) => Strings.Editor_EndBeforeStart,
        _ => Strings.Editor_EndCountPositive,
    };

    private static decimal? ParseDecimal(string text, out bool invalid)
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

    private static int? ParseInt(string text, out bool invalid)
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

Notes for the implementer:
- If an analyzer flags `CA1031`/`CA1062`-style issues, fix them without broad `catch (Exception)`.

- [ ] **Step 7: Wire the screen**

In `src/HomeCoffer.App/ViewModels/PaymentTrackingViewModel.cs`:

Add properties after `Details`:

```csharp
    [ObservableProperty]
    public partial ItemEditorViewModel? Editor { get; set; }

    /// <summary>A one-line message above the grid (for example: the saved item is hidden this year).</summary>
    [ObservableProperty]
    public partial string? Notice { get; set; }
```

Replace `partial void OnShowAllChanged(bool value) => Rebuild();` with:

```csharp
    partial void OnShowAllChanged(bool value)
    {
        Notice = null;
        Rebuild();
    }
```

In `Rebuild()`, replace the two `AddSection` lines with:

```csharp
        AddSection(Strings.Section_Income, ItemKind.Income, _grid.IncomeRows, months);
        AddSection(Strings.Section_Expense, ItemKind.Expense, _grid.ExpenseRows, months);
```

Replace the `AddSection` method with:

```csharp
    private void AddSection(string title, ItemKind kind, IReadOnlyList<GridRow> rows, IReadOnlyList<BudgetMonth> months)
    {
        Rows.Add(new SectionRowViewModel(title, DisplayText.Format(Strings.Section_AddItemTo, title), new RelayCommand(() => AddItem(kind))));
        foreach (var row in rows)
        {
            AddRow(row, months);
        }
    }
```

Add these members before `[RelayCommand] private void Close()`:

```csharp
    internal void AddItem(ItemKind kind)
    {
        Notice = null;
        Editor = ItemEditorViewModel.ForNew(_store, this, kind);
    }

    internal void EditItem(ItemId item)
    {
        Notice = null;
        Editor = ItemEditorViewModel.ForExisting(_store, this, item);
    }

    internal void CloseEditor() => Editor = null;

    /// <summary>After a save: close the dialog, redraw, and say so if the item has nothing to show this year.</summary>
    internal void ItemSaved(ItemId item)
    {
        Editor = null;
        Rebuild();
        Notice = !ShowAll && !Contains(_grid!.IncomeRows, item) && !Contains(_grid.ExpenseRows, item)
            ? Strings.Notice_HiddenAfterSave
            : null;
    }

    internal void ItemDeleted()
    {
        Editor = null;
        Rebuild();
    }

    [RelayCommand]
    private void DismissNotice() => Notice = null;

    private static bool Contains(IEnumerable<GridRow> rows, ItemId item) =>
        rows.Any(row => row switch
        {
            ItemRow line => line.Item.Id == item,
            GroupRow group => Contains(group.Children, item),
            _ => false,
        });
```

Replace the record at the bottom of the file with:

```csharp
/// <summary>A section heading such as INCOME, with its "+ Add item" command.</summary>
public sealed record SectionRowViewModel(string Title, string AddLabel, IRelayCommand AddCommand);
```

In `src/HomeCoffer.App/ViewModels/LineRowViewModel.cs`, add after `ToggleCommand`:

```csharp
    public bool IsItem => !IsGroup;

    /// <summary>Opens the item dialog; null on group lines.</summary>
    public IRelayCommand? EditCommand { get; private init; }

    public string EditLabel { get; private init; } = "";
```

and in `ForItem`, replace the `return` statement with:

```csharp
        return new LineRowViewModel(item.Name, $"{schedule} · {item.Currency.Code}", row.Depth, cells, DisplayText.Amount(row.AnnualTotal))
        {
            EditCommand = new RelayCommand(() => screen.EditItem(item.Id)),
            EditLabel = DisplayText.Format(Strings.Row_Edit, item.Name),
        };
```

- [ ] **Step 8: Run all tests to verify they pass**

Run: `dotnet test --solution HomeCoffer.slnx`
Expected: all PASS, no warnings. (The app still builds: the view does not bind the new members yet, and `SectionRowViewModel.Title` is unchanged.)

- [ ] **Step 9: Commit**

```bash
git add src/HomeCoffer.App tests/HomeCoffer.App.Tests
git commit -m "Add the item editor view model

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Task 5: The item dialog on screen

**Files:**
- Modify: `src/HomeCoffer.App/Views/PaymentTrackingView.axaml`

**Interfaces:**
- Consumes: everything listed under "Produces" in Task 4.
- Produces: the visible feature. No new code API.

- [ ] **Step 1: Shared field styles**

Inside `<UserControl.Styles>`, add:

```xml
    <!-- Item dialog fields -->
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
```

- [ ] **Step 2: "+ Add item" on section headings**

Replace the `SectionRowViewModel` data template with:

```xml
                <DataTemplate DataType="vm:SectionRowViewModel">
                  <Border Background="#EEF2F7" BorderBrush="#D8DEE7" BorderThickness="0,1" Padding="16,6">
                    <StackPanel Orientation="Horizontal" Spacing="16">
                      <TextBlock Text="{Binding Title}" FontSize="12" FontWeight="Bold" LetterSpacing="1" Foreground="#1E3A5F"
                                 VerticalAlignment="Center" />
                      <Button Content="{x:Static res:Strings.Section_AddItem}" Command="{Binding AddCommand}"
                              AutomationProperties.Name="{Binding AddLabel}"
                              Height="32" Padding="12,0" FontSize="13" FontWeight="SemiBold" Foreground="#1E3A5F"
                              Background="White" BorderBrush="#C3CCD9" BorderThickness="1" CornerRadius="6"
                              VerticalContentAlignment="Center" />
                    </StackPanel>
                  </Border>
                </DataTemplate>
```

- [ ] **Step 3: Clickable item row header**

In the `LineRowViewModel` template, replace the label `StackPanel` (the one with `Spacing="2"` holding `Label` and `Subtitle`) with two alternatives — groups keep the plain text, items get a button:

```xml
                          <StackPanel Spacing="2" VerticalAlignment="Center" IsVisible="{Binding IsGroup}">
                            <TextBlock Text="{Binding Label}" FontWeight="Medium" Foreground="#111827" TextTrimming="CharacterEllipsis" />
                            <TextBlock Text="{Binding Subtitle}" FontSize="11" Foreground="#4B5563" TextTrimming="CharacterEllipsis" />
                          </StackPanel>
                          <Button IsVisible="{Binding IsItem}" Command="{Binding EditCommand}"
                                  AutomationProperties.Name="{Binding EditLabel}" ToolTip.Tip="{Binding EditLabel}"
                                  Background="Transparent" Padding="4,2" MaxWidth="230" HorizontalContentAlignment="Left">
                            <StackPanel Spacing="2">
                              <TextBlock Text="{Binding Label}" FontWeight="Medium" Foreground="#111827" TextTrimming="CharacterEllipsis" />
                              <TextBlock Text="{Binding Subtitle}" FontSize="11" Foreground="#4B5563" TextTrimming="CharacterEllipsis" />
                            </StackPanel>
                          </Button>
```

(The old label had `Classes.groupLabel="{Binding IsGroup}"`; no style uses that class — confirm with `grep -n groupLabel src/HomeCoffer.App` — so it is dropped.)

- [ ] **Step 4: Notice banner**

After the demo banner `Border` (`PaymentTracking_DemoBanner`), add:

```xml
      <Border DockPanel.Dock="Top" Background="#F0FDF4" BorderBrush="#86EFAC" BorderThickness="1" CornerRadius="8" Padding="12,4,4,4"
              Margin="0,0,0,10" IsVisible="{Binding Notice, Converter={x:Static ObjectConverters.IsNotNull}}">
        <Grid ColumnDefinitions="*,Auto">
          <TextBlock Text="{Binding Notice}" Foreground="#14532D" FontSize="13" TextWrapping="Wrap" VerticalAlignment="Center" />
          <Button Grid.Column="1" Content="✕" Width="36" Height="36" Background="Transparent" Command="{Binding DismissNoticeCommand}"
                  AutomationProperties.Name="{x:Static res:Strings.Modal_Close}" />
        </Grid>
      </Border>
```

- [ ] **Step 5: Cell details overlay as a ContentControl**

Replace the opening of the details overlay:

```xml
    <Border Background="#73111827" IsVisible="{Binding Details, Converter={x:Static ObjectConverters.IsNotNull}}">
      <Border Background="White" CornerRadius="14" MaxWidth="560" Margin="16" Padding="20" VerticalAlignment="Center"
              BoxShadow="0 20 50 0 #40000000" DataContext="{Binding Details}" x:DataType="vm:CellDetailsViewModel">
```

with:

```xml
    <ContentControl Content="{Binding Details}">
      <ContentControl.ContentTemplate>
        <DataTemplate x:DataType="vm:CellDetailsViewModel">
    <Border Background="#73111827">
      <Border Background="White" CornerRadius="14" MaxWidth="560" Margin="16" Padding="20" VerticalAlignment="Center"
              BoxShadow="0 20 50 0 #40000000">
```

and its closing `    </Border>` (the outer one, right before `  </Panel>`) with:

```xml
    </Border>
        </DataTemplate>
      </ContentControl.ContentTemplate>
    </ContentControl>
```

The close button's binding (`$parent[UserControl].((vm:PaymentTrackingViewModel)DataContext).CloseCommand`) keeps working inside the template. Re-indent the block afterwards so it reads cleanly.

- [ ] **Step 6: The item dialog**

Add after the details `ContentControl`, before `  </Panel>`:

```xml
    <!-- Item dialog (modal) -->
    <ContentControl Content="{Binding Editor}">
      <ContentControl.ContentTemplate>
        <DataTemplate x:DataType="vm:ItemEditorViewModel">
          <Border Background="#73111827">
            <Border Background="White" CornerRadius="14" MaxWidth="640" Margin="16" Padding="20" VerticalAlignment="Center"
                    BoxShadow="0 20 50 0 #40000000">
              <ScrollViewer MaxHeight="820">
                <StackPanel Spacing="14">
                  <Grid ColumnDefinitions="*,Auto">
                    <TextBlock Text="{Binding Title}" FontSize="18" FontWeight="Bold" Foreground="#111827" TextWrapping="Wrap"
                               VerticalAlignment="Center" />
                    <Button Grid.Column="1" Content="✕" Width="44" Height="44" Background="Transparent" Command="{Binding CancelCommand}"
                            AutomationProperties.Name="{x:Static res:Strings.Modal_Close}" HotKey="Escape" />
                  </Grid>

                  <Grid ColumnDefinitions="*,*" RowDefinitions="Auto,Auto,Auto,Auto,Auto,Auto,Auto" ColumnSpacing="12" RowSpacing="12">
                    <!-- Name -->
                    <StackPanel Grid.ColumnSpan="2" Spacing="4">
                      <TextBlock Classes="fieldLabel" Text="{x:Static res:Strings.Editor_Name}" />
                      <TextBox Text="{Binding Name}" AutomationProperties.Name="{x:Static res:Strings.Editor_Name}" />
                      <TextBlock Classes="fieldError" Text="{Binding NameError}"
                                 IsVisible="{Binding NameError, Converter={x:Static ObjectConverters.IsNotNull}}" />
                    </StackPanel>

                    <!-- Kind and currency -->
                    <StackPanel Grid.Row="1" Spacing="4">
                      <TextBlock Classes="fieldLabel" Text="{x:Static res:Strings.Editor_Kind}" />
                      <ComboBox ItemsSource="{Binding KindOptions}" SelectedItem="{Binding SelectedKind}" IsEnabled="{Binding !IsLocked}"
                                HorizontalAlignment="Stretch" AutomationProperties.Name="{x:Static res:Strings.Editor_Kind}" />
                    </StackPanel>
                    <StackPanel Grid.Row="1" Grid.Column="1" Spacing="4">
                      <TextBlock Classes="fieldLabel" Text="{x:Static res:Strings.Editor_Currency}" />
                      <AutoCompleteBox ItemsSource="{Binding CurrencyChoices}" Text="{Binding CurrencyText}" FilterMode="Contains"
                                       MinimumPrefixLength="1" IsEnabled="{Binding !IsLocked}"
                                       AutomationProperties.Name="{x:Static res:Strings.Editor_Currency}" />
                      <TextBlock Classes="fieldError" Text="{Binding CurrencyError}"
                                 IsVisible="{Binding CurrencyError, Converter={x:Static ObjectConverters.IsNotNull}}" />
                    </StackPanel>
                    <TextBlock Grid.Row="2" Grid.ColumnSpan="2" Text="{x:Static res:Strings.Editor_LockedHint}" IsVisible="{Binding IsLocked}"
                               FontSize="12" Foreground="#4B5563" TextWrapping="Wrap" />

                    <!-- Group -->
                    <StackPanel Grid.Row="3" Grid.ColumnSpan="2" Spacing="4">
                      <TextBlock Classes="fieldLabel" Text="{x:Static res:Strings.Editor_Group}" />
                      <ComboBox ItemsSource="{Binding GroupOptions}" SelectedItem="{Binding SelectedGroup}" HorizontalAlignment="Stretch"
                                AutomationProperties.Name="{x:Static res:Strings.Editor_Group}" />
                      <Grid ColumnDefinitions="*,*" ColumnSpacing="12" IsVisible="{Binding ShowsNewGroup}">
                        <TextBox Text="{Binding NewGroupName}" PlaceholderText="{x:Static res:Strings.Editor_NewGroupName}"
                                 AutomationProperties.Name="{x:Static res:Strings.Editor_NewGroupName}" />
                        <ComboBox Grid.Column="1" ItemsSource="{Binding ParentOptions}" SelectedItem="{Binding SelectedParent}"
                                  HorizontalAlignment="Stretch" AutomationProperties.Name="{x:Static res:Strings.Editor_ParentGroup}" />
                      </Grid>
                      <TextBlock Classes="fieldError" Text="{Binding GroupError}"
                                 IsVisible="{Binding GroupError, Converter={x:Static ObjectConverters.IsNotNull}}" />
                    </StackPanel>

                    <!-- Frequency and amount -->
                    <StackPanel Grid.Row="4" Spacing="4">
                      <TextBlock Classes="fieldLabel" Text="{x:Static res:Strings.Editor_Frequency}" />
                      <ComboBox ItemsSource="{Binding FrequencyOptions}" SelectedItem="{Binding SelectedFrequency}" HorizontalAlignment="Stretch"
                                AutomationProperties.Name="{x:Static res:Strings.Editor_Frequency}" />
                    </StackPanel>
                    <StackPanel Grid.Row="4" Grid.Column="1" Spacing="4">
                      <TextBlock Classes="fieldLabel" Text="{x:Static res:Strings.Editor_Planned}" />
                      <TextBox Text="{Binding AmountText}" PlaceholderText="{x:Static res:Strings.Editor_Optional}"
                               AutomationProperties.Name="{x:Static res:Strings.Editor_Planned}" />
                      <TextBlock Classes="fieldError" Text="{Binding AmountError}"
                                 IsVisible="{Binding AmountError, Converter={x:Static ObjectConverters.IsNotNull}}" />
                    </StackPanel>

                    <!-- Start and due -->
                    <StackPanel Grid.Row="5" Spacing="4">
                      <TextBlock Classes="fieldLabel" Text="{x:Static res:Strings.Editor_Start}" />
                      <Grid ColumnDefinitions="*,110" ColumnSpacing="8" IsVisible="{Binding ShowsStartMonth}">
                        <ComboBox ItemsSource="{Binding MonthOptions}" SelectedItem="{Binding SelectedStartMonth}" HorizontalAlignment="Stretch"
                                  AutomationProperties.Name="{x:Static res:Strings.Editor_StartMonth}" />
                        <NumericUpDown Grid.Column="1" Value="{Binding StartYear}" Minimum="1900" Maximum="2999" Increment="1" FormatString="0"
                                       AutomationProperties.Name="{x:Static res:Strings.Editor_StartYear}" />
                      </Grid>
                      <CalendarDatePicker SelectedDate="{Binding StartDate}" IsVisible="{Binding ShowsStartDate}" HorizontalAlignment="Stretch"
                                          AutomationProperties.Name="{x:Static res:Strings.Editor_Start}" />
                      <TextBlock Classes="fieldError" Text="{Binding StartError}"
                                 IsVisible="{Binding StartError, Converter={x:Static ObjectConverters.IsNotNull}}" />
                    </StackPanel>
                    <StackPanel Grid.Row="5" Grid.Column="1" Spacing="4" IsVisible="{Binding ShowsDue}">
                      <TextBlock Classes="fieldLabel" Text="{x:Static res:Strings.Editor_Due}" />
                      <ComboBox ItemsSource="{Binding DueOptions}" SelectedItem="{Binding SelectedDue}" HorizontalAlignment="Stretch"
                                AutomationProperties.Name="{x:Static res:Strings.Editor_Due}" />
                      <TextBox Text="{Binding DueDayText}" IsVisible="{Binding ShowsDueDay}" PlaceholderText="{x:Static res:Strings.Editor_DueDay}"
                               AutomationProperties.Name="{x:Static res:Strings.Editor_DueDay}" />
                      <CalendarDatePicker SelectedDate="{Binding DueDate}" IsVisible="{Binding ShowsDueDate}" HorizontalAlignment="Stretch"
                                          AutomationProperties.Name="{x:Static res:Strings.Editor_Due}" />
                      <TextBlock Classes="fieldError" Text="{Binding DueError}"
                                 IsVisible="{Binding DueError, Converter={x:Static ObjectConverters.IsNotNull}}" />
                    </StackPanel>

                    <!-- End -->
                    <StackPanel Grid.Row="6" Spacing="4" IsVisible="{Binding ShowsEnd}">
                      <TextBlock Classes="fieldLabel" Text="{x:Static res:Strings.Editor_End}" />
                      <ComboBox ItemsSource="{Binding EndOptions}" SelectedItem="{Binding SelectedEnd}" HorizontalAlignment="Stretch"
                                AutomationProperties.Name="{x:Static res:Strings.Editor_End}" />
                      <TextBlock Classes="fieldError" Text="{Binding EndError}"
                                 IsVisible="{Binding EndError, Converter={x:Static ObjectConverters.IsNotNull}}" />
                    </StackPanel>
                    <StackPanel Grid.Row="6" Grid.Column="1" Spacing="4" VerticalAlignment="Bottom">
                      <CalendarDatePicker SelectedDate="{Binding EndDate}" IsVisible="{Binding ShowsEndDate}" HorizontalAlignment="Stretch"
                                          AutomationProperties.Name="{x:Static res:Strings.End_OnDate}" />
                      <TextBox Text="{Binding EndCountText}" IsVisible="{Binding ShowsEndCount}" PlaceholderText="{x:Static res:Strings.Editor_EndCount}"
                               AutomationProperties.Name="{x:Static res:Strings.Editor_EndCount}" />
                    </StackPanel>
                  </Grid>

                  <TextBlock Classes="fieldError" Text="{Binding SaveError}"
                             IsVisible="{Binding SaveError, Converter={x:Static ObjectConverters.IsNotNull}}" />

                  <!-- Delete / end, cancel, save -->
                  <Grid ColumnDefinitions="*,Auto" ColumnSpacing="12">
                    <StackPanel VerticalAlignment="Center">
                      <Button Content="{x:Static res:Strings.Editor_Delete}" Command="{Binding DeleteCommand}" IsVisible="{Binding ShowsDeleteButton}"
                              Foreground="#B91C1C" Background="Transparent" BorderBrush="#FCA5A5" BorderThickness="1" />
                      <StackPanel Orientation="Horizontal" Spacing="8" IsVisible="{Binding ConfirmingDelete}">
                        <TextBlock Text="{x:Static res:Strings.Editor_DeleteConfirm}" VerticalAlignment="Center" FontSize="13" TextWrapping="Wrap" />
                        <Button Content="{x:Static res:Strings.Editor_DeleteConfirmButton}" Command="{Binding ConfirmDeleteCommand}"
                                Background="#B91C1C" Foreground="White" />
                        <Button Content="{x:Static res:Strings.Editor_Cancel}" Command="{Binding CancelDeleteCommand}" />
                      </StackPanel>
                      <TextBlock Text="{x:Static res:Strings.Editor_DeleteBlocked}" IsVisible="{Binding ShowsDeleteBlocked}"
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

- [ ] **Step 7: Build and run the tests**

Run: `dotnet build HomeCoffer.slnx` then `dotnet test --solution HomeCoffer.slnx`
Expected: build succeeds with no warnings (compiled bindings catch any misspelt property), all tests PASS.

- [ ] **Step 8: Try it by hand**

Run: `dotnet run --project src/HomeCoffer.Desktop`, then check each line, in English and in Turkish (`LANG=tr_TR.UTF-8 dotnet run --project src/HomeCoffer.Desktop`):

1. "+ Add item" on GİDERLER/EXPENSES opens "New item" with type Expense; the name error appears only after typing and clearing the name; Save is disabled until a name is entered.
2. Add a monthly item with an amount and due day 5: yellow cells appear from this month on; the subtitle shows the due day.
3. Click Rent's name: the dialog opens in edit mode with type and currency greyed out and the locked hint; no delete button, the "cannot be deleted" text shows instead.
4. Change Rent's amount: past green cells keep their plan (no new warning icon), future yellow cells show the new amount.
5. Set an end date on an item: yellow cells after it disappear.
6. Choose "+ New group…", type a name, save: the group heading appears with the item inside; typing an existing sibling's name shows the error.
7. Currency: type "eur", pick "EUR — Euro"; the group list drops TRY groups; an unknown text shows the error.
8. Weekly: start becomes a date picker and the due field disappears. One-time: the end field disappears and due offers "A specific date".
9. A yearly item starting next year: after saving, the green notice says it is hidden; "Show all" shows it; ✕ dismisses the notice.
10. Delete an item without realized cells: the confirmation appears; Delete removes the row.
11. Esc closes the item dialog; Esc still closes the cell dialog; Enter on a focused item name opens its dialog.

Fix anything that fails, re-run the tests, then continue.

- [ ] **Step 9: Commit**

```bash
git add src/HomeCoffer.App/Views/PaymentTrackingView.axaml
git commit -m "Add and edit items from the payment tracking screen

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

## Final verification

- [ ] `dotnet test --solution HomeCoffer.slnx` — all pass, no build warnings.
- [ ] `git log --oneline main..item-editing` shows the spec, the plan and the five task commits.
- [ ] Spec coverage: every row of the spec's Decisions table and "Fields by frequency" table maps to Task 1 (rules, fields), Task 2 (storage guards), Task 3 (currency list) or Tasks 4–5 (dialog, notice, positions).
