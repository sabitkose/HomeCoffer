using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Debts;
using HomeCoffer.Domain.Loans;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Tracking;
using Microsoft.Data.Sqlite;

namespace HomeCoffer.Data;

public sealed partial class BudgetStore
{
    /// <summary>The realized cells whose month falls in the budget year.</summary>
    public IReadOnlyList<CellRecord> LoadRecords(BudgetYear year) => LoadRecords(year.First, year.Last);

    /// <summary>The realized cells from <paramref name="first"/> through <paramref name="last"/>.</summary>
    public IReadOnlyList<CellRecord> LoadRecords(BudgetMonth first, BudgetMonth last) =>
        ReadRecords("c.month BETWEEN $first AND $last", command =>
        {
            Add(command, "$first", Codec.Month(first));
            Add(command, "$last", Codec.Month(last));
        });

    /// <summary>The realized cells of every year (for the search).</summary>
    public IReadOnlyList<CellRecord> LoadAllRecords() => ReadRecords("1 = 1", _ => { });

    public CellRecord? RecordOf(LineId line, BudgetMonth month) =>
        ReadRecords("c.line_id = $line AND c.month = $month", command =>
        {
            Add(command, "$line", Codec.Id(line.Value));
            Add(command, "$month", Codec.Month(month));
        }).SingleOrDefault();

