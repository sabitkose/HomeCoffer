using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.Data;

public sealed partial class BudgetStore
{
    /// <summary>Moves an item just before or after another item of the same section and group.</summary>
    /// <exception cref="KeyNotFoundException">No item has one of these ids.</exception>
    /// <exception cref="InvalidOperationException">The two items are not on the same level.</exception>
    public void MoveItem(ItemId item, ItemId target, bool after)
    {
        var moved = LoadItem(item);
        var other = LoadItem(target);
        if (moved.Kind != other.Kind || moved.Group != other.Group)
        {
            throw new InvalidOperationException($"'{moved.Name}' and '{other.Name}' are not in the same group.");
        }

        var level = LoadItems().Where(i => i.Kind == moved.Kind && i.Group == moved.Group).Select(i => i.Id.Value).ToList();
        if (Moved(level, item.Value, target.Value, after) is { } order)
        {
            var payload = OrderPayload(moved.Group, moved.Kind, order);
            Write("ItemsReordered", payload, transaction =>
                SortSlots.Reorder(_database, transaction, "items", order.Select(Codec.Id)));
        }
    }

    /// <summary>Moves a group just before or after another group of the same section and parent.</summary>
    /// <exception cref="InvalidOperationException">A group is unknown, or the two are not on the same level.</exception>
    public void MoveGroup(GroupId group, GroupId target, bool after)
    {
        var groups = LoadGroups();
        var moved = groups.Single(g => g.Id == group);
        var other = groups.Single(g => g.Id == target);
        if (moved.Kind != other.Kind || moved.Parent != other.Parent)
        {
            throw new InvalidOperationException($"'{moved.Name}' and '{other.Name}' are not on the same level.");
        }

        var level = groups.Where(g => g.Kind == moved.Kind && g.Parent == moved.Parent).Select(g => g.Id.Value).ToList();
        if (Moved(level, group.Value, target.Value, after) is { } order)
        {
            var payload = OrderPayload(moved.Parent, moved.Kind, order);
            Write("GroupsReordered", payload, transaction =>
                SortSlots.Reorder(_database, transaction, "item_groups", order.Select(Codec.Id)));
        }
    }

    /// <summary>The level's new order, or null when the move changes nothing.</summary>
    private static List<Guid>? Moved(List<Guid> level, Guid moved, Guid target, bool after)
    {
        if (moved == target)
        {
            return null;
        }

        var order = level.Where(id => id != moved).ToList();
        order.Insert(order.IndexOf(target) + (after ? 1 : 0), moved);
        return order.SequenceEqual(level) ? null : order;
    }

    // "id" names the level (the parent group, or the section at the top), so sync sees two devices reordering it.
    private static string OrderPayload(GroupId? parent, ItemKind kind, List<Guid> order) =>
        Payload.Write(w =>
        {
            w.WriteString("id", parent is { } p ? Codec.Id(p.Value) : kind.ToString());
            w.WriteStartArray("ids");
            foreach (var id in order)
            {
                w.WriteStringValue(Codec.Id(id));
            }

            w.WriteEndArray();
        });
}
