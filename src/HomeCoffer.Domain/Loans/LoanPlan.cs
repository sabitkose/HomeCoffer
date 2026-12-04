using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Scheduling;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.Domain.Loans;

/// <summary>A loan with everything that changes it: plan segments, principal records, payments and realized instalment cells.</summary>
public sealed record LoanState
{
    private LoanState(Loan loan, IReadOnlyList<PlanSegment> segments, IReadOnlyList<PrincipalRecord> principals,
        IReadOnlyList<LoanPayment> payments, IReadOnlyDictionary<BudgetMonth, CellRecord> records)
    {
        Loan = loan;
        Segments = segments;
        Principals = principals;
        Payments = payments;
        Records = records;
    }

    public Loan Loan { get; }

    /// <summary>By start date; segments with the same start keep the order they were added in (the later one wins).</summary>
    public IReadOnlyList<PlanSegment> Segments { get; }

    /// <summary>By date; records of the same date keep the order they were added in.</summary>
    public IReadOnlyList<PrincipalRecord> Principals { get; }

    /// <summary>Prepayments and the payoff, by date.</summary>
    public IReadOnlyList<LoanPayment> Payments { get; }

    /// <summary>The realized instalment cells by month.</summary>
    public IReadOnlyDictionary<BudgetMonth, CellRecord> Records { get; }

    public LoanPayment? Payoff => Payments.FirstOrDefault(p => p.Kind == LoanPaymentKind.Payoff);

    /// <summary>The current remaining principal (the latest record).</summary>
    public PrincipalRecord LatestPrincipal => Principals[^1];

    /// <summary>A realized instalment, a payment or a plan change exists: the state-today fields can no longer change.</summary>
    public bool HasHistory => Records.Count > 0 || Payments.Count > 0 || Segments.Count > 1;

    /// <summary>
    /// The state-today fields can no longer be corrected: there is history or a principal update (rewriting the initial
    /// principal would otherwise hide the update or silently revert the current principal).
    /// </summary>
    public bool IsStartLocked => HasHistory || Principals.Count > 1;

    /// <summary>The currency can no longer change (it locks with the start).</summary>
    public bool IsCurrencyLocked => IsStartLocked;

    /// <summary>The day the loan was added: the date of its initial principal record.</summary>
    public DateOnly StartDate => Principals.First(p => p.Source == PrincipalSource.Initial).Date;

    public CellRecord? RecordOf(BudgetMonth month) => Records.GetValueOrDefault(month);

    /// <summary>Builds the state from rows in stored order; rows of other loans are ignored.</summary>
    /// <exception cref="ArgumentException">The loan has no plan segment or no principal record.</exception>
    public static LoanState Of(Loan loan, IEnumerable<PlanSegment> segments, IEnumerable<PrincipalRecord> principals,
        IEnumerable<LoanPayment> payments, IEnumerable<CellRecord> records)
    {
        ArgumentNullException.ThrowIfNull(loan);
        ArgumentNullException.ThrowIfNull(segments);
        ArgumentNullException.ThrowIfNull(principals);
        ArgumentNullException.ThrowIfNull(payments);
        ArgumentNullException.ThrowIfNull(records);
        LineId line = loan.Id;
        var ownSegments = segments.Where(s => s.Loan == loan.Id).OrderBy(s => s.Start).ToArray(); // OrderBy is stable
        var ownPrincipals = principals.Where(p => p.Loan == loan.Id).OrderBy(p => p.Date).ToArray();
        if (ownSegments.Length == 0 || ownPrincipals.Length == 0)
        {
            throw new ArgumentException($"Loan '{loan.Name}' needs a plan segment and a principal record.", nameof(segments));
        }

        return new LoanState(loan, ownSegments, ownPrincipals,
            payments.Where(p => p.Loan == loan.Id).OrderBy(p => p.Date).ToArray(),
            records.Where(r => r.Line == line).ToDictionary(r => r.Month));
    }
}

/// <summary>One planned instalment.</summary>
public sealed record Instalment(DateOnly Date, BudgetMonth Month, Money Amount);

/// <summary>
/// The instalments of a loan from its plan segments: each segment produces its count of instalments until the next
/// segment starts; a payoff drops every instalment dated after it. Realized months keep their frozen plan
/// (see <see cref="CellRecord"/>); everything here is the current plan.
/// </summary>
public static class LoanPlan
{
    /// <summary>The date of the segment's instalment number <paramref name="index"/> (0 = the start).</summary>
    public static DateOnly DateOf(PlanSegment segment, int index, PeriodCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(segment);
        ArgumentNullException.ThrowIfNull(calendar);
        return segment.Frequency switch
        {
            LoanFrequency.Monthly => DueDays.In(segment.PaymentDay!.Value, calendar.MonthOf(segment.Start).AddMonths(index), calendar),
            LoanFrequency.Biweekly => segment.Start.AddDays(14 * index),
            _ => segment.Start.AddDays(7 * index),
        };
    }

