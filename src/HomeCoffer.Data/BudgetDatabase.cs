using System.Globalization;
using Microsoft.Data.Sqlite;

namespace HomeCoffer.Data;

/// <summary>
/// An open HomeCoffer database: one SQLite connection with foreign keys on, its schema brought up to date when
/// opened. A database written by a newer app version is refused rather than changed.
/// </summary>
public sealed class BudgetDatabase : IDisposable
{
    private BudgetDatabase(SqliteConnection connection, bool writeAheadLog)
    {
        Connection = connection;
        try
        {
            Execute("PRAGMA foreign_keys = ON;");
            Migrate();
            if (writeAheadLog)
            {
                Execute("PRAGMA journal_mode = WAL;");
            }

            DeviceId = LoadOrCreateDeviceId();
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    /// <summary>The schema version this app writes.</summary>
    public static int LatestVersion => Migrations.Scripts.Count;

    /// <summary>The database file in the OS application data folder.</summary>
    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HomeCoffer", "homecoffer.db");

    /// <summary>This device's id, made once when the database was created.</summary>
    public Guid DeviceId { get; private set; }

    internal SqliteConnection Connection { get; }

    /// <summary>Opens or creates the database file, creating its folder if needed.</summary>
    public static BudgetDatabase OpenFile(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var fullPath = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        var builder = new SqliteConnectionStringBuilder { DataSource = fullPath, Pooling = false };
        var connection = new SqliteConnection(builder.ToString());
        connection.Open();
        return new BudgetDatabase(connection, writeAheadLog: true);
    }

    /// <summary>A private in-memory database that lives until disposed (tests).</summary>
    public static BudgetDatabase OpenInMemory()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        return new BudgetDatabase(connection, writeAheadLog: false);
    }

    /// <summary>
    /// Replaces the database file at <paramref name="path"/> with a copy of this database (device id and change log
    /// included), in one step. Close every other connection to that file first.
    /// </summary>
    public void CopyTo(string path)
    {
        using var target = OpenFile(path);
        Connection.BackupDatabase(target.Connection);
    }

    /// <summary>A private in-memory copy of this database, to <see cref="ReplaceWith"/> it back after a failed write.</summary>
    public BudgetDatabase Copy()
    {
        var copy = OpenInMemory();
        copy.ReplaceWith(this);
        return copy;
    }

    /// <summary>
    /// Replaces everything in this open database with a copy of <paramref name="source"/>, device id included, in one
    /// step. Stop syncing first.
    /// </summary>
    public void ReplaceWith(BudgetDatabase source)
    {
        ArgumentNullException.ThrowIfNull(source);
        source.Connection.BackupDatabase(Connection);
        DeviceId = LoadOrCreateDeviceId();
    }

    public void Dispose() => Connection.Dispose();

    internal SqliteCommand Command(string sql, SqliteTransaction? transaction = null)
    {
        var command = Connection.CreateCommand();
        command.CommandText = sql;
        command.Transaction = transaction;
        return command;
    }

    internal void Execute(string sql, SqliteTransaction? transaction = null)
    {
        using var command = Command(sql, transaction);
        command.ExecuteNonQuery();
    }

    internal object? Scalar(string sql, SqliteTransaction? transaction = null)
    {
        using var command = Command(sql, transaction);
        return command.ExecuteScalar();
    }

    private void Migrate()
    {
        using var transaction = Connection.BeginTransaction();
        var version = Convert.ToInt32(Scalar("PRAGMA user_version;", transaction), CultureInfo.InvariantCulture);
        if (version > LatestVersion)
        {
            throw new InvalidOperationException(
                $"The database is at schema version {version}, newer than this app supports ({LatestVersion}). Update HomeCoffer.");
        }

        if (version == LatestVersion)
        {
            return;
        }

        var before = version;
        for (var next = version + 1; next <= LatestVersion; next++)
        {
            Execute(Migrations.Scripts[next - 1], transaction);
            Execute(string.Create(CultureInfo.InvariantCulture, $"PRAGMA user_version = {next};"), transaction);
        }

        if (before is > 0 and < EntityVersionsSchema)
        {
            BackfillEntityVersions(transaction);
        }

        transaction.Commit();
    }

    /// <summary>The schema version that added <c>entity_versions</c>.</summary>
    private const int EntityVersionsSchema = 9;

    /// <summary>Notes that change-log row <paramref name="changeId"/> is now the last change to <paramref name="entity"/>.</summary>
    internal void RecordEntityVersion(string entity, string changeId, SqliteTransaction transaction)
    {
        using var command = Command(
            """
            INSERT INTO entity_versions (entity, device_id, seq, at_utc, change_id)
            SELECT $entity, device_id, seq, at_utc, id FROM change_log WHERE id = $change
            ON CONFLICT (entity) DO UPDATE SET device_id = excluded.device_id, seq = excluded.seq,
                at_utc = excluded.at_utc, change_id = excluded.change_id;
            """,
            transaction);
        command.Parameters.AddWithValue("$entity", entity);
        command.Parameters.AddWithValue("$change", changeId);
        command.ExecuteNonQuery();
    }

    /// <summary>Fills <c>entity_versions</c> from the log of a database made before it existed.</summary>
    private void BackfillEntityVersions(SqliteTransaction transaction)
    {
        var rows = new List<(string Id, string Kind, string Payload)>();
        using (var command = Command("SELECT id, kind, payload FROM change_log ORDER BY at_utc, device_id, seq;", transaction))
        using (var reader = command.ExecuteReader())
        {
            while (reader.Read())
            {
                rows.Add((reader.GetString(0), reader.GetString(1), reader.GetString(2)));
            }
        }

        foreach (var (id, kind, payload) in rows)
        {
            if (ChangeEntity.Of(kind, payload) is { } entity)
            {
                RecordEntityVersion(entity, id, transaction);
            }
        }
    }

    private Guid LoadOrCreateDeviceId()
    {
        if (Scalar("SELECT id FROM device LIMIT 1;") is string existing)
        {
            return Guid.Parse(existing);
        }

        var id = Guid.NewGuid();
        using var command = Command("INSERT INTO device (id) VALUES ($id);");
        command.Parameters.AddWithValue("$id", id.ToString("D"));
        command.ExecuteNonQuery();
        return id;
    }
}
