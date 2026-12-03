using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Tracking;
using MoneyValue = HomeCoffer.Domain.Monetary.Money;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Cards;

/// <summary>A TRY card due on the 15th, estimated at 12,000 a month, started January 2026.</summary>
internal static class CardFixture
{
    public static Card NewCard(int dueDay = 15, BudgetMonth? start = null) =>
        new(CardId.New(), "Card", Try, dueDay, TL(12000), start ?? M(2026, 1));

    /// <summary>A realized card cell: paid <paramref name="paid"/> against the frozen plan <paramref name="plan"/>.</summary>
    public static CellRecord Paid(Card card, BudgetMonth month, MoneyValue paid, MoneyValue? plan) =>
        CellRecord.Start(card.Id, card.Currency, month, plan, new SubEntry(paid, new DateOnly(month.Year, month.Month, 1)));
}
