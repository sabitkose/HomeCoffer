namespace HomeCoffer.Domain.Periods;

/// <summary>Maps dates to budget months and budget months to dates, according to <see cref="PeriodSettings"/>.</summary>
public sealed class PeriodCalendar(PeriodSettings settings)
{
    public PeriodSettings Settings { get; } = settings ?? throw new ArgumentNullException(nameof(settings));

    /// <summary>The budget month a day belongs to.</summary>
    public BudgetMonth MonthOf(DateOnly day)
    {
        var sameMonth = new BudgetMonth(day.Year, day.Month);
        // The next period (named after the next calendar month) starts within this calendar month.
        return Settings.MonthStartDay > 1 && day >= StartOf(sameMonth.Next()) ? sameMonth.Next() : sameMonth;
    }

    /// <summary>The days a budget month covers.</summary>
    public DateRange RangeOf(BudgetMonth month) => new(StartOf(month), StartOf(month.Next()).AddDays(-1));

    /// <summary>The budget year a budget month belongs to.</summary>
    public BudgetYear YearOf(BudgetMonth month)
    {
        var startYear = month.Month >= Settings.YearStartMonth ? month.Year : month.Year - 1;
        return new BudgetYear(startYear, Settings.YearStartMonth);
    }

    /// <summary>The budget year a day belongs to.</summary>
    public BudgetYear YearOf(DateOnly day) => YearOf(MonthOf(day));

    /// <summary>The days a budget year covers.</summary>
    public DateRange RangeOf(BudgetYear year) => new(RangeOf(year.First).Start, RangeOf(year.Last).End);

    private DateOnly StartOf(BudgetMonth month)
    {
        if (Settings.MonthStartDay == 1)
        {
            return new DateOnly(month.Year, month.Month, 1);
        }

        // The period starts in the previous calendar month, on the start day or that month's last day.
        var previous = month.Previous();
        return DayInMonthOrLast(previous.Year, previous.Month, Settings.MonthStartDay);
    }

    /// <summary>The given day of a calendar month, or the month's last day when the month is shorter.</summary>
    public static DateOnly DayInMonthOrLast(int year, int month, int day) =>
        new(year, month, Math.Min(day, DateTime.DaysInMonth(year, month)));
}
