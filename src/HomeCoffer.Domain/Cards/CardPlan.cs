using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.Domain.Cards;

/// <summary>A card month's plan; <see cref="CarryOver"/> is already included in <see cref="Amount"/>.</summary>
public sealed record CardMonthPlan(Money Amount, Money CarryOver, Money? Minimum);

/// <summary>The planning rules of card statement payments.</summary>
public static class CardPlan
{
    /// <summary>How far ahead a statement may be entered.</summary>
    public const int StatementMonthsAhead = 12;

    /// <summary>
    /// The plan of a card month: the statement if one was entered; otherwise the estimate plus what was left unpaid
    /// last month (only when last month was realized below its frozen plan). Null outside the card's active months.
    /// Carry-over is never stored, so correcting last month's payment changes it.
    /// </summary>
    public static CardMonthPlan? PlanOf(Card card, BudgetMonth month, Statement? statement, CellRecord? previous)
    {
        ArgumentNullException.ThrowIfNull(card);
        if (!card.IsActiveIn(month))
        {
            return null;
        }

        var zero = Money.Zero(card.Currency);
        if (statement is not null)
        {
            return new CardMonthPlan(statement.Amount, zero, statement.Minimum);
        }

        var carry = previous is { PlannedAtRealization: { } frozen } && previous.Actual < frozen ? frozen - previous.Actual : zero;
        return new CardMonthPlan(card.EstimatedStatement + carry, carry, null);
    }

    /// <summary>The month "Update statement" opens on: the first unrealized month from now (not before the start).</summary>
    public static BudgetMonth SuggestedStatementMonth(Card card, BudgetMonth current, Func<BudgetMonth, bool> isRealized)
    {
        ArgumentNullException.ThrowIfNull(card);
        ArgumentNullException.ThrowIfNull(isRealized);
        var month = current < card.StartMonth ? card.StartMonth : current;
        while (isRealized(month))
        {
            month = month.Next();
        }

        return month;
    }

    /// <summary>Months a statement may be entered for: unrealized active months from the start month to 12 months ahead.</summary>
    public static IReadOnlyList<BudgetMonth> StatementMonths(Card card, BudgetMonth current, Func<BudgetMonth, bool> isRealized)
    {
        ArgumentNullException.ThrowIfNull(card);
        ArgumentNullException.ThrowIfNull(isRealized);
        var last = current.AddMonths(StatementMonthsAhead);
        var months = new List<BudgetMonth>();
        for (var m = card.StartMonth; m <= last; m = m.Next())
        {
            if (card.IsActiveIn(m) && !isRealized(m))
            {
                months.Add(m);
            }
        }

        return months;
    }
}
