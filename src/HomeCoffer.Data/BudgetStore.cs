using System.Globalization;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Tracking;
using Microsoft.Data.Sqlite;

namespace HomeCoffer.Data;

/// <summary>
/// Reads and writes the family budget in the local database. Every write runs in one transaction that appends
/// one change-log row (for future sync) and changes the current-state tables, or does neither.
/// </summary>
public sealed partial class BudgetStore
{
    private const string ItemColumns =
        "id, name, kind, currency, planned_amount, group_id, frequency, start_month, start_date, due_day, due_date, end_kind, end_date, end_count";

    private readonly BudgetDatabase _database;
    private readonly TimeProvider _time;

    public BudgetStore(BudgetDatabase database, TimeProvider time)
    {
        _database = database ?? throw new ArgumentNullException(nameof(database));
        _time = time ?? throw new ArgumentNullException(nameof(time));
        Calendar = new PeriodCalendar(LoadPeriodSettings());
    }

    /// <summary>The budget period calendar of the stored settings.</summary>
    public PeriodCalendar Calendar { get; private set; }

    /// <summary>True while no item has been stored (a new installation).</summary>
    public bool IsEmpty => Convert.ToInt64(_database.Scalar("SELECT COUNT(*) FROM items;"), CultureInfo.InvariantCulture) == 0;

    public PeriodSettings LoadPeriodSettings()
    {
        using var command = _database.Command("SELECT key, value FROM settings;");
        using var reader = command.ExecuteReader();
        var values = new Dictionary<string, int>(StringComparer.Ordinal);
        while (reader.Read())
        {
            values[reader.GetString(0)] = int.Parse(reader.GetString(1), CultureInfo.InvariantCulture);
        }

        return new PeriodSettings(
            values.GetValueOrDefault("month_start_day", PeriodSettings.Default.MonthStartDay),
            values.GetValueOrDefault("year_start_month", PeriodSettings.Default.YearStartMonth));
    }

    public void SavePeriodSettings(PeriodSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var payload = Payload.Write(w =>
        {
            w.WriteNumber("monthStartDay", settings.MonthStartDay);
            w.WriteNumber("yearStartMonth", settings.YearStartMonth);
        });
        Write("SettingsChanged", payload, transaction =>
        {
            SaveSetting(transaction, "month_start_day", settings.MonthStartDay);
            SaveSetting(transaction, "year_start_month", settings.YearStartMonth);
        });
        Calendar = new PeriodCalendar(settings);
    }

    public void AddGroup(Group group)
    {
        ArgumentNullException.ThrowIfNull(group);
        var parent = group.Parent is { } p ? Codec.Id(p.Value) : null;
        var payload = Payload.Write(w =>
        {
            w.WriteString("id", Codec.Id(group.Id.Value));
            w.WriteString("name", group.Name);
            w.WriteString("kind", group.Kind.ToString());
            w.WriteString("currency", group.Currency.Code);
            w.WriteString("parentId", parent);
        });
        Write("GroupAdded", payload, transaction =>
        {
            using var command = _database.Command(
                """
                INSERT INTO item_groups (id, name, kind, currency, parent_id, sort_order)
                VALUES ($id, $name, $kind, $currency, $parent, (SELECT COALESCE(MAX(sort_order), 0) + 1 FROM item_groups));
                """, transaction);
            Add(command, "$id", Codec.Id(group.Id.Value));
            Add(command, "$name", group.Name);
            Add(command, "$kind", group.Kind.ToString());
            Add(command, "$currency", group.Currency.Code);
            Add(command, "$parent", parent);
            command.ExecuteNonQuery();
        });
    }

    public IReadOnlyList<Group> LoadGroups()
    {
        using var command = _database.Command("SELECT id, name, kind, currency, parent_id FROM item_groups ORDER BY sort_order;");
        using var reader = command.ExecuteReader();
        var groups = new List<Group>();
        while (reader.Read())
        {
            groups.Add(new Group(
                new GroupId(Guid.Parse(reader.GetString(0))),
                reader.GetString(1),
                Codec.ParseEnum<ItemKind>(reader.GetString(2)),
                Currency.Parse(reader.GetString(3)),
                Text(reader, 4) is { } parent ? new GroupId(Guid.Parse(parent)) : null));
        }

        return groups;
    }

