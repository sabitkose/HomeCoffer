using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Debts;
using HomeCoffer.Domain.Loans;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Snapshots;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.Domain.Overview;

/// <summary>Where a payable comes from: an expense item, a card statement, a loan instalment or a personal debt payment.</summary>
public enum PayableSource
{
    Item,
    Card,
    Loan,
    PersonalDebt,
}

/// <summary>
/// Something still to be paid in one month: a planned or overdue payment cell (<see cref="Amount"/> is its plan), or the
/// potential spending left in a partly paid cell of a running month (<see cref="IsPotential"/>; its status is realized).
/// <see cref="DueDate"/> is the cell's first due date, if it has one.
/// </summary>
public sealed record Payable(PayableSource Source, Guid SourceId, string Name, BudgetMonth Month, DateOnly? DueDate,
    CellStatus Status, Money Amount)
{
    public bool IsPotential => Status == CellStatus.Realized;
}

/// <summary>
/// Every payment still open up to a month: expense items, card statements, loan instalments and personal debt payments.
/// Income and receivable collections are not payments. Overdue cells are never dropped with the budget year: they stay
/// until paid or unplanned.
/// </summary>
public static class Payables
{
    public static IReadOnlyList<Payable> Through(BudgetMonth last, SnapshotSources sources, DateOnly today, PeriodCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(calendar);
        var records = sources.Records.ToDictionary(r => (r.Line, r.Month));
        var payables = new List<Payable>();

        foreach (var item in sources.Items.Where(i => i.Kind == ItemKind.Expense))
        {
            for (var month = item.Schedule.FirstMonth(calendar); month <= last; month = month.Next())
            {
                var cell = CellEvaluator.Evaluate(item, month, records.GetValueOrDefault(((LineId)item.Id, month)), today, calendar);
                var due = CellEvaluator.CurrentPlan(item, month, calendar).Occurrences.Select(o => o.DueDate).Min();
                Add(payables, PayableSource.Item, item.Id.Value, item.Name, month, due, cell.Status, cell.Planned, cell.Potential);
            }
        }

        foreach (var card in sources.Cards)
        {
            for (var month = card.StartMonth; month <= last && card.IsActiveIn(month); month = month.Next())
            {
                var statement = sources.Statements.FirstOrDefault(s => s.Card == card.Id && s.Month == month);
                var cell = CardEvaluator.Evaluate(card, month, statement, records.GetValueOrDefault(((LineId)card.Id, month)),
                    records.GetValueOrDefault(((LineId)card.Id, month.Previous())), today, calendar);
                Add(payables, PayableSource.Card, card.Id.Value, card.Name, month, card.DueDateIn(month, calendar), cell.Status,
                    cell.Planned, Money.Zero(card.Currency));
            }
        }

        foreach (var state in sources.Loans)
        {
            var instalments = LoanPlan.Instalments(state, calendar);
            foreach (var month in instalments.Select(i => i.Month).Distinct().Where(m => m <= last))
            {
                var cell = LoanEvaluator.Evaluate(state, instalments, month, today, calendar);
                var due = instalments.Where(i => i.Month == month).Min(i => i.Date);
                Add(payables, PayableSource.Loan, state.Loan.Id.Value, state.Loan.Name, month, due, cell.Status, cell.Planned, cell.Potential);
            }
        }

        foreach (var state in sources.Debts.Where(s => s.Debt.Direction == DebtDirection.Debt))
        {
            var debt = state.Debt;
            for (var month = debt.StartMonth; month <= last; month = month.Next())
            {
                var cell = DebtEvaluator.Evaluate(state, month, today, calendar);
                Add(payables, PayableSource.PersonalDebt, debt.Id.Value, debt.Counterparty, month, DebtPlan.DueDateIn(debt, month, calendar),
                    cell.Status, cell.Planned, Money.Zero(debt.Currency));
            }
        }

        return payables;
    }

    private static void Add(List<Payable> payables, PayableSource source, Guid id, string name, BudgetMonth month, DateOnly? due,
        CellStatus status, Money? planned, Money potential)
    {
        if (status is CellStatus.Planned or CellStatus.Overdue && planned is { IsZero: false } plan)
        {
            payables.Add(new Payable(source, id, name, month, due, status, plan));
        }
        else if (status == CellStatus.Realized && !potential.IsZero)
        {
            payables.Add(new Payable(source, id, name, month, due, status, potential));
        }
    }
}
