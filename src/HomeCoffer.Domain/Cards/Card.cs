using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Scheduling;

namespace HomeCoffer.Domain.Cards;

/// <summary>The period an informational interest rate is quoted for.</summary>
public enum InterestPeriod
{
    Monthly,
    Yearly,
}

/// <summary>
/// A credit card. Its statement payments appear in the CARD PAYMENTS section: one cell per budget month from
/// <see cref="StartMonth"/> through <see cref="ClosedMonth"/>, due on <see cref="DueDay"/>. Card payments are not
/// expenses (the purchases already are), so they never enter the totals.
/// </summary>
public sealed record Card
{
    public Card(CardId Id, string Name, Currency Currency, int DueDay, Money EstimatedStatement, BudgetMonth StartMonth)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(Name);
        ArgumentOutOfRangeException.ThrowIfLessThan(DueDay, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(DueDay, 31);
        if (EstimatedStatement.Currency != Currency || EstimatedStatement.Amount <= 0)
        {
            throw new ArgumentException($"The estimated statement must be a positive amount in {Currency}.", nameof(EstimatedStatement));
        }

        this.Id = Id;
        this.Name = Name;
        this.Currency = Currency;
        this.DueDay = DueDay;
        this.EstimatedStatement = EstimatedStatement;
        this.StartMonth = StartMonth;
    }

    public CardId Id { get; init; }

    public string Name { get; init; }

    public Currency Currency { get; init; }

    /// <summary>Day of month (1–31) the statement is due; the last day in shorter months.</summary>
    public int DueDay { get; init; }

    /// <summary>The plan of months without an actual statement.</summary>
    public Money EstimatedStatement { get; init; }

    /// <summary>The first month with a card cell; earlier months get no row.</summary>
    public BudgetMonth StartMonth { get; init; }

    /// <summary>Statement closing day (1–31). Stored only; used later for "spent with this card".</summary>
    public int? ClosingDay
    {
        get;
        init => field = value is < 1 or > 31 ? throw new ArgumentOutOfRangeException(nameof(ClosingDay)) : value;
    }

    public Money? CreditLimit
    {
        get;
        init => field = value is { } limit && (limit.Currency != Currency || limit.Amount <= 0)
            ? throw new ArgumentException($"The limit must be a positive amount in {Currency}.", nameof(CreditLimit))
            : value;
    }

    /// <summary>Instalments not on any statement yet.</summary>
    public Money? FutureInstallments
    {
        get;
        init => field = value is { } future && (future.Currency != Currency || future.Amount < 0)
            ? throw new ArgumentException($"Future instalments must be zero or more in {Currency}.", nameof(FutureInstallments))
            : value;
    }

    /// <summary>Informational interest rate in percent; never used in a calculation.</summary>
    public decimal? InterestRate
    {
        get;
        init => field = value is < 0 ? throw new ArgumentOutOfRangeException(nameof(InterestRate)) : value;
    }

    public InterestPeriod InterestPeriod { get; init; }

    /// <summary>The last month with a card cell, once the card is closed.</summary>
    public BudgetMonth? ClosedMonth { get; init; }

    public bool IsClosed => ClosedMonth is not null;

    public bool IsActiveIn(BudgetMonth month) => month >= StartMonth && (ClosedMonth is not { } closed || month <= closed);

    public DateOnly DueDateIn(BudgetMonth month, PeriodCalendar calendar) => DueDate(DueDay, month, calendar);

    /// <summary>The budget month of the first due date on or after <paramref name="today"/>.</summary>
    public static BudgetMonth StartMonthFor(int dueDay, DateOnly today, PeriodCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(calendar);
        var month = calendar.MonthOf(today);
        return DueDate(dueDay, month, calendar) >= today ? month : month.Next();
    }

    // Uses the item schedule rule so cards and items agree on due dates (short months, custom month start days).
    private static DateOnly DueDate(int dueDay, BudgetMonth month, PeriodCalendar calendar) =>
        Schedule.MonthBased(Frequency.Monthly, month, dueDay, ScheduleEnd.AfterOccurrences(1))
            .OccurrencesIn(calendar, calendar.YearOf(month))
            .Single()
            .DueDate!.Value;
}
