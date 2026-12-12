namespace HomeCoffer.Domain.Periods;

/// <summary>
/// The years the payment tracking year picker lists: the years the household created plus every year that holds data
/// (a record, a statement or a plan that already started), so no recorded entry is out of reach.
/// </summary>
public static class YearList
{
    public static IReadOnlyList<BudgetYear> Build(IEnumerable<int> created, IEnumerable<BudgetMonth> dataMonths, PeriodCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(created);
        ArgumentNullException.ThrowIfNull(dataMonths);
        ArgumentNullException.ThrowIfNull(calendar);
        var startMonth = calendar.Settings.YearStartMonth;
        return created.Select(year => new BudgetYear(year, startMonth))
            .Concat(dataMonths.Select(calendar.YearOf))
            .Distinct()
            .OrderBy(year => year.StartYear)
            .ToArray();
    }
}
