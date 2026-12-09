using System.Globalization;
using System.Text.Json;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Snapshots;
using Microsoft.Data.Sqlite;

namespace HomeCoffer.Data;

public sealed partial class BudgetStore
{
    private static readonly string[] SnapshotTables = ["snapshot_rates", "snapshot_accounts", "snapshot_lines"];

    /// <summary>Every snapshot by date, with its rates, account figures and lines in entry order.</summary>
    public IReadOnlyList<Snapshot> LoadSnapshots()
    {
        var heads = new List<(SnapshotId Id, DateOnly Date)>();
        ReadRows("SELECT id, date FROM snapshots ORDER BY date;",
            r => heads.Add((new SnapshotId(Guid.Parse(r.GetString(0))), Codec.ParseDate(r.GetString(1)))));
        if (heads.Count == 0)
        {
            return [];
        }

        var rates = new Dictionary<Guid, Dictionary<ValuationUnit, decimal>>();
        var byHand = new Dictionary<Guid, List<ValuationUnit>>();
        ReadRows("SELECT snapshot_id, unit, usd_per_unit, by_hand FROM snapshot_rates;", r =>
        {
            var id = Guid.Parse(r.GetString(0));
            if (!rates.TryGetValue(id, out var table))
            {
                table = new Dictionary<ValuationUnit, decimal>();
                rates[id] = table;
            }

            var unit = ValuationUnit.Parse(r.GetString(1));
            table[unit] = Codec.ParseAmount(r.GetString(2));
            if (r.GetInt64(3) == 1)
            {
                RowsOf(byHand, id).Add(unit);
            }
        });

        var accounts = new Dictionary<Guid, List<SnapshotAccountLine>>();
        ReadRows("SELECT snapshot_id, account_id, amount, currency FROM snapshot_accounts ORDER BY seq;", r =>
            RowsOf(accounts, Guid.Parse(r.GetString(0))).Add(new SnapshotAccountLine(new AssetId(Guid.Parse(r.GetString(1))),
                Codec.ParseAmount(r.GetString(2)), Text(r, 3) is { } currency ? Currency.Parse(currency) : null)));

        var lines = new Dictionary<Guid, List<SnapshotDebtLine>>();
        ReadRows("SELECT snapshot_id, id, side, source_kind, source_id, name, currency, amount, corrected FROM snapshot_lines ORDER BY seq;", r =>
            RowsOf(lines, Guid.Parse(r.GetString(0))).Add(new SnapshotDebtLine(Guid.Parse(r.GetString(1)), Codec.ParseEnum<DebtSide>(r.GetString(2)),
                Codec.ParseEnum<DebtSource>(r.GetString(3)), Text(r, 4) is { } source ? Guid.Parse(source) : null, Text(r, 5),
                new Money(Codec.ParseAmount(r.GetString(7)), Currency.Parse(r.GetString(6))), r.GetInt64(8) == 1)));

        return heads.Select(h => new Snapshot(h.Id, h.Date,
                new RateTable(rates.TryGetValue(h.Id.Value, out var table) ? table : new Dictionary<ValuationUnit, decimal>(),
                    byHand.TryGetValue(h.Id.Value, out var typed) ? typed : null),
                accounts.TryGetValue(h.Id.Value, out var figures) ? figures : [],
                lines.TryGetValue(h.Id.Value, out var debts) ? debts : []))
            .ToArray();
    }

    /// <summary>Every saved version of a snapshot, oldest first: when it was added and each time it was changed.</summary>
    public IReadOnlyList<SnapshotRevision> LoadSnapshotHistory(SnapshotId id)
    {
        var revisions = new List<SnapshotRevision>();
        ReadRows(
            "SELECT at_utc, payload FROM change_log WHERE kind IN ('SnapshotAdded', 'SnapshotChanged') AND json_extract(payload, '$.id') = $id ORDER BY at_utc, seq;",
            r => revisions.Add(new SnapshotRevision(DateTimeOffset.Parse(r.GetString(0), CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal), ParseSnapshotPayload(r.GetString(1)))),
            command => Add(command, "$id", Codec.Id(id.Value)));
        return revisions;
    }

