using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Family;
using Microsoft.Data.Sqlite;

namespace HomeCoffer.Data;

public sealed partial class BudgetStore
{
    /// <summary>The household's family members in their list order.</summary>
    public IReadOnlyList<FamilyMember> LoadFamilyMembers() => LoadFamilyRows().Select(r => r.Member).ToList();

    // Members added on two devices at once get the same sort order; the id breaks the tie the same way everywhere.
    private List<(FamilyMember Member, long Order)> LoadFamilyRows()
    {
        using var command = _database.Command("SELECT id, name, sort_order FROM family_members ORDER BY sort_order, id;");
        using var reader = command.ExecuteReader();
        var rows = new List<(FamilyMember, long)>();
        while (reader.Read())
        {
            rows.Add((new FamilyMember(new FamilyMemberId(Guid.Parse(reader.GetString(0))), reader.GetString(1)), reader.GetInt64(2)));
        }

        return rows;
    }

    /// <summary>
    /// Saves the family list as edited, in one transaction, logging one change per member that was added, renamed, moved or
    /// deleted, so edits of different members on different devices do not overwrite each other. The accounts a deleted member
    /// owned become shared.
    /// </summary>
    /// <param name="members">The list as it should be, in order.</param>
    /// <param name="basedOn">
    /// The list the edit started from, when it may be older than the stored one: only what differs from it is saved, so a
    /// member that arrived from another device in the meantime stays. Null means the stored list.
    /// </param>
    /// <exception cref="ArgumentException">A name is repeated (ignoring case), or an id is repeated.</exception>
    public void SaveFamilyMembers(IReadOnlyList<FamilyMember> members, IReadOnlyList<FamilyMember>? basedOn = null)
    {
        ArgumentNullException.ThrowIfNull(members);
        if (FamilyRules.Problem(members.Select(m => m.Name)) is not null || members.DistinctBy(m => m.Id).Count() != members.Count)
        {
            throw new ArgumentException("Family members need distinct names and ids.", nameof(members));
        }

        var stored = LoadFamilyRows().ToDictionary(r => r.Member.Id);
        var before = (basedOn ?? LoadFamilyMembers()).ToDictionary(m => m.Id);
        var kept = members.Select(m => m.Id).ToHashSet();
        using var transaction = _database.Connection.BeginTransaction();

        foreach (var id in before.Keys.Where(id => !kept.Contains(id) && stored.ContainsKey(id)))
        {
            var text = Codec.Id(id.Value);
            Write(transaction, "FamilyMemberDeleted", Payload.Write(w => w.WriteString("id", text)), t =>
            {
                using var unown = _database.Command("UPDATE asset_accounts SET owner_id = NULL WHERE owner_id = $id;", t);
                Add(unown, "$id", text);
                unown.ExecuteNonQuery();
                using var delete = _database.Command("DELETE FROM family_members WHERE id = $id;", t);
                Add(delete, "$id", text);
                delete.ExecuteNonQuery();
            });
        }

        var last = (Order: 0L, Id: "");
        foreach (var member in members)
        {
            var id = Codec.Id(member.Id.Value);
            var exists = stored.TryGetValue(member.Id, out var row);
            var known = before.TryGetValue(member.Id, out var old);
            if (known && !exists)
            {
                continue; // deleted on another device while it was being edited
            }

            var inPlace = exists && (row.Order > last.Order || (row.Order == last.Order && string.CompareOrdinal(id, last.Id) > 0));
            var order = inPlace ? row.Order : last.Order + 1;
            last = (order, id);
            var name = known && old!.Name == member.Name && exists ? row.Member.Name : member.Name;
            if (exists && name == row.Member.Name && order == row.Order)
            {
                continue;
            }

            var owned = exists ? OwnedBy(id, transaction) : [];
            var payload = Payload.Write(w =>
            {
                w.WriteString("id", id);
                w.WriteString("name", name);
                w.WriteNumber("order", order);
                if (exists)
                {
                    // Lets another device that deleted the member give the accounts back when this change wins.
                    w.WriteStartArray("owns");
                    owned.ForEach(w.WriteStringValue);
                    w.WriteEndArray();
                }
            });
            Write(transaction, exists ? "FamilyMemberChanged" : "FamilyMemberAdded", payload, t =>
            {
                using var upsert = _database.Command(
                    """
                    INSERT INTO family_members (id, name, sort_order) VALUES ($id, $name, $order)
                    ON CONFLICT (id) DO UPDATE SET name = excluded.name, sort_order = excluded.sort_order;
                    """, t);
                Add(upsert, "$id", id);
                Add(upsert, "$name", name);
                Add(upsert, "$order", order);
                upsert.ExecuteNonQuery();
            });
        }

        transaction.Commit();
    }

    private List<string> OwnedBy(string memberId, SqliteTransaction transaction)
    {
        using var command = _database.Command("SELECT id FROM asset_accounts WHERE owner_id = $id ORDER BY id;", transaction);
        Add(command, "$id", memberId);
        using var reader = command.ExecuteReader();
        var ids = new List<string>();
        while (reader.Read())
        {
            ids.Add(reader.GetString(0));
        }

        return ids;
    }

    /// <exception cref="ArgumentException">The account's owner is not in the family list.</exception>
    private void CheckOwner(Asset asset)
    {
        if (asset.Owner is { } owner && LoadFamilyMembers().All(m => m.Id != owner))
        {
            throw new ArgumentException($"The owner of '{asset.Name}' is not in the family list.", nameof(asset));
        }
    }
}
