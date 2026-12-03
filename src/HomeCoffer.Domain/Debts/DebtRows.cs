using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.Domain.Debts;

public sealed record DebtRow(DebtState State, IReadOnlyList<DebtCell> Cells, Money AnnualTotal)
{
    public PersonalDebt Debt => State.Debt;
}

/// <summary>The two subgroups of the movements section: personal debt payments and receivable collections.</summary>
public sealed record DebtSections(IReadOnlyList<DebtRow> Debts, IReadOnlyList<DebtRow> Receivables)
{
    public bool IsEmpty => Debts.Count == 0 && Receivables.Count == 0;
}

/// <summary>The personal debt rows of one budget year, in the given order.</summary>
public static class DebtRows
{
    /// <param name="year">The budget year whose twelve months are built.</param>
    /// <param name="states">Every record with its increases and all its payments (any year: the plan walks from the start month).</param>
    /// <param name="today">The day used to decide planned versus overdue.</param>
    /// <param name="calendar">The period calendar of the budget.</param>
    /// <param name="showAll">Keep records with nothing in the year.</param>
    public static DebtSections Build(BudgetYear year, IReadOnlyList<DebtState> states, DateOnly today, PeriodCalendar calendar,
        bool showAll = false)
    {
        ArgumentNullException.ThrowIfNull(states);
        var debts = new List<DebtRow>();
        var receivables = new List<DebtRow>();
        foreach (var state in states)
        {
            var cells = year.Months.Select(m => DebtEvaluator.Evaluate(state, m, today, calendar)).ToArray();
            if (showAll || cells.Any(c => c.Status != CellStatus.Empty))
            {
                var row = new DebtRow(state, cells, Money.Sum(cells.Select(c => c.Effective), state.Debt.Currency));
                (state.Debt.Direction == DebtDirection.Debt ? debts : receivables).Add(row);
            }
        }

        return new DebtSections(debts, receivables);
    }
}
