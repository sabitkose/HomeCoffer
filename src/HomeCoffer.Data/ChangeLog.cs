using System.Globalization;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace HomeCoffer.Data;

/// <summary>One row of the change log as sync moves it between devices.</summary>
/// <param name="Id">The row's own id.</param>
/// <param name="DeviceId">The device that wrote it.</param>
/// <param name="Seq">Its position in that device's log, from 1 without gaps.</param>
/// <param name="AtUtc">When it was written, as stored (<c>yyyy-MM-ddTHH:mm:ss.fffffffZ</c>, ordinal-comparable).</param>
/// <param name="Kind">What happened, for example <c>ItemChanged</c>.</param>
/// <param name="Payload">The JSON describing it.</param>
/// <param name="Seen">The last row of each device (itself included) the writer had applied when it wrote this row.</param>
public sealed record ChangeRecord(
    Guid Id, Guid DeviceId, long Seq, string AtUtc, string Kind, string Payload, IReadOnlyDictionary<Guid, long> Seen);

/// <summary>What <see cref="ChangeLog.Apply"/> did with a remote row.</summary>
public enum ApplyOutcome
{
    /// <summary>The row changed the current state.</summary>
    Applied,

    /// <summary>Already applied; nothing happened.</summary>
    Duplicate,

    /// <summary>
    /// A row it follows has not arrived yet (an earlier row of the same device, or one the writer had seen from another
    /// device). Try again after more rows were applied.
    /// </summary>
    NotYet,

    /// <summary>The same record was changed on two devices without either seeing the other; both values are kept, one is shown.</summary>
    Conflict,
}

/// <summary>
/// The change log as seen by sync: reads this device's rows for sending and applies other devices' rows to the current
/// state in causal order, noting conflicts. Rows of other devices are also stored in the log, so any device holds the whole history.
/// </summary>
public sealed class ChangeLog(BudgetDatabase database)
{
    /// <summary>This device's id.</summary>
    public Guid DeviceId => database.DeviceId;

    /// <summary>The rows of a device after <paramref name="afterSeq"/>, in order, at most <paramref name="limit"/>.</summary>
    public IReadOnlyList<ChangeRecord> Read(Guid device, long afterSeq, int limit = int.MaxValue)
    {
        using var command = database.Command(
            "SELECT id, device_id, seq, at_utc, kind, payload, seen FROM change_log WHERE device_id = $device AND seq > $after ORDER BY seq LIMIT $limit;");
        command.Parameters.AddWithValue("$device", Codec.Id(device));
        command.Parameters.AddWithValue("$after", afterSeq);
        command.Parameters.AddWithValue("$limit", limit);
        using var reader = command.ExecuteReader();
        var rows = new List<ChangeRecord>();
        while (reader.Read())
        {
            rows.Add(new ChangeRecord(Guid.Parse(reader.GetString(0)), Guid.Parse(reader.GetString(1)), reader.GetInt64(2),
                reader.GetString(3), reader.GetString(4), reader.GetString(5), ParseSeen(reader.GetString(6))));
        }

        return rows;
    }

    /// <summary>How far this database holds a device's log: its own last row, or how far the other device's rows were applied.</summary>
    public long Position(Guid device) => Position(device, null);

