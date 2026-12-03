using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.Domain.Cards;

public sealed record CardRow(Card Card, IReadOnlyList<CardCell> Cells, Money AnnualTotal);

/// <summary>The CARD PAYMENTS section of one budget year, in the given card order.</summary>
public static class CardRows
{
    /// <param name="year">The budget year whose twelve months are built.</param>
    /// <param name="cards">The cards in display order.</param>
    /// <param name="statements">Entered statements; each sets the plan of its card month.</param>
    /// <param name="records">Realized cells of the year and of the month before it (January's carry-over); others are ignored.</param>
    /// <param name="today">The day used to decide planned versus overdue.</param>
    /// <param name="calendar">The period calendar of the budget.</param>
    /// <param name="showAll">Keep cards with no active month in the year.</param>
    public static IReadOnlyList<CardRow> Build(BudgetYear year, IReadOnlyList<Card> cards, IReadOnlyCollection<Statement> statements,
        IReadOnlyCollection<CellRecord> records, DateOnly today, PeriodCalendar calendar, bool showAll = false)
    {
        ArgumentNullException.ThrowIfNull(cards);
        ArgumentNullException.ThrowIfNull(statements);
        ArgumentNullException.ThrowIfNull(records);
        var statementByCell = statements.ToDictionary(s => (s.Card, s.Month));
        var recordByCell = records.ToDictionary(r => (r.Line, r.Month));
        var rows = new List<CardRow>();
        foreach (var card in cards)
        {
            LineId line = card.Id;
            var cells = year.Months
                .Select(m => CardEvaluator.Evaluate(card, m, statementByCell.GetValueOrDefault((card.Id, m)),
                    recordByCell.GetValueOrDefault((line, m)), recordByCell.GetValueOrDefault((line, m.Previous())), today, calendar))
                .ToArray();
            if (showAll || cells.Any(c => c.Status != CellStatus.Empty))
            {
                rows.Add(new CardRow(card, cells, Money.Sum(cells.Select(c => c.Effective), card.Currency)));
            }
        }

        return rows;
    }
}
