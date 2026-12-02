namespace HomeCoffer.Domain.Periods;

/// <summary>
/// A budget period identified by the calendar month it is named after. With a month start day
/// other than 1 the period begins in the previous calendar month (June = 25 May – 24 June).
/// </summary>
public readonly record struct BudgetMonth : IComparable<BudgetMonth>
{
    public BudgetMonth(int year, int month)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(month, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(month, 12);
        ArgumentOutOfRangeException.ThrowIfLessThan(year, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(year, 9999);
        Year = year;
        Month = month;
    }

    public int Year { get; }

    public int Month { get; }

    public BudgetMonth Next() => AddMonths(1);

    public BudgetMonth Previous() => AddMonths(-1);

    public BudgetMonth AddMonths(int months)
    {
        var index = (Year * 12) + (Month - 1) + months;
        return new BudgetMonth(index / 12, (index % 12) + 1);
    }

    /// <summary>Whole months from this month to <paramref name="other"/> (negative if earlier).</summary>
    public int MonthsUntil(BudgetMonth other) => ((other.Year - Year) * 12) + (other.Month - Month);

    public int CompareTo(BudgetMonth other) => MonthsUntil(other) switch { > 0 => -1, < 0 => 1, _ => 0 };

    public static bool operator <(BudgetMonth left, BudgetMonth right) => left.CompareTo(right) < 0;

    public static bool operator >(BudgetMonth left, BudgetMonth right) => left.CompareTo(right) > 0;

    public static bool operator <=(BudgetMonth left, BudgetMonth right) => left.CompareTo(right) <= 0;

    public static bool operator >=(BudgetMonth left, BudgetMonth right) => left.CompareTo(right) >= 0;

    public override string ToString() => $"{Year:D4}-{Month:D2}";
}
