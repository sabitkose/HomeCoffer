using System.Globalization;
using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Debts;
using HomeCoffer.Domain.Monetary;
using Microsoft.Data.Sqlite;

namespace HomeCoffer.Data;

public sealed partial class BudgetStore
{
    private const string DebtColumns =
        "id, direction, counterparty, currency, total, start_remaining, monthly_amount, payment_day, due_date, interest_rate, interest_period, note, start_month";

    private const string IncreaseQuery =
        "SELECT i.id, i.debt_id, i.date, i.amount, d.currency FROM debt_increases i JOIN personal_debts d ON d.id = i.debt_id";

    /// <summary>Every personal debt and receivable, open and closed, in the order added.</summary>
    public IReadOnlyList<PersonalDebt> LoadDebts()
    {
        using var command = _database.Command($"SELECT {DebtColumns} FROM personal_debts ORDER BY sort_order;");
        return ReadDebts(command);
    }

    /// <exception cref="KeyNotFoundException">No personal debt has this id.</exception>
    public PersonalDebt LoadDebt(PersonalDebtId id) =>
        FindDebt(id.Value) ?? throw new KeyNotFoundException($"No personal debt with id {id.Value}.");

    /// <summary>The increases of one record, by date.</summary>
    public IReadOnlyList<DebtIncrease> LoadIncreases(PersonalDebtId id)
    {
        using var command = _database.Command($"{IncreaseQuery} WHERE i.debt_id = $debt ORDER BY i.date, i.rowid;");
        Add(command, "$debt", Codec.Id(id.Value));
        return ReadIncreases(command);
    }

    /// <summary>One record with its increases and all its payments.</summary>
    /// <exception cref="KeyNotFoundException">No personal debt has this id.</exception>
    public DebtState LoadDebtState(PersonalDebtId id)
    {
        var debt = LoadDebt(id);
        var records = ReadRecords("c.line_id = $line", command => Add(command, "$line", Codec.Id(id.Value)));
        return DebtState.Of(debt, LoadIncreases(id), records);
    }

    /// <summary>Every record with its increases and all its payments, in the order added.</summary>
    public IReadOnlyList<DebtState> LoadDebtStates()
    {
        var debts = LoadDebts();
        if (debts.Count == 0)
        {
            return [];
        }

        using var command = _database.Command($"{IncreaseQuery} ORDER BY i.date, i.rowid;");
        var increases = ReadIncreases(command);
        var records = ReadRecords("c.line_id IN (SELECT id FROM personal_debts)", _ => { });
        return debts.Select(d => DebtState.Of(d, increases, records)).ToArray();
    }

    /// <exception cref="ArgumentException">Only one of the monthly amount and the payment day is given.</exception>
    public void AddDebt(PersonalDebt debt)
    {
        ArgumentNullException.ThrowIfNull(debt);
        RequirePlanPair(debt);
        Write("DebtAdded", DebtPayload(debt), transaction =>
        {
            using var command = _database.Command(
                $"""
                INSERT INTO personal_debts ({DebtColumns}, sort_order)
                VALUES ($id, $direction, $counterparty, $currency, $total, $startRemaining, $monthly, $paymentDay, $dueDate, $rate,
                        $period, $note, $start, (SELECT COALESCE(MAX(sort_order), 0) + 1 FROM personal_debts));
                """, transaction);
            BindDebt(command, debt);
            command.ExecuteNonQuery();
        });
    }

    /// <summary>Replaces a record's fields (start month included); its direction stays as stored.</summary>
    /// <exception cref="KeyNotFoundException">No personal debt has this id.</exception>
    /// <exception cref="ArgumentException">Only one of the monthly amount and the payment day is given.</exception>
    /// <exception cref="InvalidOperationException">
    /// The currency changed after a payment was recorded, or what is left would go below zero.
    /// </exception>
    public void UpdateDebt(PersonalDebt debt)
    {
        ArgumentNullException.ThrowIfNull(debt);
        RequirePlanPair(debt);
        var current = LoadDebt(debt.Id);
        var updated = debt with { Direction = current.Direction };
        if (updated == current)
        {
            return;
        }

        if (updated.Currency != current.Currency)
        {
            if (HasRealizedCells(debt.Id))
            {
                throw new InvalidOperationException($"'{current.Counterparty}' has recorded payments; its currency cannot change.");
            }
        }
        else if (LeftAfter(updated).Amount < 0)
        {
            throw new InvalidOperationException($"More than that has already been paid on '{current.Counterparty}'.");
        }

        Write("DebtChanged", DebtPayload(updated), transaction =>
        {
            using var command = _database.Command(
                """
                UPDATE personal_debts
                SET counterparty = $counterparty, currency = $currency, total = $total, start_remaining = $startRemaining,
                    monthly_amount = $monthly, payment_day = $paymentDay, due_date = $dueDate, interest_rate = $rate,
                    interest_period = $period, note = $note, start_month = $start, direction = $direction
                WHERE id = $id;
                """, transaction);
            BindDebt(command, updated);
            command.ExecuteNonQuery();
        });
    }