    private static Snapshot ParseSnapshotPayload(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var rates = root.GetProperty("rates").EnumerateObject()
            .ToDictionary(p => ValuationUnit.Parse(p.Name), p => Codec.ParseAmount(p.Value.GetString()!));
        var byHand = root.GetProperty("ratesByHand").EnumerateArray().Select(e => ValuationUnit.Parse(e.GetString()!)).ToArray();
        var accounts = root.GetProperty("accounts").EnumerateArray().Select(e => new SnapshotAccountLine(
            new AssetId(Guid.Parse(e.GetProperty("assetId").GetString()!)), Codec.ParseAmount(e.GetProperty("amount").GetString()!),
            e.GetProperty("currency").GetString() is { } currency ? Currency.Parse(currency) : null)).ToArray();
        var lines = root.GetProperty("lines").EnumerateArray().Select(e => new SnapshotDebtLine(Guid.Parse(e.GetProperty("id").GetString()!),
            Codec.ParseEnum<DebtSide>(e.GetProperty("side").GetString()!), Codec.ParseEnum<DebtSource>(e.GetProperty("source").GetString()!),
            e.GetProperty("sourceId").GetString() is { } source ? Guid.Parse(source) : null, e.GetProperty("name").GetString(),
            new Money(Codec.ParseAmount(e.GetProperty("amount").GetString()!), Currency.Parse(e.GetProperty("currency").GetString()!)),
            e.GetProperty("corrected").GetBoolean())).ToArray();
        return new Snapshot(new SnapshotId(Guid.Parse(root.GetProperty("id").GetString()!)), Codec.ParseDate(root.GetProperty("date").GetString()!),
            new RateTable(rates, byHand), accounts, lines);
    }

    /// <summary>The dates of the snapshots that count the account, oldest first.</summary>
    public IReadOnlyList<DateOnly> CountDates(AssetId id)
    {
        var dates = new List<DateOnly>();
        ReadRows("SELECT s.date FROM snapshot_accounts a JOIN snapshots s ON s.id = a.snapshot_id WHERE a.account_id = $id ORDER BY s.date;",
            r => dates.Add(Codec.ParseDate(r.GetString(0))), command => Add(command, "$id", Codec.Id(id.Value)));
        return dates;
    }

    public bool IsCounted(AssetId id) => CountDates(id).Count > 0;

    /// <exception cref="SnapshotRefusedException">The snapshot breaks a rule of <see cref="SnapshotChecks"/>.</exception>
    public void AddSnapshot(Snapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        CheckSnapshot(snapshot);
        Write("SnapshotAdded", SnapshotPayload(snapshot), transaction =>
        {
            using var command = _database.Command("INSERT INTO snapshots (id, date) VALUES ($id, $date);", transaction);
            Add(command, "$id", Codec.Id(snapshot.Id.Value));
            Add(command, "$date", Codec.Date(snapshot.Date));
            command.ExecuteNonQuery();
            InsertSnapshotRows(transaction, snapshot);
        });
    }

    /// <summary>Replaces a snapshot's date, rates, figures and lines.</summary>
    /// <exception cref="KeyNotFoundException">No snapshot has this id.</exception>
    /// <exception cref="SnapshotRefusedException">The snapshot breaks a rule of <see cref="SnapshotChecks"/>.</exception>
    public void UpdateSnapshot(Snapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        EnsureSnapshotExists(snapshot.Id);
        CheckSnapshot(snapshot);
        Write("SnapshotChanged", SnapshotPayload(snapshot), transaction =>
        {
            using (var command = _database.Command("UPDATE snapshots SET date = $date WHERE id = $id;", transaction))
            {
                Add(command, "$id", Codec.Id(snapshot.Id.Value));
                Add(command, "$date", Codec.Date(snapshot.Date));
                command.ExecuteNonQuery();
            }

            foreach (var table in SnapshotTables)
            {
                using var delete = _database.Command($"DELETE FROM {table} WHERE snapshot_id = $id;", transaction);
                Add(delete, "$id", Codec.Id(snapshot.Id.Value));
                delete.ExecuteNonQuery();
            }

            InsertSnapshotRows(transaction, snapshot);
        });
    }

