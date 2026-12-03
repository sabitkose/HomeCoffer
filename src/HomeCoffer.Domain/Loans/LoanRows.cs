using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.Domain.Loans;

public sealed record LoanRow(LoanState State, IReadOnlyList<CellView> Cells, Money AnnualTotal)
{
    public Loan Loan => State.Loan;
}

/// <summary>The automatic "Loans" heading of one currency at the end of EXPENSES; not a stored group.</summary>
public sealed record LoanHeading(Currency Currency, IReadOnlyList<LoanRow> Rows, IReadOnlyList<GroupCell> Cells, Money AnnualTotal);

public sealed record LoanMovementRow(LoanState State, IReadOnlyList<LoanMovementCell> Cells, Money AnnualTotal)
{
    public Loan Loan => State.Loan;
}

/// <summary>The loan rows of one budget year: instalment headings (in the totals) and movement rows (not).</summary>
public sealed record LoanSections(IReadOnlyList<LoanHeading> Headings, IReadOnlyList<LoanMovementRow> Movements)
{
    /// <summary>The twelve instalment cells of every visible loan row, for the grid totals.</summary>
    public IReadOnlyList<IReadOnlyList<CellView>> InstalmentLines => Headings.SelectMany(h => h.Rows).Select(r => r.Cells).ToArray();
}

public static class LoanRows
{
    /// <param name="year">The budget year whose twelve months are built.</param>
    /// <param name="states">Every loan with all its rows (any year: the plan walks from the first segment).</param>
    /// <param name="today">The day used to decide planned versus overdue.</param>
    /// <param name="calendar">The period calendar of the budget.</param>
    /// <param name="showAll">Keep loans with nothing in the year.</param>
    public static LoanSections Build(BudgetYear year, IReadOnlyList<LoanState> states, DateOnly today, PeriodCalendar calendar,
        bool showAll = false)
    {
        ArgumentNullException.ThrowIfNull(states);
        ArgumentNullException.ThrowIfNull(calendar);
        var rows = new List<LoanRow>();
        var movements = new List<LoanMovementRow>();
        foreach (var state in states)
        {
            var instalments = LoanPlan.Instalments(state, calendar);
            var cells = year.Months.Select(m => LoanEvaluator.Evaluate(state, instalments, m, today, calendar)).ToArray();
            if (showAll || cells.Any(c => c.Status != CellStatus.Empty))
            {
                rows.Add(new LoanRow(state, cells, Money.Sum(cells.Select(c => c.Effective), state.Loan.Currency)));
            }

            var moves = year.Months.Select(m => LoanEvaluator.Movement(state, m, calendar)).ToArray();
            if (showAll || moves.Any(c => c.Status != CellStatus.Empty))
            {
                movements.Add(new LoanMovementRow(state, moves, Money.Sum(moves.Select(c => c.Total), state.Loan.Currency)));
            }
        }

        var headings = rows.GroupBy(r => r.Loan.Currency).Select(group =>
        {
            var members = group.ToArray();
            var cells = Enumerable.Range(0, 12).Select(month => new GroupCell(
                Money.Sum(members.Select(r => r.Cells[month].Effective), group.Key),
                GroupCell.StatusOf(members.Select(r => r.Cells[month].Status)))).ToArray();
            return new LoanHeading(group.Key, members, cells, Money.Sum(cells.Select(c => c.Total), group.Key));
        }).ToArray();
        return new LoanSections(headings, movements);
    }
}