    /// <summary>Deletes a record that has no recorded payment, with its increases.</summary>
    /// <exception cref="InvalidOperationException">The record has recorded payments.</exception>
    public void DeleteDebt(PersonalDebtId id)
    {
        var debt = LoadDebt(id);
        if (HasRealizedCells(id))
        {
            throw new InvalidOperationException($"'{debt.Counterparty}' has recorded payments; it cannot be deleted.");
        }

        var payload = Payload.Write(w => w.WriteString("debtId", Codec.Id(id.Value)));
        Write("DebtDeleted", payload, transaction =>
        {
            using var command = _database.Command("DELETE FROM personal_debts WHERE id = $id;", transaction); // increases cascade
            Add(command, "$id", Codec.Id(id.Value));
            command.ExecuteNonQuery();
        });
    }

    /// <exception cref="KeyNotFoundException">No personal debt has this id.</exception>
    /// <exception cref="ArgumentException">The amount is not in the record's currency.</exception>
    public void AddDebtIncrease(DebtIncrease increase)
    {
        ArgumentNullException.ThrowIfNull(increase);
        var debt = LoadDebt(increase.Debt);
        if (increase.Amount.Currency != debt.Currency)
        {
            throw new ArgumentException($"The increase must be in {debt.Currency}.", nameof(increase));
        }

        var payload = Payload.Write(w =>
        {
            w.WriteString("id", Codec.Id(increase.Id));
            w.WriteString("debtId", Codec.Id(increase.Debt.Value));
            w.WriteString("date", Codec.Date(increase.Date));
            w.WriteString("amount", Codec.Amount(increase.Amount.Amount));
        });
        Write("DebtIncreaseAdded", payload, transaction =>
        {
            using var command = _database.Command(
                "INSERT INTO debt_increases (id, debt_id, date, amount) VALUES ($id, $debt, $date, $amount);", transaction);
            Add(command, "$id", Codec.Id(increase.Id));
            Add(command, "$debt", Codec.Id(increase.Debt.Value));
            Add(command, "$date", Codec.Date(increase.Date));
            Add(command, "$amount", Codec.Amount(increase.Amount.Amount));
            command.ExecuteNonQuery();
        });
    }

    /// <exception cref="KeyNotFoundException">No increase has this id.</exception>
    /// <exception cref="InvalidOperationException">What is left would go below zero.</exception>
    public void DeleteDebtIncrease(Guid increaseId)
    {
        using var find = _database.Command($"{IncreaseQuery} WHERE i.id = $id;");
        Add(find, "$id", Codec.Id(increaseId));
        var increase = ReadIncreases(find).SingleOrDefault() ?? throw new KeyNotFoundException($"No increase with id {increaseId}.");
        if (LoadDebtState(increase.Debt).Left < increase.Amount)
        {
            throw new InvalidOperationException("More than that has already been paid; the increase cannot be deleted.");
        }

        var payload = Payload.Write(w =>
        {
            w.WriteString("id", Codec.Id(increase.Id));
            w.WriteString("debtId", Codec.Id(increase.Debt.Value));
        });
        Write("DebtIncreaseDeleted", payload, transaction =>
        {
            using var command = _database.Command("DELETE FROM debt_increases WHERE id = $id;", transaction);
            Add(command, "$id", Codec.Id(increaseId));
            command.ExecuteNonQuery();
        });
    }

    private PersonalDebt? FindDebt(Guid id)
    {
        using var command = _database.Command($"SELECT {DebtColumns} FROM personal_debts WHERE id = $id;");
        Add(command, "$id", Codec.Id(id));
        return ReadDebts(command).SingleOrDefault();
    }

