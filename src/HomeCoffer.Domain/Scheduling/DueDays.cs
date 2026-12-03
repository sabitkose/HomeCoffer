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