    /// <summary>
    /// Adds an actual payment or receipt to an item, card, personal debt or loan cell. The first one realizes the cell and
    /// freezes the plan valid now (card: statement, else estimate plus carry-over; personal debt: its share of what is
    /// left; loan: the instalments due in the month); later ones join it in order.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// The amount is not in the line's currency, or is not positive on a personal debt line.
    /// </exception>
    /// <exception cref="InvalidOperationException">The amount is more than what is left of the personal debt.</exception>
    /// <exception cref="KeyNotFoundException">No item, card, personal debt or loan has this id.</exception>
    public void AddEntry(LineId line, BudgetMonth month, Money amount, DateOnly date)
    {
        var (item, card, debt, loan) = ResolveLine(line);
        var state = debt is null ? null : CheckDebtPayment(debt, amount);
        var entry = new SubEntry(amount, date);
        var existing = RecordOf(line, month);
        var realizes = existing is null;
        // Let the domain validate the entry (currency) and decide the frozen plan before anything is written.
        var frozen = existing is not null ? AddForValidation(existing, entry)
            : item is not null ? CellRecord.WithSubEntry(item, month, entry, Calendar).PlannedAtRealization
            : card is not null ? CellRecord.Start(line, card.Currency, month,
                CardPlan.PlanOf(card, month, StatementOf(card.Id, month), RecordOf(line, month.Previous()))?.Amount, entry).PlannedAtRealization
            : loan is not null ? CellRecord.Start(line, loan.Currency, month, LoanPlanOf(loan.Id, month), entry).PlannedAtRealization
            : CellRecord.Start(line, debt!.Currency, month, DebtPlan.PlanOf(state!, month, Calendar), entry).PlannedAtRealization;
        var planned = frozen is { } plan ? Codec.Amount(plan.Amount) : null;
        var entryId = Codec.Id(Guid.NewGuid());
        var payload = Payload.Write(w =>
        {
            w.WriteString("entryId", entryId);
            w.WriteString(LineKey(item, card, debt), Codec.Id(line.Value));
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
                    "INSERT INTO cell_records (line_id, month, planned_at_realization) VALUES ($line, $month, $planned);",
                    transaction);
                Add(record, "$line", Codec.Id(line.Value));
                Add(record, "$month", Codec.Month(month));
                Add(record, "$planned", planned);
                record.ExecuteNonQuery();
            }

            using var insert = _database.Command(
                """
                INSERT INTO sub_entries (id, line_id, month, amount, date, seq)
                VALUES ($id, $line, $month, $amount, $date,
                        (SELECT COALESCE(MAX(seq), 0) + 1 FROM sub_entries WHERE line_id = $line AND month = $month));
                """, transaction);
            Add(insert, "$id", entryId);
            Add(insert, "$line", Codec.Id(line.Value));
            Add(insert, "$month", Codec.Month(month));
            Add(insert, "$amount", Codec.Amount(amount.Amount));
            Add(insert, "$date", Codec.Date(date));
            insert.ExecuteNonQuery();
        });
    }

    /// <summary>Undoes the realization of a cell: the record and all its entries go. Does nothing if the cell is not realized.</summary>
    public void UndoRealization(LineId line, BudgetMonth month)
    {
        if (RecordOf(line, month) is null)
        {
            return;
        }

        var (item, card, debt, _) = ResolveLine(line);
        var payload = Payload.Write(w =>
        {
            w.WriteString(LineKey(item, card, debt), Codec.Id(line.Value));
            w.WriteString("month", Codec.Month(month));
        });
        Write("RealizationUndone", payload, transaction =>
        {
            using var command = _database.Command("DELETE FROM cell_records WHERE line_id = $line AND month = $month;", transaction);
            Add(command, "$line", Codec.Id(line.Value));
            Add(command, "$month", Codec.Month(month));
            command.ExecuteNonQuery();
        });
    }

    /// <summary>The item, card, personal debt or loan a line id belongs to.</summary>
    /// <exception cref="KeyNotFoundException">None has this id.</exception>
    private (Item? Item, Card? Card, PersonalDebt? Debt, Loan? Loan) ResolveLine(LineId line) =>
        FindItem(line.Value) is { } item ? (item, null, null, null)
        : FindCard(line.Value) is { } card ? (null, card, null, null)
        : FindDebt(line.Value) is { } debt ? (null, null, debt, null)
        : FindLoan(line.Value) is { } loan ? (null, null, null, loan)
        : throw new KeyNotFoundException($"No item, card, personal debt or loan with id {line.Value}.");

    /// <summary>Change-log payload key of the line: "itemId", "cardId", "debtId" or "loanId".</summary>
    private static string LineKey(Item? item, Card? card, PersonalDebt? debt) =>
        item is not null ? "itemId" : card is not null ? "cardId" : debt is not null ? "debtId" : "loanId";

    /// <summary>Validates an entry against a loaded (throw-away) copy of the record; returns no plan.</summary>
    private static Money? AddForValidation(CellRecord loadedCopy, SubEntry entry)
    {
        loadedCopy.AddSubEntry(entry);
        return null;
    }

    /// <summary>A personal debt payment is positive, in its currency and not above what is left.</summary>
    private DebtState CheckDebtPayment(PersonalDebt debt, Money amount)
    {
        if (amount.Currency != debt.Currency || amount.Amount <= 0)
        {
            throw new ArgumentException($"A payment on '{debt.Counterparty}' must be a positive amount in {debt.Currency}.", nameof(amount));
        }

        var state = LoadDebtState(debt.Id);
        if (amount > state.Left)
        {
            throw new InvalidOperationException($"Only {state.Left} is left of '{debt.Counterparty}'; more cannot be entered.");
        }

        return state;
    }

    private List<CellRecord> ReadRecords(string condition, Action<SqliteCommand> bind)
    {
        using var command = _database.Command(
            $"""
            SELECT c.line_id, c.month, l.currency, c.planned_at_realization, s.amount, s.date
            FROM cell_records c
            JOIN (SELECT id, currency FROM items UNION ALL SELECT id, currency FROM cards
                  UNION ALL SELECT id, currency FROM personal_debts UNION ALL SELECT id, currency FROM loans) l ON l.id = c.line_id
            JOIN sub_entries s ON s.line_id = c.line_id AND s.month = c.month
            WHERE {condition}
            ORDER BY c.line_id, c.month, s.seq;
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
                    new LineId(Guid.Parse(first.Item)),
                    first.Currency,
                    Codec.ParseMonth(first.Month),
                    first.Plan is { } plan ? new Money(Codec.ParseAmount(plan), first.Currency) : null,
                    cell.Select(r => r.Entry));
            })
            .ToList();
    }
}
