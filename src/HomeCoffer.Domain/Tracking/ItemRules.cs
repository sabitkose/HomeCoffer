using HomeCoffer.Domain.Monetary;

namespace HomeCoffer.Domain.Tracking;

/// <summary>Rules for changing items and groups, shared by the item dialog and storage.</summary>
public static class ItemRules
{
    /// <summary>An item with realized cells can only be ended, so past figures stay intact.</summary>
    public static bool CanDelete(bool hasRealizedCells) => !hasRealizedCells;

    /// <summary>Realized amounts are kept in the item's currency and counted by its kind, so both lock.</summary>
    public static bool KindAndCurrencyLocked(bool hasRealizedCells) => hasRealizedCells;

    /// <summary>Everything in a group has the group's kind and currency.</summary>
    public static bool Fits(ItemKind kind, Currency currency, Group group)
    {
        ArgumentNullException.ThrowIfNull(group);
        return group.Kind == kind && group.Currency == currency;
    }

    public static IEnumerable<Group> CompatibleGroups(ItemKind kind, Currency currency, IEnumerable<Group> groups)
    {
        ArgumentNullException.ThrowIfNull(groups);
        return groups.Where(g => Fits(kind, currency, g));
    }

    /// <summary>True when a group with the same parent and kind already has this name (ignoring case and surrounding spaces).</summary>
    public static bool IsGroupNameTaken(string name, ItemKind kind, GroupId? parent, IEnumerable<Group> groups)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(groups);
        var wanted = name.Trim();
        return groups.Any(g => g.Parent == parent && g.Kind == kind
            && string.Equals(g.Name.Trim(), wanted, StringComparison.OrdinalIgnoreCase));
    }
}