    public void AddItem(Item item)
    {
        ArgumentNullException.ThrowIfNull(item);
        var schedule = ScheduleColumns.From(item.Schedule);
        var planned = item.PlannedAmount is { } amount ? Codec.Amount(amount.Amount) : null;
        var group = item.Group is { } g ? Codec.Id(g.Value) : null;
        var payload = Payload.Write(w =>
        {
            w.WriteString("id", Codec.Id(item.Id.Value));
            w.WriteString("name", item.Name);
            w.WriteString("kind", item.Kind.ToString());
            w.WriteString("currency", item.Currency.Code);
            w.WriteString("plannedAmount", planned);
            w.WriteString("groupId", group);
            Payload.WriteSchedule(w, schedule);
        });
        Write("ItemAdded", payload, transaction =>
        {
            using var command = _database.Command(
                $"""
                INSERT INTO items ({ItemColumns}, sort_order)
                VALUES ($id, $name, $kind, $currency, $planned, $group, $frequency, $startMonth, $startDate, $dueDay,
                        $dueDate, $endKind, $endDate, $endCount, (SELECT COALESCE(MAX(sort_order), 0) + 1 FROM items));
                """, transaction);
            Add(command, "$id", Codec.Id(item.Id.Value));
            Add(command, "$name", item.Name);
            Add(command, "$kind", item.Kind.ToString());
            Add(command, "$currency", item.Currency.Code);
            Add(command, "$planned", planned);
            Add(command, "$group", group);
            Add(command, "$frequency", schedule.Frequency);
            Add(command, "$startMonth", schedule.StartMonth);
            Add(command, "$startDate", schedule.StartDate);
            Add(command, "$dueDay", schedule.DueDay);
            Add(command, "$dueDate", schedule.DueDate);
            Add(command, "$endKind", schedule.EndKind);
            Add(command, "$endDate", schedule.EndDate);
            Add(command, "$endCount", schedule.EndCount);
            command.ExecuteNonQuery();
        });
    }

    public IReadOnlyList<Item> LoadItems()
    {
        using var command = _database.Command($"SELECT {ItemColumns} FROM items ORDER BY sort_order;");
        return ReadItems(command);
    }

    /// <exception cref="KeyNotFoundException">No item has this id.</exception>
    public Item LoadItem(ItemId id)
    {
        using var command = _database.Command($"SELECT {ItemColumns} FROM items WHERE id = $id;");
        Add(command, "$id", Codec.Id(id.Value));
        return ReadItems(command).SingleOrDefault() ?? throw new KeyNotFoundException($"No item with id {id.Value}.");
    }

    private static List<Item> ReadItems(SqliteCommand command)
    {
        using var reader = command.ExecuteReader();
        var items = new List<Item>();
        while (reader.Read())
        {
            var currency = Currency.Parse(reader.GetString(3));
            var schedule = new ScheduleColumns(reader.GetString(6), Text(reader, 7), Text(reader, 8), Int(reader, 9),
                Text(reader, 10), reader.GetString(11), Text(reader, 12), Int(reader, 13)).ToSchedule();
            items.Add(new Item(
                new ItemId(Guid.Parse(reader.GetString(0))),
                reader.GetString(1),
                Codec.ParseEnum<ItemKind>(reader.GetString(2)),
                currency,
                Text(reader, 4) is { } planned ? new Money(Codec.ParseAmount(planned), currency) : null,
                schedule)
            {
                Group = Text(reader, 5) is { } group ? new GroupId(Guid.Parse(group)) : null,
            });
        }

        return items;
    }

    private void SaveSetting(SqliteTransaction transaction, string key, int value)
    {
        using var command = _database.Command(
            "INSERT INTO settings (key, value) VALUES ($key, $value) ON CONFLICT (key) DO UPDATE SET value = excluded.value;",
            transaction);
        Add(command, "$key", key);
        Add(command, "$value", value.ToString(CultureInfo.InvariantCulture));
        command.ExecuteNonQuery();
    }

    /// <summary>
    /// Runs one write: appends the change-log row first, then applies the state change, in one transaction.
    /// Any exception rolls both back.
    /// </summary>
    private void Write(string kind, string payload, Action<SqliteTransaction> apply)
    {
        using var transaction = _database.Connection.BeginTransaction();
        using (var log = _database.Command(
            """
            INSERT INTO change_log (id, device_id, seq, at_utc, kind, payload)
            VALUES ($id, $device, (SELECT COALESCE(MAX(seq), 0) + 1 FROM change_log WHERE device_id = $device), $at, $kind, $payload);
            """,
            transaction))
        {
            Add(log, "$id", Codec.Id(Guid.NewGuid()));
            Add(log, "$device", Codec.Id(_database.DeviceId));
            Add(log, "$at", Codec.Timestamp(_time.GetUtcNow()));
            Add(log, "$kind", kind);
            Add(log, "$payload", payload);
            log.ExecuteNonQuery();
        }

        apply(transaction);
        transaction.Commit();
    }

    private static void Add(SqliteCommand command, string name, object? value) =>
        command.Parameters.AddWithValue(name, value ?? DBNull.Value);

    private static string? Text(SqliteDataReader reader, int column) => reader.IsDBNull(column) ? null : reader.GetString(column);

    private static int? Int(SqliteDataReader reader, int column) => reader.IsDBNull(column) ? null : reader.GetInt32(column);
}
