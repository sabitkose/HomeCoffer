using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;

namespace HomeCoffer.Domain.Cards;

/// <summary>A card's actual statement for the budget month its due date falls in. Zero means nothing to pay.</summary>
public sealed record Statement
{
    public Statement(CardId Card, BudgetMonth Month, Money Amount, Money? Minimum = null)
    {
        if (Amount.Amount < 0)
        {
            throw new ArgumentException("A statement cannot be negative.", nameof(Amount));
        }

        if (Minimum is { } minimum && (minimum.Currency != Amount.Currency || minimum.Amount <= 0 || minimum.Amount > Amount.Amount))
        {
            throw new ArgumentException("The minimum payment must be positive and not above the statement.", nameof(Minimum));
        }

        this.Card = Card;
        this.Month = Month;
        this.Amount = Amount;
        this.Minimum = Minimum;
    }

    public CardId Card { get; init; }

    public BudgetMonth Month { get; init; }

    public Money Amount { get; init; }

    public Money? Minimum { get; init; }
}
