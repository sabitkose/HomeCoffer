using System.Diagnostics;
using Microsoft.Data.Sqlite;

namespace HomeCoffer.Spike.Core;

/// <summary>
/// Verifies the local SQLite store: native library loads, WAL works on a real file,
/// JSON functions exist (change records), and bulk writes are fast enough.
/// </summary>
public static class DatabaseChecks
{
    public static IEnumerable<CheckResult> RunAll()
    {
        const string area = "SQLite";
        var path = Path.Combine(Path.GetTempPath(), $"homecoffer-spike-{Guid.NewGuid():N}.db");
        var cs = new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString();

        try
        {
            yield return Check.Run(area, "Native library and version", () =>
            {
                using var c = Open(cs);
                return $"SQLite {Scalar(c, "select sqlite_version()")}";
            });

            yield return Check.Run(area, "WAL journal mode", () =>
            {
                using var c = Open(cs);
                var mode = Scalar(c, "pragma journal_mode=wal");
                Check.Assert(string.Equals(mode, "wal", StringComparison.OrdinalIgnoreCase), $"journal_mode is {mode}");
                return mode!;
            });

            yield return Check.Run(area, "JSON functions", () =>
            {
                using var c = Open(cs);
                var v = Scalar(c, "select json_extract('{\"amount\":17000}', '$.amount')");
                Check.Assert(v == "17000", $"unexpected value {v}");
                return "json_extract ok";
            });

            yield return Check.Run(area, "Bulk insert 50k change records", () =>
            {
                using var c = Open(cs);
                Exec(c, "create table change_log (id integer primary key, device text, entity text, payload text, created_utc text)");
                var sw = Stopwatch.StartNew();
                using (var tx = c.BeginTransaction())
                {
                    using var cmd = c.CreateCommand();
                    cmd.CommandText = "insert into change_log (device, entity, payload, created_utc) values ($d, $e, $p, $t)";
                    var d = cmd.Parameters.Add("$d", SqliteType.Text);
                    var e = cmd.Parameters.Add("$e", SqliteType.Text);
                    var p = cmd.Parameters.Add("$p", SqliteType.Text);
                    var t = cmd.Parameters.Add("$t", SqliteType.Text);
                    for (var i = 0; i < 50_000; i++)
                    {
                        d.Value = "device-a";
                        e.Value = $"entry:{i % 600}";
                        p.Value = $"{{\"month\":{i % 12 + 1},\"amount\":{i * 3 % 20000}}}";
                        t.Value = DateTime.UtcNow.ToString("O");
                        cmd.ExecuteNonQuery();
                    }
                    tx.Commit();
                }
                var count = Scalar(c, "select count(*) from change_log");
                return $"{count} rows in {sw.ElapsedMilliseconds} ms";
            });
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            foreach (var f in new[] { path, path + "-wal", path + "-shm" })
                if (File.Exists(f)) File.Delete(f);
        }
    }

    private static SqliteConnection Open(string cs)
    {
        var c = new SqliteConnection(cs);
        c.Open();
        return c;
    }

    private static string? Scalar(SqliteConnection c, string sql)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        return Convert.ToString(cmd.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static void Exec(SqliteConnection c, string sql)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }
}
