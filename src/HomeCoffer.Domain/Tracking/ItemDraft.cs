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
