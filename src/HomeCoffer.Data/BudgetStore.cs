using System.Globalization;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Snapshots;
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

    /// <summary>True while no group, item, card, personal debt, loan, asset account or snapshot has been stored (a new installation).</summary>
    public bool IsEmpty => Convert.ToInt64(
        _database.Scalar("SELECT (SELECT COUNT(*) FROM item_groups) + (SELECT COUNT(*) FROM items) + (SELECT COUNT(*) FROM cards) + (SELECT COUNT(*) FROM personal_debts) + (SELECT COUNT(*) FROM loans) + (SELECT COUNT(*) FROM asset_accounts) + (SELECT COUNT(*) FROM snapshots);"),
        CultureInfo.InvariantCulture) == 0;

    /// <summary>Reads again what the store keeps in memory; call after another writer (sync) changed the database.</summary>
    public void Reload() => Calendar = new PeriodCalendar(LoadPeriodSettings());

    public PeriodSettings LoadPeriodSettings()
    {
        using var command = _database.Command("SELECT key, value FROM settings WHERE key IN ('month_start_day', 'year_start_month');");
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

    /// <summary>The household's main currency; null until saved with <see cref="SaveUnitSettings"/>.</summary>
    public Currency? MainCurrency => ReadSetting("main_currency") is { } code ? Currency.Parse(code) : null;

    /// <summary>The units net worth is shown in, in order; null until saved with <see cref="SaveUnitSettings"/>.</summary>
    public IReadOnlyList<ValuationUnit>? ValuationUnits =>
        ReadSetting("valuation_units") is { } text ? text.Split(',').Select(ValuationUnit.Parse).ToArray() : null;

    /// <summary>The weight unit metal valuation units are shown in; null until saved with <see cref="SaveUnitSettings"/>.</summary>
    public WeightUnit? MetalWeightUnit => ReadSetting("metal_weight_unit") is { } unit ? Codec.ParseEnum<WeightUnit>(unit) : null;

    /// <summary>How rates are shown and typed; null until saved with <see cref="SaveUnitSettings"/>.</summary>
    public RateDirection? RateDirection => ReadSetting("rate_direction") is { } direction ? Codec.ParseEnum<RateDirection>(direction) : null;

    /// <summary>
    /// Saves the main currency, the valuation units and (when given) the metal weight unit and rate direction for the whole household, in one change.
    /// </summary>
    /// <exception cref="ArgumentException">The units leave out the main currency or repeat a unit.</exception>
    public void SaveUnitSettings(Currency main, IReadOnlyList<ValuationUnit> units, WeightUnit? weight = null, RateDirection? direction = null)
    {
        ArgumentNullException.ThrowIfNull(units);
        if (!units.Contains(ValuationUnit.Of(main)) || units.Distinct().Count() != units.Count)
        {
            throw new ArgumentException("The valuation units include the main currency, and no unit twice.", nameof(units));
        }

        var codes = string.Join(',', units.Select(u => u.Code));
        var payload = Payload.Write(w =>
        {
            w.WriteString("mainCurrency", main.Code);
            w.WriteString("valuationUnits", codes);
            if (weight is { } unit)
            {
                w.WriteString("metalWeightUnit", unit.ToString());
            }

            if (direction is { } rateDirection)
            {
                w.WriteString("rateDirection", rateDirection.ToString());
            }
        });
        Write("SettingsChanged", payload, transaction =>
        {
            SaveSetting(transaction, "main_currency", main.Code);
            SaveSetting(transaction, "valuation_units", codes);
            if (weight is { } unit)
            {
                SaveSetting(transaction, "metal_weight_unit", unit.ToString());
            }

            if (direction is { } rateDirection)
            {
                SaveSetting(transaction, "rate_direction", rateDirection.ToString());
            }
        });
    }

    /// <summary>The household's country (ISO 3166 two-letter code), saved by the setup wizard; null before setup.</summary>
    public string? Country => ReadSetting("country");

    /// <summary>A new installation that has not been through the setup wizard: empty and without a country.</summary>
    public bool NeedsSetup => IsEmpty && Country is null;

    /// <exception cref="ArgumentException">The code is not two ASCII letters.</exception>
    public void SaveCountry(string country)
    {
        ArgumentNullException.ThrowIfNull(country);
        if (country.Length != 2 || !country.All(char.IsAsciiLetter))
        {
            throw new ArgumentException("A country is a two-letter ISO 3166 code.", nameof(country));
        }

        var code = country.ToUpperInvariant();
        var payload = Payload.Write(w => w.WriteString("country", code));
        Write("SettingsChanged", payload, transaction => SaveSetting(transaction, "country", code));
    }

    /// <exception cref="InvalidOperationException">
    /// The parent is unknown or of another kind or currency, or a sibling already has this name.
    /// </exception>
    public void AddGroup(Group group)
    {
        ArgumentNullException.ThrowIfNull(group);
        var existing = LoadGroups();
        if (group.Parent is { } parentId)
        {
            var parent = existing.SingleOrDefault(g => g.Id == parentId)
                ?? throw new InvalidOperationException($"Group '{group.Name}' has an unknown parent.");
            if (parent.Kind != group.Kind || parent.Currency != group.Currency)
            {
                throw new InvalidOperationException(
                    $"Group '{group.Name}' ({group.Kind}, {group.Currency}) cannot be under '{parent.Name}' ({parent.Kind}, {parent.Currency}).");
            }
        }

        if (ItemRules.IsGroupNameTaken(group.Name, group.Kind, group.Parent, existing))
        {
            throw new InvalidOperationException($"A group named '{group.Name}' already exists there.");
        }

        var parentText = group.Parent is { } p ? Codec.Id(p.Value) : null;
        var payload = GroupPayload(group);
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
            Add(command, "$parent", parentText);
            command.ExecuteNonQuery();
        });
    }

    /// <exception cref="InvalidOperationException">The group is unknown, or the name is empty or taken on its level.</exception>
    public void RenameGroup(GroupId id, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var groups = LoadGroups();
        var group = groups.Single(g => g.Id == id);
        var renamed = group with { Name = name.Trim() };
        if (renamed == group)
        {
            return;
        }

        if (ItemRules.IsGroupNameTaken(renamed.Name, group.Kind, group.Parent, groups.Where(g => g.Id != id)))
        {
            throw new InvalidOperationException($"A group named '{renamed.Name}' already exists there.");
        }

        WriteAndApply("GroupChanged", GroupPayload(renamed));
    }

    /// <summary>Deletes a group; its items and groups move up to its parent (or to the top of their section).</summary>
    /// <exception cref="InvalidOperationException">The group is unknown.</exception>
    public void DeleteGroup(GroupId id)
    {
        var group = LoadGroups().Single(g => g.Id == id);
        WriteAndApply("GroupDeleted", Payload.Write(w =>
        {
            w.WriteString("id", Codec.Id(id.Value));
            w.WriteString("parentId", group.Parent is { } parent ? Codec.Id(parent.Value) : null);
        }));
    }

    // The state change is the same one sync replays, so there is one copy of it.
    private void WriteAndApply(string kind, string payload) =>
        Write(kind, payload, transaction => ChangeApplier.Apply(_database, transaction, kind, payload));

    private static string GroupPayload(Group group) => Payload.Write(w =>
    {
        w.WriteString("id", Codec.Id(group.Id.Value));
        w.WriteString("name", group.Name);
        w.WriteString("kind", group.Kind.ToString());
        w.WriteString("currency", group.Currency.Code);
        w.WriteString("parentId", group.Parent is { } parent ? Codec.Id(parent.Value) : null);
    });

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

    /// <exception cref="InvalidOperationException">The item's group is unknown or of another kind or currency.</exception>
    public void AddItem(Item item)
    {
        ArgumentNullException.ThrowIfNull(item);
        EnsureGroupFits(item);
        Write("ItemAdded", ItemPayload(item), transaction =>
        {
            using var command = _database.Command(
                $"""
                INSERT INTO items ({ItemColumns}, sort_order)
                VALUES ($id, $name, $kind, $currency, $planned, $group, $frequency, $startMonth, $startDate, $dueDay,
                        $dueDate, $endKind, $endDate, $endCount, (SELECT COALESCE(MAX(sort_order), 0) + 1 FROM items));
                """, transaction);
            BindItem(command, item);
            command.ExecuteNonQuery();
        });
    }

    /// <summary>
    /// Replaces an item's fields. Realized cells keep their frozen plan. An item moved to another group goes last.
    /// </summary>
    /// <exception cref="KeyNotFoundException">No item has this id.</exception>
    /// <exception cref="InvalidOperationException">
    /// Kind or currency changed after a cell was realized, or the group is unknown or of another kind or currency.
    /// </exception>
    public void UpdateItem(Item item)
    {
        ArgumentNullException.ThrowIfNull(item);
        var current = LoadItem(item.Id);
        if (item == current)
        {
            return; // nothing changed: keep the change log free of no-op entries
        }

        if (ItemRules.KindAndCurrencyLocked(HasRealizedCells(item.Id))
            && (item.Kind != current.Kind || item.Currency != current.Currency))
        {
            throw new InvalidOperationException($"Item '{current.Name}' has realized cells; its kind and currency cannot change.");
        }

        EnsureGroupFits(item);
        var moveLast = item.Group != current.Group ? ", sort_order = (SELECT COALESCE(MAX(sort_order), 0) + 1 FROM items)" : "";
        Write("ItemChanged", ItemPayload(item), transaction =>
        {
            using var command = _database.Command(
                $"""
                UPDATE items
                SET name = $name, kind = $kind, currency = $currency, planned_amount = $planned, group_id = $group,
                    frequency = $frequency, start_month = $startMonth, start_date = $startDate, due_day = $dueDay,
                    due_date = $dueDate, end_kind = $endKind, end_date = $endDate, end_count = $endCount{moveLast}
                WHERE id = $id;
                """, transaction);
            BindItem(command, item);
            command.ExecuteNonQuery();
        });
    }

    /// <summary>Deletes an item that was never realized. Its planned cells come from its schedule, so they go with it.</summary>
    /// <exception cref="KeyNotFoundException">No item has this id.</exception>
    /// <exception cref="InvalidOperationException">The item has realized cells; end it instead.</exception>
    public void DeleteItem(ItemId id)
    {
        var item = LoadItem(id);
        if (!ItemRules.CanDelete(HasRealizedCells(id)))
        {
            throw new InvalidOperationException($"Item '{item.Name}' has realized cells; it can only be ended.");
        }

        var payload = Payload.Write(w => w.WriteString("id", Codec.Id(id.Value)));
        Write("ItemDeleted", payload, transaction =>
        {
            using var command = _database.Command("DELETE FROM items WHERE id = $id;", transaction);
            Add(command, "$id", Codec.Id(id.Value));
            command.ExecuteNonQuery();
        });
    }

    /// <summary>True when at least one cell of the item or card is realized.</summary>
    public bool HasRealizedCells(LineId id)
    {
        using var command = _database.Command("SELECT EXISTS (SELECT 1 FROM cell_records WHERE line_id = $id);");
        Add(command, "$id", Codec.Id(id.Value));
        return Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture) == 1;
    }

    private void EnsureGroupFits(Item item)
    {
        if (item.Group is not { } groupId)
        {
            return;
        }

        var group = LoadGroups().SingleOrDefault(g => g.Id == groupId)
            ?? throw new InvalidOperationException($"Item '{item.Name}' is in an unknown group.");
        if (!ItemRules.Fits(item.Kind, item.Currency, group))
        {
            throw new InvalidOperationException(
                $"Item '{item.Name}' ({item.Kind}, {item.Currency}) cannot be in group '{group.Name}' ({group.Kind}, {group.Currency}).");
        }
    }

    private static string? PlannedText(Item item) => item.PlannedAmount is { } amount ? Codec.Amount(amount.Amount) : null;

    private static string? GroupText(Item item) => item.Group is { } group ? Codec.Id(group.Value) : null;

    /// <summary>The whole item as a change-log payload (ItemAdded and ItemChanged share this shape).</summary>
    private static string ItemPayload(Item item)
    {
        var schedule = ScheduleColumns.From(item.Schedule);
        return Payload.Write(w =>
        {
            w.WriteString("id", Codec.Id(item.Id.Value));
            w.WriteString("name", item.Name);
            w.WriteString("kind", item.Kind.ToString());
            w.WriteString("currency", item.Currency.Code);
            w.WriteString("plannedAmount", PlannedText(item));
            w.WriteString("groupId", GroupText(item));
            Payload.WriteSchedule(w, schedule);
        });
    }

    /// <summary>Binds every item column parameter ($id … $endCount) used by the insert and the update.</summary>
    private static void BindItem(SqliteCommand command, Item item)
    {
        var schedule = ScheduleColumns.From(item.Schedule);
        Add(command, "$id", Codec.Id(item.Id.Value));
        Add(command, "$name", item.Name);
        Add(command, "$kind", item.Kind.ToString());
        Add(command, "$currency", item.Currency.Code);
        Add(command, "$planned", PlannedText(item));
        Add(command, "$group", GroupText(item));
        Add(command, "$frequency", schedule.Frequency);
        Add(command, "$startMonth", schedule.StartMonth);
        Add(command, "$startDate", schedule.StartDate);
        Add(command, "$dueDay", schedule.DueDay);
        Add(command, "$dueDate", schedule.DueDate);
        Add(command, "$endKind", schedule.EndKind);
        Add(command, "$endDate", schedule.EndDate);
        Add(command, "$endCount", schedule.EndCount);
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

    private Item? FindItem(Guid id)
    {
        using var command = _database.Command($"SELECT {ItemColumns} FROM items WHERE id = $id;");
        Add(command, "$id", Codec.Id(id));
        return ReadItems(command).SingleOrDefault();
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

    private void SaveSetting(SqliteTransaction transaction, string key, int value) =>
        SaveSetting(transaction, key, value.ToString(CultureInfo.InvariantCulture));

    private void SaveSetting(SqliteTransaction transaction, string key, string value)
    {
        using var command = _database.Command(
            "INSERT INTO settings (key, value) VALUES ($key, $value) ON CONFLICT (key) DO UPDATE SET value = excluded.value;",
            transaction);
        Add(command, "$key", key);
        Add(command, "$value", value);
        command.ExecuteNonQuery();
    }

    private string? ReadSetting(string key)
    {
        using var command = _database.Command("SELECT value FROM settings WHERE key = $key;");
        Add(command, "$key", key);
        return command.ExecuteScalar() as string;
    }

    /// <summary>
    /// Runs one write: appends the change-log row first, then applies the state change, in one transaction.
    /// Any exception rolls both back.
    /// </summary>
    private void Write(string kind, string payload, Action<SqliteTransaction> apply)
    {
        using var transaction = _database.Connection.BeginTransaction();
        Write(transaction, kind, payload, apply);
        transaction.Commit();
    }

    private void Write(SqliteTransaction transaction, string kind, string payload, Action<SqliteTransaction> apply)
    {
        var id = Codec.Id(Guid.NewGuid());
        using (var log = _database.Command(
            """
            INSERT INTO change_log (id, device_id, seq, at_utc, kind, payload, seen)
            VALUES ($id, $device, (SELECT COALESCE(MAX(seq), 0) + 1 FROM change_log WHERE device_id = $device), $at, $kind, $payload,
                    (SELECT json_group_object(device_id, seq) FROM (
                        SELECT device_id, applied_seq AS seq FROM sync_positions
                        UNION ALL
                        SELECT $device, COALESCE(MAX(seq), 0) FROM change_log WHERE device_id = $device)));
            """,
            transaction))
        {
            Add(log, "$id", id);
            Add(log, "$device", Codec.Id(_database.DeviceId));
            Add(log, "$at", Codec.Timestamp(_time.GetUtcNow()));
            Add(log, "$kind", kind);
            Add(log, "$payload", payload);
            log.ExecuteNonQuery();
        }

        if (ChangeEntity.Of(kind, payload) is { } entity)
        {
            _database.RecordEntityVersion(entity, id, transaction);
        }

        apply(transaction);
    }

    private static void Add(SqliteCommand command, string name, object? value) =>
        command.Parameters.AddWithValue(name, value ?? DBNull.Value);

    private static string? Text(SqliteDataReader reader, int column) => reader.IsDBNull(column) ? null : reader.GetString(column);

    private static int? Int(SqliteDataReader reader, int column) => reader.IsDBNull(column) ? null : reader.GetInt32(column);
}
