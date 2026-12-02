namespace HomeCoffer.Domain.Periods;

/// <summary>
/// Twelve consecutive budget months starting at <see cref="StartMonth"/> of <see cref="StartYear"/>.
/// With a start month other than January the year spans two calendar years (shown as 2026/27).
/// </summary>
public readonly record struct BudgetYear
{
    public BudgetYear(int startYear, int startMonth)
    {
        First = new BudgetMonth(startYear, startMonth);
    }

    public BudgetMonth First { get; }

    public int StartYear => First.Year;

    public int StartMonth => First.Month;

    public bool SpansTwoCalendarYears => StartMonth != 1;

    public BudgetMonth Last => First.AddMonths(11);

    public IReadOnlyList<BudgetMonth> Months
    {
        get
        {
            var first = First;
            return Enumerable.Range(0, 12).Select(first.AddMonths).ToArray();
        }
    }

    public bool Contains(BudgetMonth month) => month >= First && month <= Last;

    public BudgetYear Next() => new(StartYear + 1, StartMonth);

    public BudgetYear Previous() => new(StartYear - 1, StartMonth);
}
