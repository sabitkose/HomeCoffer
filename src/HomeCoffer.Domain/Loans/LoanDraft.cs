using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Scheduling;

namespace HomeCoffer.Domain.Loans;

public enum LoanField
{
    Name,
    InterestRate,
    OriginalAmount,
    TotalInstalments,
    Principal,
    Amount,
    NewAmount,
    Count,
    Date,
    PaymentDay,
    Loan,
}

public enum LoanProblem
{
    Required,
    MustBePositive,
    Negative,
    OutOfRange,
    NotOnPaymentDay,
    PaysOff,
    ChangeLater,
    Closed,
    NotChangeable,

    /// <summary>A later plan segment exists (a plan change or another prepayment); undo or delete it first.</summary>
    UndoLater,

    /// <summary>The loan has history (an instalment, a payment, a plan change or a principal update): the start cannot change.</summary>
    StartLocked,

    /// <summary>A principal update, prepayment or payoff dated before the loan's start (its initial principal record).</summary>
    BeforeStart,

    /// <summary>A principal update, prepayment or payoff dated after today.</summary>
    InFuture,

    /// <summary>A new loan's next instalment lies in the past (past instalments are never created).</summary>
    InPast,
}

public readonly record struct LoanDraftError(LoanField Field, LoanProblem Problem);

/// <summary>The state today of a new loan: its first plan segment and its first principal record.</summary>
public sealed record LoanStart(PlanSegment Segment, PrincipalRecord Principal);

/// <summary>
/// The values of the add / edit loan dialog as entered. The state-today fields (principal, instalment, count,
/// frequency, next date, payment day) are checked only while <see cref="IncludesStart"/> is set.
/// </summary>
public sealed record LoanDraft
{
    public string Name { get; init; } = "";

    public Currency Currency { get; init; }

    public decimal? InterestRate { get; init; }

    public InterestPeriod InterestPeriod { get; init; } = InterestPeriod.Yearly;

    public decimal? OriginalAmount { get; init; }

    public int? TotalInstalments { get; init; }

    public string? Note { get; init; }

    /// <summary>The state-today fields are part of the dialog (a new loan, or one whose start is not locked).</summary>
    public bool IncludesStart { get; init; } = true;

    public decimal? Principal { get; init; }

    /// <summary>The instalment amount.</summary>
    public decimal? Amount { get; init; }

    /// <summary>The remaining instalments.</summary>
    public int? Count { get; init; }

    public LoanFrequency Frequency { get; init; }

    /// <summary>The date of the next instalment.</summary>
    public DateOnly? NextDate { get; init; }

    /// <summary>Monthly only; blank means the next date's day.</summary>
    public int? PaymentDay { get; init; }

    /// <summary>For a new loan, today: past instalments are never created, so the next one is today or later.</summary>
    public DateOnly? EarliestNextDate { get; init; }

    public static LoanDraft New(Currency currency) => new() { Currency = currency };

    public static LoanDraft FromState(LoanState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var loan = state.Loan;
        var segment = state.Segments.First(s => s.Source == SegmentSource.Initial);
        var principal = state.Principals.First(p => p.Source == PrincipalSource.Initial);
        return new LoanDraft
        {
            Name = loan.Name,
            Currency = loan.Currency,
            InterestRate = loan.InterestRate,
            InterestPeriod = loan.InterestPeriod,
            OriginalAmount = loan.OriginalAmount?.Amount,
            TotalInstalments = loan.TotalInstalments,
            Note = loan.Note,
            IncludesStart = !state.IsStartLocked,
            Principal = principal.Amount.Amount,
            Amount = segment.Amount.Amount,
            Count = segment.Count,
            Frequency = segment.Frequency,
            NextDate = segment.Start,
            PaymentDay = segment.PaymentDay,
        };
    }

    private int? EffectiveDay => Frequency == LoanFrequency.Monthly ? PaymentDay ?? NextDate?.Day : null;

