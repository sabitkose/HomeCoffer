using Microsoft.Data.Sqlite;

namespace HomeCoffer.Data.Tests;

/// <summary>
/// The central sync invariant: replaying a database's own change log into an empty database gives the same state.
/// Storage test classes call this when they finish, so every scenario they build is also a replay scenario.
/// </summary>
internal static class ReplayAssert
{
    private static readonly string[] Skipped = ["change_log", "device", "entity_versions", "conflicts", "sync_positions"];

    public static void Matches(BudgetDatabase source)
    {
        using var replayed = BudgetDatabase.OpenInMemory();
        var rows = new List<(string Kind, string Payload)>();
        using (var command = source.Command("SELECT kind, payload FROM change_log ORDER BY at_utc, seq;"))
        using (var reader = command.ExecuteReader())
        {
            while (reader.Read())
            {
                rows.Add((reader.GetString(0), reader.GetString(1)));
            }
        }

        foreach (var (kind, payload) in rows)
        {
            using var transaction = replayed.Connection.BeginTransaction();
            ChangeApplier.Apply(replayed, transaction, kind, payload);
            transaction.Commit();
        }

        foreach (var table in Tables(source))
        {
            Assert.True(Dump(source, table).SequenceEqual(Dump(replayed, table)), $"Replaying the change log gives a different '{table}' table.");
        }
    }

    private static List<string> Tables(BudgetDatabase database)
    {
        using var command = database.Command("SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%' ORDER BY name;");
        using var reader = command.ExecuteReader();
        var names = new List<string>();
        while (reader.Read())
        {
            if (!Skipped.Contains(reader.GetString(0)))
            {
                names.Add(reader.GetString(0));
            }
        }

        return names;
    }

    private static List<string> Dump(BudgetDatabase database, string table)
    {
        using var command = database.Command($"SELECT * FROM {table};");
        using var reader = command.ExecuteReader();
        var rows = new List<string>();
        while (reader.Read())
        {
            rows.Add(string.Join("|", Enumerable.Range(0, reader.FieldCount).Select(i => reader.IsDBNull(i) ? "∅" : reader.GetValue(i).ToString())));
        }

        rows.Sort(StringComparer.Ordinal);
        return rows;
    }
}