    private long Position(Guid device, SqliteTransaction? transaction)
    {
        using var command = database.Command(
            device == DeviceId
                ? "SELECT COALESCE(MAX(seq), 0) FROM change_log WHERE device_id = $device;"
                : "SELECT COALESCE(MAX(applied_seq), 0) FROM sync_positions WHERE device_id = $device;",
            transaction);
        command.Parameters.AddWithValue("$device", Codec.Id(device));
        return Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    /// <summary>Conflicts nobody has resolved yet.</summary>
    public int UnresolvedConflicts =>
        Convert.ToInt32(database.Scalar("SELECT COUNT(*) FROM conflicts WHERE resolved = 0;"), CultureInfo.InvariantCulture);

    /// <summary>Applies a row written by another device, in one transaction.</summary>
    /// <exception cref="ArgumentException">The row is this device's own.</exception>
    /// <exception cref="InvalidDataException">The row's kind or payload is not understood.</exception>
    public ApplyOutcome Apply(ChangeRecord row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (row.DeviceId == DeviceId)
        {
            throw new ArgumentException("A device does not apply its own rows.", nameof(row));
        }

        using var transaction = database.Connection.BeginTransaction();
        var position = Position(row.DeviceId, transaction);
        if (row.Seq <= position)
        {
            return ApplyOutcome.Duplicate;
        }

        if (row.Seq != position + 1 || row.Seen.Any(s => s.Key != row.DeviceId && Position(s.Key, transaction) < s.Value))
        {
            return ApplyOutcome.NotYet;
        }

        var outcome = ApplyOutcome.Applied;
        var apply = true;
        var entity = IsAddition(row.Kind) ? null : ChangeEntity.Of(row.Kind, row.Payload);
        var addedEntity = ChangeEntity.Of(row.Kind, row.Payload);
        if (entity is not null && Version(entity, transaction) is { } local
            && local.DeviceId != row.DeviceId && local.Seq > row.Seen.GetValueOrDefault(local.DeviceId))
        {
            var localKind = KindOf(local.ChangeId, transaction);
            if (!(IsRemoval(row.Kind) && IsRemoval(localKind)))
            {
                var remoteWins = RemoteWins(row, local, localKind);
                outcome = ApplyOutcome.Conflict;
                apply = remoteWins;
                var (kept, other) = remoteWins ? (Codec.Id(row.Id), local.ChangeId) : (local.ChangeId, Codec.Id(row.Id));
                using var conflict = database.Command(
                    "INSERT INTO conflicts (id, entity, kept_change_id, other_change_id, detected_utc) VALUES ($id, $entity, $kept, $other, $at);",
                    transaction);
                conflict.Parameters.AddWithValue("$id", Codec.Id(Guid.NewGuid()));
                conflict.Parameters.AddWithValue("$entity", entity);
                conflict.Parameters.AddWithValue("$kept", kept);
                conflict.Parameters.AddWithValue("$other", other);
                conflict.Parameters.AddWithValue("$at", row.AtUtc);
                conflict.ExecuteNonQuery();
            }
        }

        if (apply)
        {
            ChangeApplier.Apply(database, transaction, row.Kind, row.Payload);
        }

        using (var insert = database.Command(
            "INSERT INTO change_log (id, device_id, seq, at_utc, kind, payload, seen) VALUES ($id, $device, $seq, $at, $kind, $payload, $seen);",
            transaction))
        {
            insert.Parameters.AddWithValue("$id", Codec.Id(row.Id));
            insert.Parameters.AddWithValue("$device", Codec.Id(row.DeviceId));
            insert.Parameters.AddWithValue("$seq", row.Seq);
            insert.Parameters.AddWithValue("$at", row.AtUtc);
            insert.Parameters.AddWithValue("$kind", row.Kind);
            insert.Parameters.AddWithValue("$payload", row.Payload);
            insert.Parameters.AddWithValue("$seen", FormatSeen(row.Seen));
            insert.ExecuteNonQuery();
        }

        if (apply && addedEntity is not null)
        {
            database.RecordEntityVersion(addedEntity, Codec.Id(row.Id), transaction);
        }

        using (var advance = database.Command(
            """
            INSERT INTO sync_positions (device_id, applied_seq) VALUES ($device, $seq)
            ON CONFLICT (device_id) DO UPDATE SET applied_seq = excluded.applied_seq;
            """, transaction))
        {
            advance.Parameters.AddWithValue("$device", Codec.Id(row.DeviceId));
            advance.Parameters.AddWithValue("$seq", row.Seq);
            advance.ExecuteNonQuery();
        }

        transaction.Commit();
        return outcome;
    }

    private static bool IsAddition(string kind) => kind.EndsWith("Added", StringComparison.Ordinal);

    private static bool IsRemoval(string kind) =>
        kind.EndsWith("Deleted", StringComparison.Ordinal) || kind.EndsWith("Undone", StringComparison.Ordinal);

    /// <summary>A change beats a removal (except that a deleted group stays deleted: its items have already moved); otherwise the later row wins, the larger device id breaking a tie.</summary>
    private static bool RemoteWins(ChangeRecord remote, (Guid DeviceId, long Seq, string AtUtc, string ChangeId) local, string localKind)
    {
        if (remote.Kind == "GroupDeleted" || localKind == "GroupDeleted")
        {
            return remote.Kind == "GroupDeleted";
        }

        if (IsRemoval(remote.Kind) != IsRemoval(localKind))
        {
            return !IsRemoval(remote.Kind);
        }

        var byTime = string.CompareOrdinal(remote.AtUtc, local.AtUtc);
        return byTime != 0 ? byTime > 0 : remote.DeviceId.CompareTo(local.DeviceId) > 0;
    }

    private (Guid DeviceId, long Seq, string AtUtc, string ChangeId)? Version(string entity, SqliteTransaction transaction)
    {
        using var command = database.Command("SELECT device_id, seq, at_utc, change_id FROM entity_versions WHERE entity = $entity;", transaction);
        command.Parameters.AddWithValue("$entity", entity);
        using var reader = command.ExecuteReader();
        return reader.Read() ? (Guid.Parse(reader.GetString(0)), reader.GetInt64(1), reader.GetString(2), reader.GetString(3)) : null;
    }

    private string KindOf(string changeId, SqliteTransaction transaction)
    {
        using var command = database.Command("SELECT kind FROM change_log WHERE id = $id;", transaction);
        command.Parameters.AddWithValue("$id", changeId);
        return (string)command.ExecuteScalar()!;
    }

    internal static Dictionary<Guid, long> ParseSeen(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.EnumerateObject().ToDictionary(p => Guid.Parse(p.Name), p => p.Value.GetInt64());
    }

    private static string FormatSeen(IReadOnlyDictionary<Guid, long> seen)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            foreach (var (device, seq) in seen.OrderBy(p => p.Key))
            {
                writer.WriteNumber(Codec.Id(device), seq);
            }

            writer.WriteEndObject();
        }

        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }
}