    /// <summary>What would be left with <paramref name="updated"/>'s amounts and the stored increases and payments.</summary>
    private Money LeftAfter(PersonalDebt updated)
    {
        var stored = LoadDebtState(updated.Id);
        return DebtState.Of(updated, LoadIncreases(updated.Id), stored.Records.Values).Left;
    }

    private static void RequirePlanPair(PersonalDebt debt)
    {
        if ((debt.MonthlyAmount is null) != (debt.PaymentDay is null))
        {
            throw new ArgumentException("A monthly amount and a payment day are given together.", nameof(debt));
        }
    }

    private static void BindDebt(SqliteCommand command, PersonalDebt debt)
    {
        Add(command, "$id", Codec.Id(debt.Id.Value));
        Add(command, "$direction", debt.Direction.ToString());
        Add(command, "$counterparty", debt.Counterparty);
        Add(command, "$currency", debt.Currency.Code);
        Add(command, "$total", Codec.Amount(debt.Total.Amount));
        Add(command, "$startRemaining", Codec.Amount(debt.StartRemaining.Amount));
        Add(command, "$monthly", debt.MonthlyAmount is { } monthly ? Codec.Amount(monthly.Amount) : null);
        Add(command, "$paymentDay", debt.PaymentDay);
        Add(command, "$dueDate", debt.DueDate is { } due ? Codec.Date(due) : null);
        Add(command, "$rate", debt.InterestRate is { } rate ? Codec.Amount(rate) : null);
        Add(command, "$period", debt.InterestPeriod.ToString());
        Add(command, "$note", debt.Note);
        Add(command, "$start", Codec.Month(debt.StartMonth));
    }

    private static List<PersonalDebt> ReadDebts(SqliteCommand command)
    {
        using var reader = command.ExecuteReader();
        var debts = new List<PersonalDebt>();
        while (reader.Read())
        {
            var currency = Currency.Parse(reader.GetString(3));
            Money M(string text) => new(Codec.ParseAmount(text), currency);
            debts.Add(new PersonalDebt(new PersonalDebtId(Guid.Parse(reader.GetString(0))),
                Codec.ParseEnum<DebtDirection>(reader.GetString(1)), reader.GetString(2), currency,
                M(reader.GetString(4)), M(reader.GetString(5)), Codec.ParseMonth(reader.GetString(12)))
            {
                MonthlyAmount = Text(reader, 6) is { } monthly ? M(monthly) : null,
                PaymentDay = Int(reader, 7),
                DueDate = Text(reader, 8) is { } due ? Codec.ParseDate(due) : null,
                InterestRate = Text(reader, 9) is { } rate ? Codec.ParseAmount(rate) : null,
                InterestPeriod = Codec.ParseEnum<InterestPeriod>(reader.GetString(10)),
                Note = Text(reader, 11),
            });
        }

        return debts;
    }

    private static List<DebtIncrease> ReadIncreases(SqliteCommand command)
    {
        using var reader = command.ExecuteReader();
        var increases = new List<DebtIncrease>();
        while (reader.Read())
        {
            var currency = Currency.Parse(reader.GetString(4));
            increases.Add(new DebtIncrease(Guid.Parse(reader.GetString(0)), new PersonalDebtId(Guid.Parse(reader.GetString(1))),
                Codec.ParseDate(reader.GetString(2)), new Money(Codec.ParseAmount(reader.GetString(3)), currency)));
        }

        return increases;
    }

    private static string DebtPayload(PersonalDebt debt) => Payload.Write(w =>
    {
        w.WriteString("id", Codec.Id(debt.Id.Value));
        w.WriteString("direction", debt.Direction.ToString());
        w.WriteString("counterparty", debt.Counterparty);
        w.WriteString("currency", debt.Currency.Code);
        w.WriteString("total", Codec.Amount(debt.Total.Amount));
        w.WriteString("startRemaining", Codec.Amount(debt.StartRemaining.Amount));
        w.WriteString("monthlyAmount", debt.MonthlyAmount is { } monthly ? Codec.Amount(monthly.Amount) : null);
        Payload.WriteNumberOrNull(w, "paymentDay", debt.PaymentDay);
        w.WriteString("dueDate", debt.DueDate is { } due ? Codec.Date(due) : null);
        w.WriteString("interestRate", debt.InterestRate is { } rate ? rate.ToString(CultureInfo.InvariantCulture) : null);
        w.WriteString("interestPeriod", debt.InterestPeriod.ToString());
        w.WriteString("note", debt.Note);
        w.WriteString("startMonth", Codec.Month(debt.StartMonth));
    });
}
