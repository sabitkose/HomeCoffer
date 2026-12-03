using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.Domain.Loans;

/// <summary>One month of a loan's movements row: its prepayments and payoff. Never planned, never in the totals.</summary>
public sealed record LoanMovementCell(LoanId Loan, CellStatus Status, Money Total, IReadOnlyList<LoanPayment> Payments);

/// <summary>
/// The instalment line follows the item rules with the loan plan: planned before the due date, overdue once a due date
/// has passed or the month has ended, realized cells keep their frozen plan. Paying less than planned is adverse.
/// </summary>
public static class LoanEvaluator
{
    public static CellView Evaluate(LoanState state, IReadOnlyList<Instalment> instalments, BudgetMonth month, DateOnly today,
        PeriodCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(instalments);
        ArgumentNullException.ThrowIfNull(calendar);
        var loan = state.Loan;
        var id = new ItemId(loan.Id.Value);
        var zero = Money.Zero(loan.Currency);
        var monthEnded = today > calendar.RangeOf(month).End;

        if (state.RecordOf(month) is { SubEntries.Count: > 0 } record)
        {
            var actual = record.Actual;
            var planned = record.PlannedAtRealization;
            var shortfall = planned is { } p && actual < p ? p - actual : zero;
            return new CellView(id, ItemKind.Expense, loan.Currency, CellStatus.Realized, planned, actual, actual,
                Potential: monthEnded ? zero : shortfall,
                AdverseDeviation: planned is { } plan && actual < plan,
                Deviation: planned is { } basis ? actual - basis : null);
        }

        if (LoanPlan.PlanOf(instalments, month, loan.Currency) is not { } planNow)
        {
            return new CellView(id, ItemKind.Expense, loan.Currency, CellStatus.Empty, null, null, zero, zero, false, null);
        }

        var overdue = monthEnded || instalments.Any(i => i.Month == month && i.Date < today);
        return new CellView(id, ItemKind.Expense, loan.Currency, overdue ? CellStatus.Overdue : CellStatus.Planned,
            planNow, null, planNow, zero, false, null);
    }

    /// <summary>The plans of every overdue month added up (zero when none is overdue).</summary>
    public static Money OverdueAmount(LoanState state, IReadOnlyList<Instalment> instalments, DateOnly today, PeriodCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(instalments);
        ArgumentNullException.ThrowIfNull(calendar);
        var overdue = Money.Zero(state.Loan.Currency);
        foreach (var month in instalments.Select(i => i.Month).Distinct().Where(m => m <= calendar.MonthOf(today)))
        {
            if (Evaluate(state, instalments, month, today, calendar) is { Status: CellStatus.Overdue, Planned: { } planned })
            {
                overdue += planned;
            }
        }

        return overdue;
    }

    public static LoanMovementCell Movement(LoanState state, BudgetMonth month, PeriodCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(calendar);
        var payments = state.Payments.Where(p => calendar.MonthOf(p.Date) == month).ToArray();
        return new LoanMovementCell(state.Loan.Id, payments.Length > 0 ? CellStatus.Realized : CellStatus.Empty,
            Money.Sum(payments.Select(p => p.Amount), state.Loan.Currency), payments);
    }
}
