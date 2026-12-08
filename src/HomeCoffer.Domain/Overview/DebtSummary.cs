using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Snapshots;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.Domain.Overview;

/// <summary>
/// The debt summary of one currency. <see cref="Total"/>: remaining loan principals, card balances, personal debts,
/// overdue expenses and this month's other unpaid expenses (planned and potential); receivables are not deducted.
/// <see cref="ThisMonth"/>: everything of this month still to pay, overdue cells included. <see cref="OverdueEarlier"/>:
/// overdue cells of earlier months only, so it never overlaps <see cref="ThisMonth"/>.
/// </summary>
public sealed record DebtTotals(Currency Currency, Money Total, Money ThisMonth, Money OverdueEarlier, Money Receivable);

/// <summary>The Debts screen's summary and the Dashboard's debt box, one entry per currency.</summary>
public static class DebtSummary
{
    public static IReadOnlyList<DebtTotals> Of(SnapshotSources sources, DateOnly today, PeriodCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(calendar);
        var month = calendar.MonthOf(today);
        var lines = SnapshotDebts.Compute(sources, today, calendar);
        var payables = Payables.Through(month, sources, today, calendar);

        // The obligations a snapshot would count, plus this month's expenses not yet due or only partly paid. Loan
        // instalments and card statements are already inside the principal and the card balance.
        var debts = lines.Where(l => l.Side == DebtSide.Debt).Select(l => l.Amount)
            .Concat(payables.Where(p => p.Source == PayableSource.Item && p.Month == month && p.Status != CellStatus.Overdue)
                .Select(p => p.Amount))
            .ToArray();
        var receivables = lines.Where(l => l.Side == DebtSide.Receivable).Select(l => l.Amount).ToArray();
        var thisMonth = payables.Where(p => p.Month == month).Select(p => p.Amount).ToArray();
        var earlier = payables.Where(p => p.Month < month && p.Status == CellStatus.Overdue).Select(p => p.Amount).ToArray();

        return debts.Concat(receivables).Concat(thisMonth).Concat(earlier)
            .Select(m => m.Currency)
            .Distinct()
            .Select(currency => new DebtTotals(currency, Sum(debts, currency), Sum(thisMonth, currency), Sum(earlier, currency),
                Sum(receivables, currency)))
            .ToArray();
    }

    private static Money Sum(IEnumerable<Money> amounts, Currency currency) =>
        Money.Sum(amounts.Where(a => a.Currency == currency), currency);
}
