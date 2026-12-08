using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Family;

namespace HomeCoffer.Data;

public sealed partial class BudgetStore
{
    /// <summary>The household's family members in their list order.</summary>
    public IReadOnlyList<FamilyMember> LoadFamilyMembers()
    {
        using var command = _database.Command("SELECT id, name FROM family_members ORDER BY sort_order;");
        using var reader = command.ExecuteReader();
        var members = new List<FamilyMember>();
        while (reader.Read())
        {
            members.Add(new FamilyMember(new FamilyMemberId(Guid.Parse(reader.GetString(0))), reader.GetString(1)));
        }

        return members;
    }

    /// <summary>
    /// Replaces the family list with <paramref name="members"/> in that order, in one change: new members are added, the others renamed,
    /// and a member left out is deleted; the accounts it owned become shared.
    /// </summary>
    /// <exception cref="ArgumentException">A name is repeated (ignoring case), or an id is repeated.</exception>
    public void SaveFamilyMembers(IReadOnlyList<FamilyMember> members)
    {
        ArgumentNullException.ThrowIfNull(members);
        if (FamilyRules.Problem(members.Select(m => m.Name)) is not null || members.DistinctBy(m => m.Id).Count() != members.Count)
        {
            throw new ArgumentException("Family members need distinct names and ids.", nameof(members));
        }

        var kept = members.Select(m => m.Id).ToHashSet();
        var removed = LoadFamilyMembers().Where(m => !kept.Contains(m.Id)).ToArray();
        var payload = Payload.Write(w =>
        {
            w.WriteStartArray("members");
            foreach (var member in members)
            {
                w.WriteStartObject();
                w.WriteString("id", Codec.Id(member.Id.Value));
                w.WriteString("name", member.Name);
                w.WriteEndObject();
            }

            w.WriteEndArray();
        });
        Write("FamilyMembersChanged", payload, transaction =>
        {
            foreach (var member in removed)
            {
                using var unown = _database.Command("UPDATE asset_accounts SET owner_id = NULL WHERE owner_id = $id;", transaction);
                Add(unown, "$id", Codec.Id(member.Id.Value));
                unown.ExecuteNonQuery();
                using var delete = _database.Command("DELETE FROM family_members WHERE id = $id;", transaction);
                Add(delete, "$id", Codec.Id(member.Id.Value));
                delete.ExecuteNonQuery();
            }

            for (var i = 0; i < members.Count; i++)
            {
                using var upsert = _database.Command(
                    """
                    INSERT INTO family_members (id, name, sort_order) VALUES ($id, $name, $order)
                    ON CONFLICT (id) DO UPDATE SET name = excluded.name, sort_order = excluded.sort_order;
                    """, transaction);
                Add(upsert, "$id", Codec.Id(members[i].Id.Value));
                Add(upsert, "$name", members[i].Name);
                Add(upsert, "$order", i + 1);
                upsert.ExecuteNonQuery();
            }
        });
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
