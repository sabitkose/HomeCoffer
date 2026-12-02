using HomeCoffer.Domain.Monetary;

namespace HomeCoffer.Domain.Tracking;

public readonly record struct GroupId(Guid Value)
{
    public static GroupId New() => new(Guid.NewGuid());
}

/// <summary>
/// A group heading (Bills > Electricity, Water). Groups nest. Everything inside a group has the group's
/// kind and currency, so its total is always one figure. Amounts cannot be entered on a group.
/// </summary>
public sealed record Group(GroupId Id, string Name, ItemKind Kind, Currency Currency, GroupId? Parent);