    public static IReadOnlyList<Instalment> Instalments(LoanState state, PeriodCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(calendar);
        var payoff = state.Payoff?.Date;
        var instalments = new List<Instalment>();
        for (var s = 0; s < state.Segments.Count; s++)
        {
            var segment = state.Segments[s];
            DateOnly? nextStart = s + 1 < state.Segments.Count ? state.Segments[s + 1].Start : null;
            for (var k = 0; k < segment.Count; k++)
            {
                var date = DateOf(segment, k, calendar);
                if (date >= nextStart || date > payoff)
                {
                    break;
                }

                instalments.Add(new Instalment(date, calendar.MonthOf(date), segment.Amount));
            }
        }

        return instalments;
    }

    /// <summary>The sum of the instalments due in the month; null when none is.</summary>
    public static Money? PlanOf(IReadOnlyList<Instalment> instalments, BudgetMonth month, Currency currency)
    {
        ArgumentNullException.ThrowIfNull(instalments);
        var due = instalments.Where(i => i.Month == month).ToArray();
        return due.Length == 0 ? null : Money.Sum(due.Select(i => i.Amount), currency);
    }

    /// <summary>Paid off, or every planned instalment's month is realized. Computed, never stored.</summary>
    public static bool IsClosed(LoanState state, IReadOnlyList<Instalment> instalments)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(instalments);
        return state.Payoff is not null || (instalments.Count > 0 && instalments.All(i => state.RecordOf(i.Month) is not null));
    }

    /// <summary>When and how a closed loan closed: the payoff date, or the last instalment's date; null while open.</summary>
    public static (DateOnly Date, bool PaidOff)? ClosedOn(LoanState state, IReadOnlyList<Instalment> instalments)
    {
        if (!IsClosed(state, instalments))
        {
            return null;
        }

        return state.Payoff is { } payoff ? (payoff.Date, true) : (instalments[^1].Date, false);
    }

    /// <summary>The first instalment whose month is not realized; null when there is none or the loan is paid off.</summary>
    public static Instalment? Next(LoanState state, IReadOnlyList<Instalment> instalments)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(instalments);
        return state.Payoff is not null ? null : instalments.FirstOrDefault(i => state.RecordOf(i.Month) is null);
    }

    /// <summary>The planned instalments whose month is not realized yet.</summary>
    public static int Remaining(LoanState state, IReadOnlyList<Instalment> instalments)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(instalments);
        return instalments.Count(i => state.RecordOf(i.Month) is null);
    }

    /// <summary>The instalments dated on or after <paramref name="from"/>.</summary>
    public static int CountFrom(IReadOnlyList<Instalment> instalments, DateOnly from)
    {
        ArgumentNullException.ThrowIfNull(instalments);
        return instalments.Count(i => i.Date >= from);
    }

    /// <summary>The first instalment dated after <paramref name="date"/>.</summary>
    public static Instalment? FirstAfter(IReadOnlyList<Instalment> instalments, DateOnly date)
    {
        ArgumentNullException.ThrowIfNull(instalments);
        return instalments.FirstOrDefault(i => i.Date > date);
    }

    /// <summary>
    /// Why a principal update, prepayment or payoff cannot be dated <paramref name="date"/>: before the loan's start
    /// (<see cref="LoanState.StartDate"/>) or after today; null when it can.
    /// </summary>
    public static LoanProblem? DateProblem(LoanState state, DateOnly date, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(state);
        return date < state.StartDate ? LoanProblem.BeforeStart
            : date > today ? LoanProblem.InFuture
            : null;
    }

    /// <summary>
    /// The first instalment dated after <paramref name="date"/> whose month is not realized: where a prepayment's segment
    /// starts (an instalment already paid keeps the plan it was paid under).
    /// </summary>
    public static Instalment? FirstUnpaidAfter(LoanState state, IReadOnlyList<Instalment> instalments, DateOnly date)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(instalments);
        return instalments.FirstOrDefault(i => i.Date > date && state.RecordOf(i.Month) is null);
    }

    /// <summary>The segment in force on <paramref name="date"/>: the last one starting on or before it, else the first.</summary>
    public static PlanSegment SegmentAt(LoanState state, DateOnly date)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state.Segments.LastOrDefault(s => s.Start <= date) ?? state.Segments[0];
    }

    /// <summary>"61/120": the total minus the remaining instalments, within 0…total; null without a total.</summary>
    public static (int Paid, int Total)? Progress(LoanState state, IReadOnlyList<Instalment> instalments)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (state.Loan.TotalInstalments is not { } total)
        {
            return null;
        }

        return (Math.Clamp(total - Remaining(state, instalments), 0, total), total);
    }

    /// <summary>
    /// A payment can be undone unless its prepayment segment is no longer the latest one: a later plan change or
    /// prepayment took its count or amount from it, so that one goes first (the rule of deleting a plan change).
    /// </summary>
    public static bool IsUndoable(LoanState state, Guid paymentId)
    {
        ArgumentNullException.ThrowIfNull(state);
        var segment = state.Segments.FirstOrDefault(s => s.Payment == paymentId);
        return segment is null || segment == state.Segments[^1];
    }

    /// <summary>
    /// The instalments a plan change can start from: dated today or later, not before the latest segment's start, in a
    /// month that is not realized.
    /// </summary>
    public static IReadOnlyList<Instalment> ChangeableFrom(LoanState state, IReadOnlyList<Instalment> instalments, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(instalments);
        var latestStart = state.Segments[^1].Start;
        return instalments.Where(i => i.Date >= today && i.Date >= latestStart && state.RecordOf(i.Month) is null).ToArray();
    }
}
