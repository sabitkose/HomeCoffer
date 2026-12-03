namespace HomeCoffer.Domain.Tracking;

/// <summary>
/// The identity of a grid line that owns cells: an item or a card. Realized cells are stored by line, so items and
/// cards share the cell record rules (entries, frozen plan, undo).
/// </summary>
public readonly record struct LineId(Guid Value)
{
    public static implicit operator LineId(ItemId id) => new(id.Value);
}
