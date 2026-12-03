using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.Domain.Loans;

public readonly record struct LoanId(Guid Value)
{
    public static LoanId New() => new(Guid.NewGuid());

    /// <summary>The loan's instalment line in the grid uses the loan's id.</summary>
    public static implicit operator LineId(LoanId id) => new(id.Value);
}

public enum LoanFrequency
{
    Monthly,
    Biweekly,
    Weekly,
}

/// <summary>
/// A bank loan. Its instalments come from its plan segments (see LoanPlan) and count in the totals as expenses; its
/// remaining principal is what the user reads from the bank (principal records), never computed.
/// </summary>
public sealed record Loan
{
    public Loan(LoanId Id, string Name, Currency Currency)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(Name);
        this.Id = Id;
        this.Name = Name;
        this.Currency = Currency;
    }

    public LoanId Id { get; init; }

    public string Name { get; init; }

    public Currency Currency { get; init; }

    /// <summary>Informational interest rate in percent; never used in a calculation.</summary>
    public decimal? InterestRate
    {
        get;
        init => field = value is < 0 ? throw new ArgumentOutOfRangeException(nameof(InterestRate)) : value;
    }

    public InterestPeriod InterestPeriod { get; init; }

    /// <summary>The amount borrowed; informational.</summary>
    public Money? OriginalAmount
    {
        get;
        init => field = value is { } amount && (amount.Currency != Currency || amount.Amount <= 0)
            ? throw new ArgumentException($"The original amount must be positive in {Currency}.", nameof(OriginalAmount))
            : value;
    }

    /// <summary>The loan's total number of instalments; when given, progress is shown.</summary>
    public int? TotalInstalments
    {
        get;
        init => field = value is < 1 ? throw new ArgumentOutOfRangeException(nameof(TotalInstalments)) : value;
    }

    public string? Note { get; init; }
}

public enum SegmentSource
{
    /// <summary>The state entered when the loan was added.</summary>
    Initial,

    /// <summary>"Change instalment".</summary>
    Change,

    /// <summary>Added by a prepayment; goes away when the payment is undone.</summary>
    Prepayment,
}

/// <summary>
/// "From this instalment on, <see cref="Count"/> instalments of <see cref="Amount"/>". Monthly instalments fall on
/// <see cref="PaymentDay"/> of each month from the month of <see cref="Start"/>; weekly and biweekly ones every 7 / 14
/// days from <see cref="Start"/>. A later segment cuts this one where it starts.
/// </summary>
public sealed record PlanSegment
{
    public PlanSegment(Guid Id, LoanId Loan, LoanFrequency Frequency, DateOnly Start, int? PaymentDay, Money Amount, int Count,
        SegmentSource Source)
    {
        if (Frequency == LoanFrequency.Monthly ? PaymentDay is null or < 1 or > 31 : PaymentDay is not null)
        {
            throw new ArgumentException("A monthly segment needs a payment day from 1 to 31; other frequencies have none.",
                nameof(PaymentDay));
        }

        if (Amount.Amount <= 0)
        {
            throw new ArgumentException("An instalment must be a positive amount.", nameof(Amount));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(Count, 1);
        this.Id = Id;
        this.Loan = Loan;
        this.Frequency = Frequency;
        this.Start = Start;
        this.PaymentDay = PaymentDay;
        this.Amount = Amount;
        this.Count = Count;
        this.Source = Source;
    }

    public Guid Id { get; init; }

    public LoanId Loan { get; init; }

    public LoanFrequency Frequency { get; init; }

    /// <summary>The date of the segment's first instalment.</summary>
    public DateOnly Start { get; init; }

    public int? PaymentDay { get; init; }

    public Money Amount { get; init; }

    public int Count { get; init; }

    public SegmentSource Source { get; init; }

    /// <summary>The prepayment this segment belongs to.</summary>
    public Guid? Payment { get; init; }
}

public enum PrincipalSource
{
    Initial,
    Manual,
    Instalment,
    Prepayment,
    Payoff,
}

/// <summary>The remaining principal on a date, as the bank shows it. The latest record is the current principal.</summary>
public sealed record PrincipalRecord
{
    public PrincipalRecord(Guid Id, LoanId Loan, DateOnly Date, Money Amount, PrincipalSource Source)
    {
        if (Amount.Amount < 0)
        {
            throw new ArgumentException("A principal cannot be negative.", nameof(Amount));
        }

        this.Id = Id;
        this.Loan = Loan;
        this.Date = Date;
        this.Amount = Amount;
        this.Source = Source;
    }

    public Guid Id { get; init; }

    public LoanId Loan { get; init; }

    public DateOnly Date { get; init; }

    public Money Amount { get; init; }

    public PrincipalSource Source { get; init; }

    /// <summary>The prepayment or payoff this record belongs to.</summary>
    public Guid? Payment { get; init; }

    /// <summary>Only manual and instalment updates can be deleted; the others go with their payment.</summary>
    public bool IsDeletable => Source is PrincipalSource.Manual or PrincipalSource.Instalment;
}

public enum LoanPaymentKind
{
    Prepayment,
    Payoff,
}

/// <summary>A prepayment or an early payoff: principal only, never an expense.</summary>
public sealed record LoanPayment
{
    public LoanPayment(Guid Id, LoanId Loan, LoanPaymentKind Kind, DateOnly Date, Money Amount)
    {
        if (Amount.Amount <= 0)
        {
            throw new ArgumentException("A loan payment must be a positive amount.", nameof(Amount));
        }

        this.Id = Id;
        this.Loan = Loan;
        this.Kind = Kind;
        this.Date = Date;
        this.Amount = Amount;
    }

    public Guid Id { get; init; }

    public LoanId Loan { get; init; }

    public LoanPaymentKind Kind { get; init; }

    public DateOnly Date { get; init; }

    public Money Amount { get; init; }
}
