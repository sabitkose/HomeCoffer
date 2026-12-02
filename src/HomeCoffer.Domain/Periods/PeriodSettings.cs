namespace HomeCoffer.Domain.Periods;

/// <summary>
/// Family-wide budget period settings. A "month" may start on any day (for example payday) and a
/// "year" may start in any month (for example a fiscal year starting in April).
/// </summary>
public sealed record PeriodSettings
{
    public static readonly PeriodSettings Default = new(1, 1);

    public PeriodSettings(int monthStartDay, int yearStartMonth)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(monthStartDay, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(monthStartDay, 31);
        ArgumentOutOfRangeException.ThrowIfLessThan(yearStartMonth, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(yearStartMonth, 12);
        MonthStartDay = monthStartDay;
        YearStartMonth = yearStartMonth;
    }

    /// <summary>1–31. In a month without that day the period starts on the month's last day.</summary>
    public int MonthStartDay { get; }

    /// <summary>1–12. The budget year runs from this month for twelve months.</summary>
    public int YearStartMonth { get; }
}
