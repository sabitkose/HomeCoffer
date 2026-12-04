using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;

namespace HomeCoffer.Domain.Loans;

public enum PrepaymentMode
{
    ShortenTerm,
    LowerInstalment,
}

/// <summary>What a prepayment stores: the payment, its principal record and (if an unpaid instalment follows) its segment.</summary>
public sealed record Prepayment(LoanPayment Payment, PrincipalRecord Principal, PlanSegment? Segment);

/// <summary>The values of the Prepay dialog as entered.</summary>
public sealed record PrepaymentDraft
{
    public decimal? Amount { get; init; }

    public DateOnly Date { get; init; }

    public PrepaymentMode Mode { get; init; }

    /// <summary>The new remaining count ("Shorten the term").</summary>
    public int? Count { get; init; }

    /// <summary>The new instalment ("Lower the instalment").</summary>
    public decimal? NewAmount { get; init; }

    /// <summary>The principal after the payment.</summary>
    public decimal? Principal { get; init; }

    /// <summary>
    /// Defaults on <paramref name="date"/>: shorten the term; the count and amount the plan has from the first unpaid
    /// instalment after that date.
    /// </summary>
    public static PrepaymentDraft For(LoanState state, DateOnly date, PeriodCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(state);
        var instalments = LoanPlan.Instalments(state, calendar);
        var next = LoanPlan.FirstUnpaidAfter(state, instalments, date);
        return new PrepaymentDraft
        {
            Date = date,
            Mode = PrepaymentMode.ShortenTerm,
            Count = next is null ? null : LoanPlan.CountFrom(instalments, next.Date),
            NewAmount = LoanPlan.SegmentAt(state, next?.Date ?? date).Amount.Amount,
        };
    }

    public IReadOnlyList<LoanDraftError> Validate(LoanState state, DateOnly today, PeriodCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(state);
        var errors = new List<LoanDraftError>();
        void Add(LoanField field, LoanProblem problem) => errors.Add(new(field, problem));
        var instalments = LoanPlan.Instalments(state, calendar);
        if (LoanPlan.IsClosed(state, instalments))
        {
            Add(LoanField.Loan, LoanProblem.Closed);
            return errors;
        }

        if (Amount is null)
        {
            Add(LoanField.Amount, LoanProblem.Required);
        }
        else if (Amount <= 0)
        {
            Add(LoanField.Amount, LoanProblem.MustBePositive);
        }
        else if (Amount >= state.LatestPrincipal.Amount.Amount)
        {
            Add(LoanField.Amount, LoanProblem.PaysOff);
        }

        if (LoanPlan.DateProblem(state, Date, today) is { } dateProblem)
        {
            Add(LoanField.Date, dateProblem);
        }
        else if (LoanPlan.FirstUnpaidAfter(state, instalments, Date) is { } next && next.Date < state.Segments[^1].Start)
        {
            Add(LoanField.Date, LoanProblem.ChangeLater);
        }

        if (Mode == PrepaymentMode.ShortenTerm)
        {
            if (Count is null)
            {
                Add(LoanField.Count, LoanProblem.Required);
            }
            else if (Count < 1)
            {
                Add(LoanField.Count, LoanProblem.MustBePositive);
            }
        }
        else if (NewAmount is null)
        {
            Add(LoanField.NewAmount, LoanProblem.Required);
        }
        else if (NewAmount <= 0)
        {
            Add(LoanField.NewAmount, LoanProblem.MustBePositive);
        }

        if (Principal is null)
        {
            Add(LoanField.Principal, LoanProblem.Required);
        }
        else if (Principal < 0)
        {
            Add(LoanField.Principal, LoanProblem.Negative);
        }

        return errors;
    }

    /// <exception cref="InvalidOperationException">The draft has errors.</exception>
    public Prepayment ToPrepayment(LoanState state, DateOnly today, PeriodCalendar calendar)
    {
        if (Validate(state, today, calendar).Count > 0)
        {
            throw new InvalidOperationException("The prepayment draft has errors.");
        }

        var loan = state.Loan;
        Money M(decimal amount) => new(amount, loan.Currency);
        var payment = new LoanPayment(Guid.NewGuid(), loan.Id, LoanPaymentKind.Prepayment, Date, M(Amount!.Value));
        var principal = new PrincipalRecord(Guid.NewGuid(), loan.Id, Date, M(Principal!.Value), PrincipalSource.Prepayment) { Payment = payment.Id };
        var instalments = LoanPlan.Instalments(state, calendar);
        PlanSegment? segment = null;
        if (LoanPlan.FirstUnpaidAfter(state, instalments, Date) is { } next)
        {
            var current = LoanPlan.SegmentAt(state, next.Date);
            segment = new PlanSegment(Guid.NewGuid(), loan.Id, current.Frequency, next.Date, current.PaymentDay,
                Mode == PrepaymentMode.LowerInstalment ? M(NewAmount!.Value) : current.Amount,
                Mode == PrepaymentMode.ShortenTerm ? Count!.Value : LoanPlan.CountFrom(instalments, next.Date),
                SegmentSource.Prepayment) { Payment = payment.Id };
        }

        return new Prepayment(payment, principal, segment);
    }
}

/// <summary>The values of the Change instalment dialog: from which instalment, the new amount, optionally a new count.</summary>
public sealed record PlanChangeDraft
{
    public DateOnly? From { get; init; }

    public decimal? Amount { get; init; }

    /// <summary>Blank keeps the instalments the plan has from <see cref="From"/>.</summary>
    public int? Count { get; init; }

    public IReadOnlyList<LoanDraftError> Validate(LoanState state, DateOnly today, PeriodCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(state);
        var errors = new List<LoanDraftError>();
        void Add(LoanField field, LoanProblem problem) => errors.Add(new(field, problem));
        var instalments = LoanPlan.Instalments(state, calendar);
        if (LoanPlan.IsClosed(state, instalments))
        {
            Add(LoanField.Loan, LoanProblem.Closed);
            return errors;
        }

        if (From is null)
        {
            Add(LoanField.Date, LoanProblem.Required);
        }
        else if (!LoanPlan.ChangeableFrom(state, instalments, today).Any(i => i.Date == From))
        {
            Add(LoanField.Date, LoanProblem.NotChangeable);
        }

        if (Amount is null)
        {
            Add(LoanField.Amount, LoanProblem.Required);
        }
        else if (Amount <= 0)
        {
            Add(LoanField.Amount, LoanProblem.MustBePositive);
        }

        if (Count < 1)
        {
            Add(LoanField.Count, LoanProblem.MustBePositive);
        }

        return errors;
    }

    /// <summary>A <see cref="SegmentSource.Change"/> segment with the frequency and payment day in force at <see cref="From"/>.</summary>
    /// <exception cref="InvalidOperationException">From or the amount is missing.</exception>
    public PlanSegment ToSegment(LoanState state, PeriodCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (From is not { } from || Amount is not > 0)
        {
            throw new InvalidOperationException("The plan change draft has errors.");
        }

        var current = LoanPlan.SegmentAt(state, from);
        var count = Count ?? LoanPlan.CountFrom(LoanPlan.Instalments(state, calendar), from);
        return new PlanSegment(Guid.NewGuid(), state.Loan.Id, current.Frequency, from, current.PaymentDay,
            new Money(Amount.Value, state.Loan.Currency), Math.Max(count, 1), SegmentSource.Change);
    }
}
