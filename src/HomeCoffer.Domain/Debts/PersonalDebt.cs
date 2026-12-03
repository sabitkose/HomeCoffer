using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.Domain.Debts;

public readonly record struct PersonalDebtId(Guid Value)
{
    public static PersonalDebtId New() => new(Guid.NewGuid());

    public static implicit operator LineId(PersonalDebtId id) => new(id.Value);
}

/// <summary>Who owes: <see cref="Debt"/> — I owe the person; <see cref="Receivable"/> — the person owes me.</summary>
public enum DebtDirection
{
    Debt,
    Receivable,
}

/// <summary>
/// Money owed to or by a person outside any bank. Its payments (or collections) are cells of the ASSET, DEBT AND
/// RECEIVABLE MOVEMENTS section, never part of the totals. What is left and the monthly plan are computed
/// by DebtPlan, never stored.
/// </summary>
public sealed record PersonalDebt
{
    public PersonalDebt(PersonalDebtId Id, DebtDirection Direction, string Counterparty, Currency Currency, Money Total,
        Money StartRemaining, BudgetMonth StartMonth)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(Counterparty);
        if (Total.Currency != Currency || Total.Amount <= 0)
        {
            throw new ArgumentException($"The total must be a positive amount in {Currency}.", nameof(Total));
        }

        if (StartRemaining.Currency != Currency || StartRemaining.Amount <= 0 || StartRemaining > Total)
        {
            throw new ArgumentException($"What is left at the start must be positive, in {Currency} and not above the total.",
                nameof(StartRemaining));
        }

        this.Id = Id;
        this.Direction = Direction;
        this.Counterparty = Counterparty;
        this.Currency = Currency;
        this.Total = Total;
        this.StartRemaining = StartRemaining;
        this.StartMonth = StartMonth;
    }

    public PersonalDebtId Id { get; init; }

    public DebtDirection Direction { get; init; }

    /// <summary>The person: "to" for a debt, "from" for a receivable.</summary>
    public string Counterparty { get; init; }

    public Currency Currency { get; init; }

    /// <summary>The amount originally borrowed or lent (increases come on top).</summary>
    public Money Total { get; init; }

    /// <summary>What was left on the day the record was entered.</summary>
    public Money StartRemaining { get; init; }

    /// <summary>The first month that can have a plan; earlier months never do.</summary>
    public BudgetMonth StartMonth { get; init; }

    public Money? MonthlyAmount
    {
        get;
        init => field = value is { } amount && (amount.Currency != Currency || amount.Amount <= 0)
            ? throw new ArgumentException($"The monthly amount must be positive in {Currency}.", nameof(MonthlyAmount))
            : value;
    }

    /// <summary>Day of month (1–31) of the monthly payment; the last day in shorter months.</summary>
    public int? PaymentDay
    {
        get;
        init => field = value is < 1 or > 31 ? throw new ArgumentOutOfRangeException(nameof(PaymentDay)) : value;
    }

    /// <summary>A single repayment date (used for the plan only without a monthly plan).</summary>
    public DateOnly? DueDate { get; init; }

    /// <summary>Informational interest rate in percent; never used in a calculation.</summary>
    public decimal? InterestRate
    {
        get;
        init => field = value is < 0 ? throw new ArgumentOutOfRangeException(nameof(InterestRate)) : value;
    }

    public InterestPeriod InterestPeriod { get; init; }

    public string? Note { get; init; }

    /// <summary>Both the monthly amount and the payment day are given.</summary>
    public bool HasMonthlyPlan => MonthlyAmount is not null && PaymentDay is not null;
}

/// <summary>Borrowed or lent more: raises the total and what is left. Never a grid cell.</summary>
public sealed record DebtIncrease
{
    public DebtIncrease(Guid Id, PersonalDebtId Debt, DateOnly Date, Money Amount)
    {
        if (Amount.Amount <= 0)
        {
            throw new ArgumentException("An increase must be a positive amount.", nameof(Amount));
        }

        this.Id = Id;
        this.Debt = Debt;
        this.Date = Date;
        this.Amount = Amount;
    }

    public Guid Id { get; init; }

    public PersonalDebtId Debt { get; init; }

    public DateOnly Date { get; init; }

    public Money Amount { get; init; }
}