    public IReadOnlyList<LoanDraftError> Validate(PeriodCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(calendar);
        var errors = new List<LoanDraftError>();
        void Add(LoanField field, LoanProblem problem) => errors.Add(new(field, problem));

        if (string.IsNullOrWhiteSpace(Name))
        {
            Add(LoanField.Name, LoanProblem.Required);
        }

        if (InterestRate < 0)
        {
            Add(LoanField.InterestRate, LoanProblem.Negative);
        }

        if (OriginalAmount <= 0)
        {
            Add(LoanField.OriginalAmount, LoanProblem.MustBePositive);
        }

        if (TotalInstalments < 1)
        {
            Add(LoanField.TotalInstalments, LoanProblem.MustBePositive);
        }

        if (!IncludesStart)
        {
            return errors;
        }

        if (Principal is null)
        {
            Add(LoanField.Principal, LoanProblem.Required);
        }
        else if (Principal <= 0)
        {
            Add(LoanField.Principal, LoanProblem.MustBePositive);
        }

        if (Amount is null)
        {
            Add(LoanField.Amount, LoanProblem.Required);
        }
        else if (Amount <= 0)
        {
            Add(LoanField.Amount, LoanProblem.MustBePositive);
        }

        if (Count is null)
        {
            Add(LoanField.Count, LoanProblem.Required);
        }
        else if (Count < 1)
        {
            Add(LoanField.Count, LoanProblem.MustBePositive);
        }

        if (NextDate is null)
        {
            Add(LoanField.Date, LoanProblem.Required);
        }
        else if (NextDate < EarliestNextDate)
        {
            Add(LoanField.Date, LoanProblem.InPast);
        }

        if (Frequency == LoanFrequency.Monthly)
        {
            if (PaymentDay is < 1 or > 31)
            {
                Add(LoanField.PaymentDay, LoanProblem.OutOfRange);
            }
            else if (NextDate is { } next && DueDays.In(EffectiveDay!.Value, calendar.MonthOf(next), calendar) != next)
            {
                Add(LoanField.Date, LoanProblem.NotOnPaymentDay);
            }
        }

        return errors;
    }

    /// <exception cref="InvalidOperationException">The loan fields have errors.</exception>
    public Loan ToLoan(LoanId id)
    {
        if (string.IsNullOrWhiteSpace(Name) || InterestRate < 0 || OriginalAmount <= 0 || TotalInstalments < 1)
        {
            throw new InvalidOperationException("The loan draft has errors.");
        }

        return new Loan(id, Name.Trim(), Currency)
        {
            InterestRate = InterestRate,
            InterestPeriod = InterestPeriod,
            OriginalAmount = OriginalAmount is { } original ? new Money(original, Currency) : null,
            TotalInstalments = TotalInstalments,
            Note = string.IsNullOrWhiteSpace(Note) ? null : Note.Trim(),
        };
    }

    /// <summary>
    /// The initial segment and the initial principal record dated <paramref name="principalDate"/>: today for a new
    /// loan, the stored record's date for a correction.
    /// </summary>
    /// <exception cref="InvalidOperationException">The state-today fields are missing.</exception>
    public LoanStart ToStart(LoanId id, DateOnly principalDate)
    {
        if (Principal is not > 0 || Amount is not > 0 || Count is not >= 1 || NextDate is not { } next)
        {
            throw new InvalidOperationException("The loan draft has no valid state today.");
        }

        var segment = new PlanSegment(Guid.NewGuid(), id, Frequency, next, EffectiveDay, new Money(Amount.Value, Currency), Count.Value,
            SegmentSource.Initial);
        var principal = new PrincipalRecord(Guid.NewGuid(), id, principalDate, new Money(Principal.Value, Currency), PrincipalSource.Initial);
        return new LoanStart(segment, principal);
    }

    /// <summary>A state-today field differs from the stored initial segment or initial principal.</summary>
    public bool StartDiffersFrom(LoanState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var segment = state.Segments.First(s => s.Source == SegmentSource.Initial);
        var principal = state.Principals.First(p => p.Source == PrincipalSource.Initial);
        return Principal != principal.Amount.Amount || Amount != segment.Amount.Amount || Count != segment.Count
            || Frequency != segment.Frequency || NextDate != segment.Start || EffectiveDay != segment.PaymentDay
            || Currency != state.Loan.Currency;
    }
}