    /// <exception cref="KeyNotFoundException">No snapshot has this id.</exception>
    public void DeleteSnapshot(SnapshotId id)
    {
        EnsureSnapshotExists(id);
        Write("SnapshotDeleted", Payload.Write(w => w.WriteString("id", Codec.Id(id.Value))), transaction =>
        {
            using var command = _database.Command("DELETE FROM snapshots WHERE id = $id;", transaction); // rows cascade
            Add(command, "$id", Codec.Id(id.Value));
            command.ExecuteNonQuery();
        });
    }

    /// <exception cref="AssetRefusedException">A snapshot counting the account falls outside its life (<see cref="AssetProblem.Invalidates"/>).</exception>
    private void CheckCounted(AssetState state)
    {
        foreach (var date in CountDates(state.Asset.Id))
        {
            if (!SnapshotRules.IsEligible(state, date))
            {
                throw new AssetRefusedException(AssetProblem.Invalidates,
                    $"The snapshot of {Codec.Date(date)} counts '{state.Asset.Name}' on a day it would not have been held.");
            }
        }
    }

    private void CheckSnapshot(Snapshot snapshot)
    {
        var others = new List<DateOnly>();
        ReadRows("SELECT date FROM snapshots WHERE id <> $id;", r => others.Add(Codec.ParseDate(r.GetString(0))),
            command => Add(command, "$id", Codec.Id(snapshot.Id.Value)));
        var accounts = LoadAssetStates().ToDictionary(s => s.Asset.Id);
        if (SnapshotChecks.Problem(snapshot, Today, others, accounts) is not { } problem)
        {
            return;
        }

        throw new SnapshotRefusedException(problem, problem switch
        {
            SnapshotProblem.InFuture => "The snapshot is dated in the future.",
            SnapshotProblem.DateTaken => $"There is already a snapshot on {Codec.Date(snapshot.Date)}.",
            SnapshotProblem.UnknownAccount => "The snapshot counts an unknown account.",
            SnapshotProblem.DuplicateAccount => "The snapshot counts an account twice.",
            SnapshotProblem.NotEligible => "The snapshot counts an account that was not held on its date.",
            SnapshotProblem.Negative => "Only a bank balance can be negative.",
            SnapshotProblem.CurrencyMismatch => "Only investments, homes, cars and other valuables have a figure currency.",
            _ => "A rate is missing.",
        });
    }

