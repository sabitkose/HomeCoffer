using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.Domain.Debts;

/// <summary>Everything the grid and the cell dialog need to show one personal debt cell.</summary>
/// <param name="Debt">The record this cell belongs to.</param>
/// <param name="Status">Empty, planned, overdue or realized.</param>
/// <param name="Planned">The current plan, or the one frozen at realization; null when nothing is planned.</param>
/// <param name="Actual">The sum of the entries if realized; otherwise null.</param>
/// <param name="Effective">The actual amount if realized, else the plan, else zero. Never part of the totals.</param>
/// <param name="AdverseDeviation">Paid or collected less than the plan.</param>
/// <param name="Deviation">Actual minus the frozen plan if realized; otherwise null.</param>
public sealed record DebtCell(
    PersonalDebtId Debt,
    CellStatus Status,
    Money? Planned,
    Money? Actual,
    Money Effective,
    bool AdverseDeviation,
    Money? Deviation);

/// <summary>Applies the personal debt rules to one month. Status follows the card rules with the debt's due date.</summary>
public static class DebtEvaluator
{
    public static DebtCell Evaluate(DebtState state, BudgetMonth month, DateOnly today, PeriodCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(calendar);
        var debt = state.Debt;
        if (state.RecordOf(month) is { SubEntries.Count: > 0 } record)
        {
            var actual = record.Actual;
            var planned = record.PlannedAtRealization;
            return new DebtCell(debt.Id, CellStatus.Realized, planned, actual, actual,
                AdverseDeviation: planned is { } p && actual < p,
                Deviation: planned is { } basis ? actual - basis : null);
        }

        if (DebtPlan.PlanOf(state, month, calendar) is not { } plan)
        {
            return new DebtCell(debt.Id, CellStatus.Empty, null, null, Money.Zero(debt.Currency), false, null);
        }

        var overdue = today > calendar.RangeOf(month).End || DebtPlan.DueDateIn(debt, month, calendar) < today;
        return new DebtCell(debt.Id, overdue ? CellStatus.Overdue : CellStatus.Planned, plan, null, plan, false, null);
    }

    /// <summary>The plans of every overdue month added up (zero when none is overdue).</summary>
    public static Money OverdueAmount(DebtState state, DateOnly today, PeriodCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(calendar);
        var overdue = Money.Zero(state.Debt.Currency);
        for (var month = state.Debt.StartMonth; month <= calendar.MonthOf(today); month = month.Next())
        {
            if (Evaluate(state, month, today, calendar) is { Status: CellStatus.Overdue, Planned: { } planned })
            {
                overdue += planned;
            }
        }

        return overdue;
    }
}
