using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.Domain.Cards;

/// <summary>Everything the grid and the cell dialog need to show one card payment cell.</summary>
/// <param name="Card">The card this cell belongs to.</param>
/// <param name="Status">Empty, planned, overdue or realized.</param>
/// <param name="Planned">The current plan, or the one frozen at realization. Null when the card is not active then.</param>
/// <param name="Actual">The sum of the entries if realized; otherwise null.</param>
/// <param name="Effective">The actual amount if realized, else the plan, else zero. Never part of the totals.</param>
/// <param name="AdverseDeviation">Paid less than the plan (part of the statement carries over).</param>
/// <param name="Deviation">Actual minus the frozen plan if realized; otherwise null.</param>
/// <param name="CarryOver">Unpaid part of last month included in this month's current plan.</param>
/// <param name="Minimum">The minimum payment of this month's statement, if entered.</param>
/// <param name="BelowMinimum">Realized below <paramref name="Minimum"/>.</param>
public sealed record CardCell(
    CardId Card,
    CellStatus Status,
    Money? Planned,
    Money? Actual,
    Money Effective,
    bool AdverseDeviation,
    Money? Deviation,
    Money CarryOver,
    Money? Minimum,
    bool BelowMinimum);

/// <summary>Applies the card payment rules to one month. Status follows the item rules, with the card's due date.</summary>
public static class CardEvaluator
{
    public static CardCell Evaluate(Card card, BudgetMonth month, Statement? statement, CellRecord? record, CellRecord? previous,
        DateOnly today, PeriodCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(card);
        ArgumentNullException.ThrowIfNull(calendar);
        var zero = Money.Zero(card.Currency);
        var plan = CardPlan.PlanOf(card, month, statement, previous);
        var carry = plan?.CarryOver ?? zero;
        var minimum = statement?.Minimum;

        if (record is { SubEntries.Count: > 0 })
        {
            var actual = record.Actual;
            var planned = record.PlannedAtRealization;
            return new CardCell(card.Id, CellStatus.Realized, planned, actual, actual,
                AdverseDeviation: planned is { } p && actual < p,
                Deviation: planned is { } basis ? actual - basis : null,
                carry, minimum,
                BelowMinimum: minimum is { } min && actual < min);
        }

        if (plan is null || plan.Amount.IsZero) // nothing to pay: no plan, never overdue
        {
            return new CardCell(card.Id, CellStatus.Empty, null, null, zero, false, null, zero, null, false);
        }

        var overdue = today > calendar.RangeOf(month).End || card.DueDateIn(month, calendar) < today;
        return new CardCell(card.Id, overdue ? CellStatus.Overdue : CellStatus.Planned, plan.Amount, null, plan.Amount,
            false, null, carry, minimum, false);
    }
}
