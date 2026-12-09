using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;

namespace HomeCoffer.Data;

/// <summary>
/// The whole synced state of a database as one file (gzip-compressed JSON), so a new device can start from it instead of
/// replaying every change. Every table is included except the device-local ones (<c>device</c>, <c>conflicts</c>,
/// <c>sync_positions</c>); the position map is rebuilt from the change log when the snapshot is loaded.
/// </summary>
public static class StateSnapshot
{
    private const int Format = 1;
    private static readonly string[] DeviceLocalTables = ["device", "conflicts", "sync_positions"];

    /// <summary>Writes the current state, read in one transaction.</summary>
    public static byte[] Export(BudgetDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        using var transaction = database.Connection.BeginTransaction();
        var tables = new JsonObject();
        foreach (var table in TableNames(database, transaction))
        {
            using var command = database.Command($"SELECT * FROM \"{table}\";", transaction);
            using var reader = command.ExecuteReader();
            var columns = new JsonArray();
            for (var i = 0; i < reader.FieldCount; i++)
            {
                columns.Add(reader.GetName(i));
            }

            var rows = new JsonArray();
            while (reader.Read())
            {
                var row = new JsonArray();
                for (var i = 0; i < reader.FieldCount; i++)
                {
                    row.Add(Encode(reader.GetValue(i)));
                }

                rows.Add(row);
            }

            tables[table] = new JsonObject { ["columns"] = columns, ["rows"] = rows };
        }

        var root = new JsonObject
        {
            ["format"] = Format,
            ["schema"] = Convert.ToInt32(database.Scalar("PRAGMA user_version;", transaction), CultureInfo.InvariantCulture),
            ["tables"] = tables,
        };

        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true))
        using (var writer = new Utf8JsonWriter(gzip))
        {
            root.WriteTo(writer);
        }

        return output.ToArray();
    }

    /// <summary>True when the database holds no user data at all (a fresh install; its default settings do not count).</summary>
    public static bool IsEmpty(BudgetDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        foreach (var table in TableNames(database, null).Where(t => t != "settings"))
        {
            if (Convert.ToInt64(database.Scalar($"SELECT COUNT(*) FROM \"{table}\";"), CultureInfo.InvariantCulture) > 0)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The last row of every device's log that the snapshot contains.</summary>
    public static IReadOnlyDictionary<Guid, long> Positions(ReadOnlySpan<byte> snapshot)
    {
        var positions = new Dictionary<Guid, long>();
        var root = Parse(snapshot);
        var log = root["tables"]?["change_log"] ?? throw new InvalidDataException("The snapshot has no change log.");
        var columns = log["columns"]!.AsArray().Select(c => c!.GetValue<string>()).ToList();
        var device = columns.IndexOf("device_id");
        var seq = columns.IndexOf("seq");
        foreach (var row in log["rows"]!.AsArray())
        {
            var id = Guid.Parse(row![device]!.GetValue<string>());
            var value = row[seq]!.GetValue<long>();
            positions[id] = Math.Max(positions.GetValueOrDefault(id), value);
        }

        return positions;
    }

    /// <summary>Loads a snapshot into an empty database, in one transaction.</summary>
    /// <exception cref="InvalidOperationException">The database already holds data.</exception>
    /// <exception cref="InvalidDataException">The file is damaged or written by a newer version.</exception>
    public static void Load(BudgetDatabase database, ReadOnlySpan<byte> snapshot)
    {
        ArgumentNullException.ThrowIfNull(database);
        if (!IsEmpty(database))
        {
            throw new InvalidOperationException("A snapshot can only be loaded into an empty database.");
        }

        var root = Parse(snapshot);
        if (root["format"]?.GetValue<int>() != Format || root["schema"]?.GetValue<int>() > BudgetDatabase.LatestVersion)
        {
            throw new InvalidDataException("The snapshot was written by a newer version of HomeCoffer.");
        }

        var known = TableNames(database, null).ToHashSet(StringComparer.Ordinal);
        using var transaction = database.Connection.BeginTransaction();
        database.Execute("PRAGMA defer_foreign_keys = ON;", transaction);
        try
        {
            foreach (var (table, content) in root["tables"]!.AsObject())
            {
                if (!known.Contains(table))
                {
                    throw new InvalidDataException($"The snapshot has an unknown table '{table}'.");
                }

                var columns = content!["columns"]!.AsArray().Select(c => c!.GetValue<string>()).ToList();
                foreach (var column in columns)
                {
                    if (column.Contains('"', StringComparison.Ordinal))
                    {
                        throw new InvalidDataException("The snapshot has an invalid column name.");
                    }
                }

                if (table == "settings")
                {
                    database.Execute("DELETE FROM settings;", transaction);
                }

                var names = string.Join(", ", columns.Select(c => $"\"{c}\""));
                var marks = string.Join(", ", columns.Select((_, i) => "$p" + i.ToString(CultureInfo.InvariantCulture)));
                using var insert = database.Command($"INSERT INTO \"{table}\" ({names}) VALUES ({marks});", transaction);
                foreach (var row in content["rows"]!.AsArray())
                {
                    insert.Parameters.Clear();
                    for (var i = 0; i < columns.Count; i++)
                    {
                        insert.Parameters.AddWithValue("$p" + i.ToString(CultureInfo.InvariantCulture), Decode(row![i]));
                    }

                    insert.ExecuteNonQuery();
                }
            }

            database.Execute(
                """
                INSERT INTO sync_positions (device_id, applied_seq)
                SELECT device_id, MAX(seq) FROM change_log WHERE device_id <> (SELECT id FROM device) GROUP BY device_id;
                """, transaction);
            transaction.Commit();
        }
        catch (Exception e) when (e is SqliteException or JsonException or InvalidOperationException or FormatException or NullReferenceException)
        {
            throw new InvalidDataException("The snapshot is damaged.", e);
        }
    }

    private static JsonNode Parse(ReadOnlySpan<byte> snapshot)
    {
        try
        {
            using var input = new MemoryStream(snapshot.ToArray());
            using var gzip = new GZipStream(input, CompressionMode.Decompress);
            return JsonNode.Parse(gzip) ?? throw new InvalidDataException("The snapshot is empty.");
        }
        catch (Exception e) when (e is JsonException or InvalidDataException or IOException)
        {
            throw new InvalidDataException("The snapshot is damaged.", e);
        }
    }

    private static List<string> TableNames(BudgetDatabase database, SqliteTransaction? transaction)
    {
        using var command = database.Command(
            "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%' ORDER BY name;", transaction);
        using var reader = command.ExecuteReader();
        var names = new List<string>();
        while (reader.Read())
        {
            if (!DeviceLocalTables.Contains(reader.GetString(0)))
            {
                names.Add(reader.GetString(0));
            }
        }

        return names;
    }

    // null, integers and text are plain JSON; reals and blobs are tagged so they come back as the same SQLite type.
    private static JsonNode? Encode(object value) => value switch
    {
        DBNull => null,
        long l => JsonValue.Create(l),
        string s => JsonValue.Create(s),
        double d => new JsonObject { ["r"] = d.ToString("R", CultureInfo.InvariantCulture) },
        byte[] b => new JsonObject { ["b"] = Convert.ToBase64String(b) },
        _ => throw new InvalidOperationException("Unexpected column type " + value.GetType().Name),
    };

    private static object Decode(JsonNode? node) => node switch
    {
        null => DBNull.Value,
        JsonObject o when o["r"] is { } r => double.Parse(r.GetValue<string>(), CultureInfo.InvariantCulture),
        JsonObject o when o["b"] is { } b => Convert.FromBase64String(b.GetValue<string>()),
        JsonValue v when v.TryGetValue<long>(out var l) => l,
        JsonValue v when v.TryGetValue<string>(out var s) => s,
        _ => throw new InvalidDataException("The snapshot has an unreadable value."),
    };
}
