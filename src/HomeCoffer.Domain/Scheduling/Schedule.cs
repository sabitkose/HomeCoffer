using HomeCoffer.Domain.Periods;

namespace HomeCoffer.Domain.Scheduling;

/// <summary>
/// When an item produces planned entries. Month-based items repeat every N budget months from a start
/// month, optionally due on a day of the month. Weekly and biweekly items repeat every 7 or 14 days from
/// a start date, each repetition due on its own date. One-time items occur once.
/// </summary>
public abstract record Schedule
{
    private Schedule(Frequency frequency, ScheduleEnd end)
    {
        Frequency = frequency;
        End = end ?? throw new ArgumentNullException(nameof(end));
    }

    public Frequency Frequency { get; }

    public ScheduleEnd End { get; }

    /// <summary>The due day of month (1–31) of a month-based item, if it has one.</summary>
    public virtual int? DueDayOfMonth => null;

    /// <summary>The month of a one-time item, or the first month of a month-based item.</summary>
    public virtual BudgetMonth? StartMonth => null;

    /// <summary>The first date of a weekly or biweekly item.</summary>
    public virtual DateOnly? StartDate => null;

    /// <summary>The due date of a one-time item, if it has one.</summary>
    public virtual DateOnly? OneTimeDueDate => null;

    /// <summary>The first budget month the item can have a cell in.</summary>
    public BudgetMonth FirstMonth(PeriodCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(calendar);
        return StartMonth ?? calendar.MonthOf(StartDate!.Value);
    }

    public static Schedule OneTime(BudgetMonth month, DateOnly? dueDate = null) => new OneTimeSchedule(month, dueDate);

    /// <summary>
    /// An item repeating every 1, 2, 3, 6 or 12 budget months from <paramref name="start"/>. The optional due
    /// day (1–31) falls on the month's last day in shorter months and is never moved off weekends.
    /// </summary>
    public static Schedule MonthBased(Frequency frequency, BudgetMonth start, int? dueDay, ScheduleEnd end)
    {
        var step = frequency switch
        {
            Frequency.Monthly => 1,
            Frequency.EveryTwoMonths => 2,
            Frequency.Quarterly => 3,
            Frequency.SemiAnnual => 6,
            Frequency.Yearly => 12,
            _ => throw new ArgumentException($"{frequency} is not a month-based frequency.", nameof(frequency)),
        };
        if (dueDay is { } day)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(day, 1, nameof(dueDay));
            ArgumentOutOfRangeException.ThrowIfGreaterThan(day, 31, nameof(dueDay));
        }

        return new MonthBasedSchedule(frequency, start, step, dueDay, end);
    }

    public static Schedule DayBased(Frequency frequency, DateOnly start, ScheduleEnd end)
    {
        var step = frequency switch
        {
            Frequency.Weekly => 7,
            Frequency.Biweekly => 14,
            _ => throw new ArgumentException($"{frequency} is not a day-based frequency.", nameof(frequency)),
        };
        return new DayBasedSchedule(frequency, start, step, end);
    }

    /// <summary>The occurrences that fall in a budget year, in date order.</summary>
    public IEnumerable<Occurrence> OccurrencesIn(PeriodCalendar calendar, BudgetYear year)
    {
        ArgumentNullException.ThrowIfNull(calendar);
        return AllOccurrences(calendar)
            .TakeWhile(o => o.Month <= year.Last)
            .Where(o => year.Contains(o.Month));
    }

    /// <summary>Every occurrence from the start, honouring the end rule. Infinite for open-ended items.</summary>
    private IEnumerable<Occurrence> AllOccurrences(PeriodCalendar calendar)
    {
        var occurrences = Generate(calendar);
        return End switch
        {
            ScheduleEnd.EndsAfterOccurrences e => occurrences.Take(e.Count),
            ScheduleEnd.EndsOnDate e => occurrences.TakeWhile(o => ReferenceDay(o, calendar) <= e.LastDay),
            _ => occurrences,
        };
    }

    private protected abstract IEnumerable<Occurrence> Generate(PeriodCalendar calendar);

    /// <summary>The day an occurrence counts as happening on, for end dates: its due date, else its period start.</summary>
    private static DateOnly ReferenceDay(Occurrence occurrence, PeriodCalendar calendar) =>
        occurrence.DueDate ?? calendar.RangeOf(occurrence.Month).Start;

    private sealed record OneTimeSchedule(BudgetMonth Month, DateOnly? DueDate) : Schedule(Frequency.OneTime, ScheduleEnd.Never)
    {
        public override BudgetMonth? StartMonth => Month;

        public override DateOnly? OneTimeDueDate => DueDate;

        private protected override IEnumerable<Occurrence> Generate(PeriodCalendar calendar)
        {
            if (DueDate is { } due && calendar.MonthOf(due) != Month)
            {
                throw new ArgumentException($"Due date {due} is outside budget month {Month}.");
            }

            yield return new Occurrence(Month, DueDate);
        }
    }

    private sealed record MonthBasedSchedule(Frequency Kind, BudgetMonth Start, int StepMonths, int? DueDay, ScheduleEnd Until)
        : Schedule(Kind, Until)
    {
        public override int? DueDayOfMonth => DueDay;

        public override BudgetMonth? StartMonth => Start;

        private protected override IEnumerable<Occurrence> Generate(PeriodCalendar calendar)
        {
            // Stop a year short of DateOnly.MaxValue so due dates and period ranges stay representable.
            for (var month = Start; month.Year < 9999; month = month.AddMonths(StepMonths))
            {
                yield return new Occurrence(month, DueDay is { } day ? DueDateIn(calendar, month, day) : null);
            }
        }

        /// <summary>
        /// The due day inside the budget month's range: in the calendar month the period is named after,
        /// or else in the previous calendar month (custom month start days make a period span two).
        /// </summary>
        private static DateOnly DueDateIn(PeriodCalendar calendar, BudgetMonth month, int day)
        {
            var range = calendar.RangeOf(month);
            var named = PeriodCalendar.DayInMonthOrLast(month.Year, month.Month, day);
            if (range.Contains(named))
            {
                return named;
            }

            var previous = month.Previous();
            return PeriodCalendar.DayInMonthOrLast(previous.Year, previous.Month, day);
        }
    }

    private sealed record DayBasedSchedule(Frequency Kind, DateOnly Start, int StepDays, ScheduleEnd Until)
        : Schedule(Kind, Until)
    {
        public override DateOnly? StartDate => Start;

        private protected override IEnumerable<Occurrence> Generate(PeriodCalendar calendar)
        {
            for (var day = Start; day.Year < 9999; day = day.AddDays(StepDays))
            {
                yield return new Occurrence(calendar.MonthOf(day), day);
            }
        }
    }
}