    private void EnsureSnapshotExists(SnapshotId id)
    {
        using var command = _database.Command("SELECT EXISTS (SELECT 1 FROM snapshots WHERE id = $id);");
        Add(command, "$id", Codec.Id(id.Value));
        if (Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture) == 0)
        {
            throw new KeyNotFoundException($"No snapshot with id {id.Value}.");
        }
    }

    private void InsertSnapshotRows(SqliteTransaction transaction, Snapshot snapshot)
    {
        var id = Codec.Id(snapshot.Id.Value);
        foreach (var (unit, rate) in snapshot.Rates.UsdPerUnit)
        {
            using var command = _database.Command(
                "INSERT INTO snapshot_rates (snapshot_id, unit, usd_per_unit, by_hand) VALUES ($snapshot, $unit, $rate, $byHand);", transaction);
            Add(command, "$snapshot", id);
            Add(command, "$unit", unit.Code);
            Add(command, "$rate", Codec.Amount(rate));
            Add(command, "$byHand", snapshot.Rates.IsByHand(unit) ? 1 : 0);
            command.ExecuteNonQuery();
        }

        for (var i = 0; i < snapshot.Accounts.Count; i++)
        {
            var line = snapshot.Accounts[i];
            using var command = _database.Command(
                "INSERT INTO snapshot_accounts (snapshot_id, account_id, amount, currency, seq) VALUES ($snapshot, $account, $amount, $currency, $seq);",
                transaction);
            Add(command, "$snapshot", id);
            Add(command, "$account", Codec.Id(line.Account.Value));
            Add(command, "$amount", Codec.Amount(line.Amount));
            Add(command, "$currency", line.Currency?.Code);
            Add(command, "$seq", i + 1);
            command.ExecuteNonQuery();
        }

        for (var i = 0; i < snapshot.Lines.Count; i++)
        {
            var line = snapshot.Lines[i];
            using var command = _database.Command(
                """
                INSERT INTO snapshot_lines (id, snapshot_id, side, source_kind, source_id, name, currency, amount, corrected, seq)
                VALUES ($id, $snapshot, $side, $source, $sourceId, $name, $currency, $amount, $corrected, $seq);
                """, transaction);
            Add(command, "$id", Codec.Id(line.Id));
            Add(command, "$snapshot", id);
            Add(command, "$side", line.Side.ToString());
            Add(command, "$source", line.Source.ToString());
            Add(command, "$sourceId", line.SourceId is { } source ? Codec.Id(source) : null);
            Add(command, "$name", line.Name);
            Add(command, "$currency", line.Amount.Currency.Code);
            Add(command, "$amount", Codec.Amount(line.Amount.Amount));
            Add(command, "$corrected", line.Corrected ? 1 : 0);
            Add(command, "$seq", i + 1);
            command.ExecuteNonQuery();
        }
    }

    private static string SnapshotPayload(Snapshot snapshot) => Payload.Write(w =>
    {
        w.WriteString("id", Codec.Id(snapshot.Id.Value));
        w.WriteString("date", Codec.Date(snapshot.Date));
        w.WriteStartObject("rates");
        foreach (var (unit, rate) in snapshot.Rates.UsdPerUnit.OrderBy(p => p.Key.Code, StringComparer.Ordinal))
        {
            w.WriteString(unit.Code, Codec.Amount(rate));
        }

        w.WriteEndObject();
        w.WriteStartArray("ratesByHand");
        foreach (var unit in snapshot.Rates.ByHand.OrderBy(u => u.Code, StringComparer.Ordinal))
        {
            w.WriteStringValue(unit.Code);
        }

        w.WriteEndArray();
        w.WriteStartArray("accounts");
        foreach (var line in snapshot.Accounts)
        {
            w.WriteStartObject();
            w.WriteString("assetId", Codec.Id(line.Account.Value));
            w.WriteString("amount", Codec.Amount(line.Amount));
            w.WriteString("currency", line.Currency?.Code);
            w.WriteEndObject();
        }

        w.WriteEndArray();
        w.WriteStartArray("lines");
        foreach (var line in snapshot.Lines)
        {
            WriteDebtLine(w, line);
        }

        w.WriteEndArray();
    });

    private static void WriteDebtLine(Utf8JsonWriter w, SnapshotDebtLine line)
    {
        w.WriteStartObject();
        w.WriteString("id", Codec.Id(line.Id));
        w.WriteString("side", line.Side.ToString());
        w.WriteString("source", line.Source.ToString());
        w.WriteString("sourceId", line.SourceId is { } source ? Codec.Id(source) : null);
        w.WriteString("name", line.Name);
        w.WriteString("amount", Codec.Amount(line.Amount.Amount));
        w.WriteString("currency", line.Amount.Currency.Code);
        w.WriteBoolean("corrected", line.Corrected);
        w.WriteEndObject();
    }

    private static List<T> RowsOf<T>(Dictionary<Guid, List<T>> rows, Guid id)
    {
        if (!rows.TryGetValue(id, out var list))
        {
            list = [];
            rows[id] = list;
        }

        return list;
    }

    private void ReadRows(string sql, Action<SqliteDataReader> read, Action<SqliteCommand>? bind = null)
    {
        using var command = _database.Command(sql);
        bind?.Invoke(command);
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            read(reader);
        }
    }
}
