using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Scheduling;

namespace HomeCoffer.Domain.Tracking;

/// <summary>Applies the payment tracking rules to one cell: status, amounts, deviation and potential.</summary>
public static class CellEvaluator
{
    public static CellView Evaluate(Item item, BudgetMonth month, CellRecord? record, DateOnly today, PeriodCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(calendar);
        var zero = Money.Zero(item.Currency);
        var monthEnded = today > calendar.RangeOf(month).End;

        if (record is { SubEntries.Count: > 0 })
        {
            var actual = record.Actual;
            var planned = record.PlannedAtRealization;
            var shortfall = planned is { } p && actual < p ? p - actual : zero;
            var adverse = planned is { } plan && (item.Kind == ItemKind.Expense
                ? actual > plan
                : monthEnded && actual < plan);
            return new CellView(item.Id, item.Kind, item.Currency, CellStatus.Realized,
                planned, actual, actual,
                Potential: monthEnded ? zero : shortfall,
                adverse,
                planned is { } basis ? actual - basis : null);
        }

        var (currentPlan, occurrences) = CurrentPlan(item, month, calendar);
        if (currentPlan is not { } plannedAmount)
        {
            return new CellView(item.Id, item.Kind, item.Currency, CellStatus.Empty, null, null, zero, zero, false, null);
        }

        var overdue = monthEnded || occurrences.Any(o => o.DueDate is { } due && due < today);
        return new CellView(item.Id, item.Kind, item.Currency, overdue ? CellStatus.Overdue : CellStatus.Planned,
            plannedAmount, null, plannedAmount, zero, false, null);
    }

    /// <summary>The current plan for a cell: the item amount times the occurrences in the month, if any.</summary>
    internal static (Money? Planned, IReadOnlyList<Occurrence> Occurrences) CurrentPlan(Item item, BudgetMonth month, PeriodCalendar calendar)
    {
        var occurrences = item.Schedule.OccurrencesIn(calendar, calendar.YearOf(month)).Where(o => o.Month == month).ToArray();
        var planned = item.PlannedAmount is { } amount && occurrences.Length > 0 ? amount.Times(occurrences.Length) : (Money?)null;
        return (planned, occurrences);
    }
}
