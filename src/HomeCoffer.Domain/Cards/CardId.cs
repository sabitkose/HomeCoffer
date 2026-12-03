using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.Domain.Cards;

public readonly record struct CardId(Guid Value)
{
    public static CardId New() => new(Guid.NewGuid());

    public static implicit operator LineId(CardId id) => new(id.Value);
}
