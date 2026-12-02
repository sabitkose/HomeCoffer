using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Tracking;
using Microsoft.Data.Sqlite;

namespace HomeCoffer.Data;

public sealed partial class BudgetStore
{
    /// <summary>The realized cells whose month falls in the budget year.</summary>
    public IReadOnlyList<CellRecord> LoadRecords(BudgetYear year) =>
        ReadRecords("c.month BETWEEN $first AND $last", command =>
        {
            Add(command, "$first", Codec.Month(year.First));
            Add(command, "$last", Codec.Month(year.Last));
        });

    public CellRecord? RecordOf(ItemId item, BudgetMonth month) =>
        ReadRecords("c.item_id = $item AND c.month = $month", command =>
        {
            Add(command, "$item", Codec.Id(item.Value));
            Add(command, "$month", Codec.Month(month));
        }).SingleOrDefault();

    /// <summary>
    /// Adds an actual payment or receipt to a cell. The first one realizes the cell and freezes the plan valid
    /// now; later ones join it in order.
    /// </summary>
    /// <exception cref="ArgumentException">The amount is not in the item's currency.</exception>
    /// <exception cref="KeyNotFoundException">No item has this id.</exception>
    public void AddEntry(ItemId itemId, BudgetMonth month, Money amount, DateOnly date)
    {
        var item = LoadItem(itemId);
        var entry = new SubEntry(amount, date);
        var existing = RecordOf(itemId, month);
        var realizes = existing is null;
        // Let the domain validate the entry (currency) and decide the frozen plan before anything is written.
        var frozen = existing is null
            ? CellRecord.WithSubEntry(item, month, entry, Calendar).PlannedAtRealization
            : AddForValidation(existing, entry);
        var planned = frozen is { } plan ? Codec.Amount(plan.Amount) : null;
        var entryId = Codec.Id(Guid.NewGuid());
        var payload = Payload.Write(w =>
        {
            w.WriteString("entryId", entryId);
            w.WriteString("itemId", Codec.Id(itemId.Value));
            w.WriteString("month", Codec.Month(month));
            w.WriteString("amount", Codec.Amount(amount.Amount));
            w.WriteString("currency", amount.Currency.Code);
            w.WriteString("date", Codec.Date(date));
            w.WriteBoolean("realizes", realizes);
            if (realizes)
            {
                w.WriteString("plannedAtRealization", planned);
            }
        });

        Write("SubEntryAdded", payload, transaction =>
        {
            if (realizes)
            {
                using var record = _database.Command(
                    "INSERT INTO cell_records (item_id, month, planned_at_realization) VALUES ($item, $month, $planned);",
                    transaction);
                Add(record, "$item", Codec.Id(itemId.Value));
                Add(record, "$month", Codec.Month(month));
                Add(record, "$planned", planned);
                record.ExecuteNonQuery();
            }

            using var insert = _database.Command(
                """
                INSERT INTO sub_entries (id, item_id, month, amount, date, seq)
                VALUES ($id, $item, $month, $amount, $date,
                        (SELECT COALESCE(MAX(seq), 0) + 1 FROM sub_entries WHERE item_id = $item AND month = $month));
                """, transaction);
            Add(insert, "$id", entryId);
            Add(insert, "$item", Codec.Id(itemId.Value));
            Add(insert, "$month", Codec.Month(month));
            Add(insert, "$amount", Codec.Amount(amount.Amount));
            Add(insert, "$date", Codec.Date(date));
            insert.ExecuteNonQuery();
        });
    }

    /// <summary>Undoes a realization: the record and all its entries go. Does nothing if the cell is not realized.</summary>
    public void UndoRealization(ItemId itemId, BudgetMonth month)
    {
        if (RecordOf(itemId, month) is null)
        {
            return;
        }

        var payload = Payload.Write(w =>
        {
            w.WriteString("itemId", Codec.Id(itemId.Value));
            w.WriteString("month", Codec.Month(month));
        });
        Write("RealizationUndone", payload, transaction =>
        {
            using var command = _database.Command("DELETE FROM cell_records WHERE item_id = $item AND month = $month;", transaction);
            Add(command, "$item", Codec.Id(itemId.Value));
            Add(command, "$month", Codec.Month(month));
            command.ExecuteNonQuery();
        });
    }

    /// <summary>Validates an entry against a loaded (throw-away) copy of the record; returns no plan.</summary>
    private static Money? AddForValidation(CellRecord loadedCopy, SubEntry entry)
    {
        loadedCopy.AddSubEntry(entry);
        return null;
    }

    private List<CellRecord> ReadRecords(string condition, Action<SqliteCommand> bind)
    {
        using var command = _database.Command(
            $"""
            SELECT c.item_id, c.month, i.currency, c.planned_at_realization, s.amount, s.date
            FROM cell_records c
            JOIN items i ON i.id = c.item_id
            JOIN sub_entries s ON s.item_id = c.item_id AND s.month = c.month
            WHERE {condition}
            ORDER BY c.item_id, c.month, s.seq;
            """);
        bind(command);

        var rows = new List<(string Item, string Month, Currency Currency, string? Plan, SubEntry Entry)>();
        using (var reader = command.ExecuteReader())
        {
            while (reader.Read())
            {
                var currency = Currency.Parse(reader.GetString(2));
                var entry = new SubEntry(new Money(Codec.ParseAmount(reader.GetString(4)), currency), Codec.ParseDate(reader.GetString(5)));
                rows.Add((reader.GetString(0), reader.GetString(1), currency, Text(reader, 3), entry));
            }
        }

        return rows
            .GroupBy(r => (r.Item, r.Month))
            .Select(cell =>
            {
                var first = cell.First();
                return CellRecord.Restore(
                    new ItemId(Guid.Parse(first.Item)),
                    first.Currency,
                    Codec.ParseMonth(first.Month),
                    first.Plan is { } plan ? new Money(Codec.ParseAmount(plan), first.Currency) : null,
                    cell.Select(r => r.Entry));
            })
            .ToList();
    }
}
