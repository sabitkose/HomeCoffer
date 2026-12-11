using Microsoft.Data.Sqlite;

namespace HomeCoffer.Data;

/// <summary>
/// Puts rows in a new order by handing their own <c>sort_order</c> values out again, so rows not named keep their
/// places. Shared by the store and by replaying the change log; ids no longer present are passed over.
/// </summary>
internal static class SortSlots
{
    public static void Reorder(BudgetDatabase database, SqliteTransaction transaction, string table, IEnumerable<string> ids)
    {
        var present = new List<(string Id, long Slot)>();
        foreach (var id in ids)
        {
            using var select = database.Command($"SELECT sort_order FROM {table} WHERE id = $id;", transaction);
            select.Parameters.AddWithValue("$id", id);
            if (select.ExecuteScalar() is long slot)
            {
                present.Add((id, slot));
            }
        }

        var slots = present.Select(p => p.Slot).Order().ToArray();
        for (var i = 0; i < present.Count; i++)
        {
            using var update = database.Command($"UPDATE {table} SET sort_order = $order WHERE id = $id;", transaction);
            update.Parameters.AddWithValue("$order", slots[i]);
            update.Parameters.AddWithValue("$id", present[i].Id);
            update.ExecuteNonQuery();
        }
    }
}
