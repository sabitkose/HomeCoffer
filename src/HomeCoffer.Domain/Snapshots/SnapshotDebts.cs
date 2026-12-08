using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Debts;
using HomeCoffer.Domain.Loans;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.Domain.Snapshots;

/// <summary>What a snapshot's debt and receivable lines are computed from. <see cref="Records"/> holds realized item and card cells.</summary>
public sealed record SnapshotSources(IReadOnlyList<LoanState> Loans, IReadOnlyList<Card> Cards, IReadOnlyList<Statement> Statements,
    IReadOnlyList<DebtState> Debts, IReadOnlyList<Item> Items, IReadOnlyList<CellRecord> Records)
{
    public static SnapshotSources None { get; } = new([], [], [], [], [], []);
}

/// <summary>
/// The real obligations and claims on a date: remaining loan principals, what is left of each card's latest statement,
/// personal debts and receivables, and overdue expenses. Future planned expenses and potential spending are not debts.
/// </summary>
public static class SnapshotDebts
{
    public static IReadOnlyList<SnapshotDebtLine> Compute(SnapshotSources sources, DateOnly date, PeriodCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(calendar);
        var month = calendar.MonthOf(date);
        var records = sources.Records.ToDictionary(r => (r.Line, r.Month));
        var lines = new List<SnapshotDebtLine>();

        // Loans: the principal the bank gave last, unless paid off by then.
        foreach (var state in sources.Loans)
        {
            if (state.Payoff is { } payoff && payoff.Date <= date)
            {
                continue;
            }

            if (state.Principals.LastOrDefault(p => p.Date <= date) is { Amount.Amount: > 0 } principal)
            {
                lines.Add(Line(DebtSide.Debt, DebtSource.Loan, state.Loan.Id.Value, state.Loan.Name, principal.Amount));
            }
        }

        // Cards: a later statement already includes an unpaid earlier one, so only the latest one up to this month counts.
        foreach (var card in sources.Cards)
        {
            var statement = sources.Statements.Where(s => s.Card == card.Id && s.Month <= month && card.IsActiveIn(s.Month)).MaxBy(s => s.Month);
            if (statement is null)
            {
                continue;
            }

            var left = statement.Amount.Amount - PaidBy(records.GetValueOrDefault(((LineId)card.Id, statement.Month)), date);
            if (left > 0)
            {
                lines.Add(Line(DebtSide.Debt, DebtSource.Card, card.Id.Value, card.Name, new Money(left, card.Currency)));
            }
        }

        // Personal debts and receivables: from their start month, with increases and payments dated up to the snapshot.
        foreach (var state in sources.Debts)
        {
            var debt = state.Debt;
            if (month < debt.StartMonth)
            {
                continue;
            }

            var increased = state.Increases.Where(i => i.Date <= date).Sum(i => i.Amount.Amount);
            var paid = state.Records.Values.Sum(r => PaidBy(r, date));
            var left = debt.StartRemaining.Amount + increased - paid;
            if (left > 0)
            {
                var side = debt.Direction == DebtDirection.Debt ? DebtSide.Debt : DebtSide.Receivable;
                lines.Add(Line(side, DebtSource.PersonalDebt, debt.Id.Value, debt.Counterparty, new Money(left, debt.Currency)));
            }
        }

        // Overdue expenses since each item's start (they do not lapse with the budget year), one line per currency. A cell
        // paid after the date was still overdue.
        var overdue = new List<Money>();
        foreach (var item in sources.Items.Where(i => i.Kind == ItemKind.Expense))
        {
            for (var m = item.Schedule.FirstMonth(calendar); m <= month; m = m.Next())
            {
                if (records.GetValueOrDefault(((LineId)item.Id, m)) is { } record && record.SubEntries.Any(e => e.Date <= date))
                {
                    continue;
                }

                var cell = CellEvaluator.Evaluate(item, m, null, date, calendar);
                if (cell.Status == CellStatus.Overdue && cell.Planned is { } planned)
                {
                    overdue.Add(planned);
                }
            }
        }

        foreach (var group in overdue.GroupBy(m => m.Currency))
        {
            lines.Add(new SnapshotDebtLine(Guid.NewGuid(), DebtSide.Debt, DebtSource.Overdue, null, null, Money.Sum(group, group.Key)));
        }

        return lines;
    }

    /// <summary>After a date change: corrected lines stay; computed lines replace the rest, unless a corrected line has their source.</summary>
    public static IReadOnlyList<SnapshotDebtLine> Merge(IReadOnlyList<SnapshotDebtLine> current, IReadOnlyList<SnapshotDebtLine> computed)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(computed);
        var corrected = current.Where(l => l.Corrected).ToArray();
        var kept = corrected.Select(l => l.Key).ToHashSet();
        return [.. corrected, .. computed.Where(l => !kept.Contains(l.Key))];
    }

    private static SnapshotDebtLine Line(DebtSide side, DebtSource source, Guid sourceId, string name, Money amount) =>
        new(Guid.NewGuid(), side, source, sourceId, name, amount);

    /// <summary>What was paid into the cell by <paramref name="date"/>.</summary>
    private static decimal PaidBy(CellRecord? record, DateOnly date) =>
        record?.SubEntries.Where(e => e.Date <= date).Sum(e => e.Amount.Amount) ?? 0m;
}
