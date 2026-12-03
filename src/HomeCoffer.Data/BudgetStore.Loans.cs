using System.Globalization;
using System.Text.Json;
using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Loans;
using HomeCoffer.Domain.Monetary;
using Microsoft.Data.Sqlite;

namespace HomeCoffer.Data;

public sealed partial class BudgetStore
{
    private const string LoanColumns =
        "id, name, currency, interest_rate, interest_period, original_amount, total_instalments, note";

    private const string SegmentQuery =
        "SELECT s.id, s.loan_id, s.frequency, s.start_date, s.payment_day, s.amount, s.count, s.source, s.payment_id, l.currency " +
        "FROM loan_segments s JOIN loans l ON l.id = s.loan_id";

    private const string PrincipalQuery =
        "SELECT p.id, p.loan_id, p.date, p.amount, p.source, p.payment_id, l.currency FROM loan_principals p JOIN loans l ON l.id = p.loan_id";

    private const string LoanPaymentQuery =
        "SELECT p.id, p.loan_id, p.kind, p.date, p.amount, l.currency FROM loan_payments p JOIN loans l ON l.id = p.loan_id";

    /// <summary>Every loan, open and closed, in the order added.</summary>
    public IReadOnlyList<Loan> LoadLoans()
    {
        using var command = _database.Command($"SELECT {LoanColumns} FROM loans ORDER BY sort_order;");
        return ReadLoans(command);
    }

    /// <exception cref="KeyNotFoundException">No loan has this id.</exception>
    public Loan LoadLoan(LoanId id) => FindLoan(id.Value) ?? throw new KeyNotFoundException($"No loan with id {id.Value}.");

    /// <summary>One loan with its segments, principal records, payments and realized instalment cells.</summary>
    /// <exception cref="KeyNotFoundException">No loan has this id.</exception>
    public LoanState LoadLoanState(LoanId id)
    {
        var loan = LoadLoan(id);
        var records = ReadRecords("c.line_id = $line", command => Add(command, "$line", Codec.Id(id.Value)));
        return LoanState.Of(loan, ReadLoanRows(SegmentQuery, "s.start_date, s.seq", id, ReadSegment),
            ReadLoanRows(PrincipalQuery, "p.date, p.seq", id, ReadPrincipal), ReadLoanRows(LoanPaymentQuery, "p.date, p.rowid", id, ReadLoanPayment),
            records);
    }

    /// <summary>Every loan with all its rows, in the order added.</summary>
    public IReadOnlyList<LoanState> LoadLoanStates()
    {
        var loans = LoadLoans();
        if (loans.Count == 0)
        {
            return [];
        }

        var segments = ReadLoanRows(SegmentQuery, "s.start_date, s.seq", null, ReadSegment);
        var principals = ReadLoanRows(PrincipalQuery, "p.date, p.seq", null, ReadPrincipal);
        var payments = ReadLoanRows(LoanPaymentQuery, "p.date, p.rowid", null, ReadLoanPayment);
        var records = ReadRecords("c.line_id IN (SELECT id FROM loans)", _ => { });
        return loans.Select(l => LoanState.Of(l, segments, principals, payments, records)).ToArray();
    }

    /// <exception cref="ArgumentException">The start is not this loan's initial segment and principal in its currency.</exception>
    public void AddLoan(Loan loan, LoanStart start)
    {
        ArgumentNullException.ThrowIfNull(loan);
        ArgumentNullException.ThrowIfNull(start);
        CheckStart(loan, start);
        Write("LoanAdded", LoanPayload(loan, start), transaction =>
        {
            using var command = _database.Command(
                $"""
                INSERT INTO loans ({LoanColumns}, sort_order)
                VALUES ($id, $name, $currency, $rate, $period, $original, $total, $note, (SELECT COALESCE(MAX(sort_order), 0) + 1 FROM loans));
                """, transaction);
            BindLoan(command, loan);
            command.ExecuteNonQuery();
            InsertSegment(transaction, start.Segment);
            InsertPrincipal(transaction, start.Principal);
        });
    }

    /// <summary>
    /// Replaces a loan's fields; a <paramref name="start"/> also replaces its initial segment and initial principal record.
    /// </summary>
    /// <exception cref="KeyNotFoundException">No loan has this id.</exception>
    /// <exception cref="ArgumentException">The currency changes without a new start, or the start does not fit the loan.</exception>
    /// <exception cref="InvalidOperationException">A start is given after an instalment, payment or plan change; or the currency is locked.</exception>
    public void UpdateLoan(Loan loan, LoanStart? start = null)
    {
        ArgumentNullException.ThrowIfNull(loan);
        var state = LoadLoanState(loan.Id);
        if (start is not null)
        {
            CheckStart(loan, start);
            if (state.HasHistory)
            {
                throw new InvalidOperationException($"'{state.Loan.Name}' has instalments, payments or plan changes; its start cannot change.");
            }
        }

        if (loan.Currency != state.Loan.Currency)
        {
            if (state.IsCurrencyLocked)
            {
                throw new InvalidOperationException($"'{state.Loan.Name}' has history; its currency cannot change.");
            }

            if (start is null)
            {
                throw new ArgumentException("A currency change needs a new start in that currency.", nameof(start));
            }
        }

        if (loan == state.Loan && start is null)
        {
            return;
        }

        Write("LoanChanged", LoanPayload(loan, start), transaction =>
        {
            using var command = _database.Command(
                """
                UPDATE loans
                SET name = $name, currency = $currency, interest_rate = $rate, interest_period = $period, original_amount = $original,
                    total_instalments = $total, note = $note
                WHERE id = $id;
                """, transaction);
            BindLoan(command, loan);
            command.ExecuteNonQuery();
            if (start is not null)
            {
                using var clear = _database.Command(
                    """
                    DELETE FROM loan_segments WHERE loan_id = $loan AND source = 'Initial';
                    DELETE FROM loan_principals WHERE loan_id = $loan AND source = 'Initial';
                    """, transaction);
                Add(clear, "$loan", Codec.Id(loan.Id.Value));
                clear.ExecuteNonQuery();
                InsertSegment(transaction, start.Segment);
                InsertPrincipal(transaction, start.Principal);
            }
        });
    }

    /// <summary>Deletes a loan without realized instalments or payments, with its segments and principal records.</summary>
    /// <exception cref="InvalidOperationException">The loan has a realized instalment or a payment.</exception>
    public void DeleteLoan(LoanId id)
    {
        var state = LoadLoanState(id);
        if (state.Records.Count > 0 || state.Payments.Count > 0)
        {
            throw new InvalidOperationException($"'{state.Loan.Name}' has instalments or payments; it cannot be deleted.");
        }

        var payload = Payload.Write(w => w.WriteString("loanId", Codec.Id(id.Value)));
        Write("LoanDeleted", payload, transaction =>
        {
            using var command = _database.Command("DELETE FROM loans WHERE id = $id;", transaction); // the other rows cascade
            Add(command, "$id", Codec.Id(id.Value));
            command.ExecuteNonQuery();
        });
    }

    private Loan? FindLoan(Guid id)
    {
        using var command = _database.Command($"SELECT {LoanColumns} FROM loans WHERE id = $id;");
        Add(command, "$id", Codec.Id(id));
        return ReadLoans(command).SingleOrDefault();
    }

    private static void CheckStart(Loan loan, LoanStart start)
    {
        if (start.Segment.Loan != loan.Id || start.Principal.Loan != loan.Id || start.Segment.Source != SegmentSource.Initial
            || start.Principal.Source != PrincipalSource.Initial || start.Segment.Amount.Currency != loan.Currency
            || start.Principal.Amount.Currency != loan.Currency)
        {
            throw new ArgumentException($"The start must be the initial segment and principal of '{loan.Name}' in {loan.Currency}.", nameof(start));
        }
    }

    private void InsertSegment(SqliteTransaction transaction, PlanSegment segment)
    {
        using var command = _database.Command(
            """
            INSERT INTO loan_segments (id, loan_id, frequency, start_date, payment_day, amount, count, source, payment_id, seq)
            VALUES ($id, $loan, $frequency, $start, $day, $amount, $count, $source, $payment,
                    (SELECT COALESCE(MAX(seq), 0) + 1 FROM loan_segments WHERE loan_id = $loan));
            """, transaction);
        Add(command, "$id", Codec.Id(segment.Id));
        Add(command, "$loan", Codec.Id(segment.Loan.Value));
        Add(command, "$frequency", segment.Frequency.ToString());
        Add(command, "$start", Codec.Date(segment.Start));
        Add(command, "$day", segment.PaymentDay);
        Add(command, "$amount", Codec.Amount(segment.Amount.Amount));
        Add(command, "$count", segment.Count);
        Add(command, "$source", segment.Source.ToString());
        Add(command, "$payment", segment.Payment is { } payment ? Codec.Id(payment) : null);
        command.ExecuteNonQuery();
    }

    private void InsertPrincipal(SqliteTransaction transaction, PrincipalRecord principal)
    {
        using var command = _database.Command(
            """
            INSERT INTO loan_principals (id, loan_id, date, amount, source, payment_id, seq)
            VALUES ($id, $loan, $date, $amount, $source, $payment,
                    (SELECT COALESCE(MAX(seq), 0) + 1 FROM loan_principals WHERE loan_id = $loan));
            """, transaction);
        Add(command, "$id", Codec.Id(principal.Id));
        Add(command, "$loan", Codec.Id(principal.Loan.Value));
        Add(command, "$date", Codec.Date(principal.Date));
        Add(command, "$amount", Codec.Amount(principal.Amount.Amount));
        Add(command, "$source", principal.Source.ToString());
        Add(command, "$payment", principal.Payment is { } payment ? Codec.Id(payment) : null);
        command.ExecuteNonQuery();
    }

    private static void BindLoan(SqliteCommand command, Loan loan)
    {
        Add(command, "$id", Codec.Id(loan.Id.Value));
        Add(command, "$name", loan.Name);
        Add(command, "$currency", loan.Currency.Code);
        Add(command, "$rate", loan.InterestRate is { } rate ? Codec.Amount(rate) : null);
        Add(command, "$period", loan.InterestPeriod.ToString());
        Add(command, "$original", loan.OriginalAmount is { } original ? Codec.Amount(original.Amount) : null);
        Add(command, "$total", loan.TotalInstalments);
        Add(command, "$note", loan.Note);
    }

    private static List<Loan> ReadLoans(SqliteCommand command)
    {
        using var reader = command.ExecuteReader();
        var loans = new List<Loan>();
        while (reader.Read())
        {
            var currency = Currency.Parse(reader.GetString(2));
            loans.Add(new Loan(new LoanId(Guid.Parse(reader.GetString(0))), reader.GetString(1), currency)
            {
                InterestRate = Text(reader, 3) is { } rate ? Codec.ParseAmount(rate) : null,
                InterestPeriod = Codec.ParseEnum<InterestPeriod>(reader.GetString(4)),
                OriginalAmount = Text(reader, 5) is { } original ? new Money(Codec.ParseAmount(original), currency) : null,
                TotalInstalments = Int(reader, 6),
                Note = Text(reader, 7),
            });
        }

        return loans;
    }

    /// <summary>Rows of one loan (or of all loans) from a query that joins <c>loans l</c>.</summary>
    private List<T> ReadLoanRows<T>(string query, string order, LoanId? loan, Func<SqliteDataReader, T> read)
    {
        using var command = _database.Command($"{query}{(loan is null ? "" : " WHERE l.id = $loan")} ORDER BY {order};");
        if (loan is { } id)
        {
            Add(command, "$loan", Codec.Id(id.Value));
        }

        using var reader = command.ExecuteReader();
        var rows = new List<T>();
        while (reader.Read())
        {
            rows.Add(read(reader));
        }

        return rows;
    }

    private static PlanSegment ReadSegment(SqliteDataReader reader)
    {
        var currency = Currency.Parse(reader.GetString(9));
        return new PlanSegment(Guid.Parse(reader.GetString(0)), new LoanId(Guid.Parse(reader.GetString(1))),
            Codec.ParseEnum<LoanFrequency>(reader.GetString(2)), Codec.ParseDate(reader.GetString(3)), Int(reader, 4),
            new Money(Codec.ParseAmount(reader.GetString(5)), currency), reader.GetInt32(6), Codec.ParseEnum<SegmentSource>(reader.GetString(7)))
        {
            Payment = Text(reader, 8) is { } payment ? Guid.Parse(payment) : null,
        };
    }

    private static PrincipalRecord ReadPrincipal(SqliteDataReader reader)
    {
        var currency = Currency.Parse(reader.GetString(6));
        return new PrincipalRecord(Guid.Parse(reader.GetString(0)), new LoanId(Guid.Parse(reader.GetString(1))),
            Codec.ParseDate(reader.GetString(2)), new Money(Codec.ParseAmount(reader.GetString(3)), currency),
            Codec.ParseEnum<PrincipalSource>(reader.GetString(4)))
        {
            Payment = Text(reader, 5) is { } payment ? Guid.Parse(payment) : null,
        };
    }

    private static LoanPayment ReadLoanPayment(SqliteDataReader reader)
    {
        var currency = Currency.Parse(reader.GetString(5));
        return new LoanPayment(Guid.Parse(reader.GetString(0)), new LoanId(Guid.Parse(reader.GetString(1))),
            Codec.ParseEnum<LoanPaymentKind>(reader.GetString(2)), Codec.ParseDate(reader.GetString(3)),
            new Money(Codec.ParseAmount(reader.GetString(4)), currency));
    }

    private static string LoanPayload(Loan loan, LoanStart? start) => Payload.Write(w =>
    {
        w.WriteString("id", Codec.Id(loan.Id.Value));
        w.WriteString("name", loan.Name);
        w.WriteString("currency", loan.Currency.Code);
        w.WriteString("interestRate", loan.InterestRate is { } rate ? rate.ToString(CultureInfo.InvariantCulture) : null);
        w.WriteString("interestPeriod", loan.InterestPeriod.ToString());
        w.WriteString("originalAmount", loan.OriginalAmount is { } original ? Codec.Amount(original.Amount) : null);
        Payload.WriteNumberOrNull(w, "totalInstalments", loan.TotalInstalments);
        w.WriteString("note", loan.Note);
        if (start is not null)
        {
            w.WriteStartObject("segment");
            WriteSegment(w, start.Segment);
            w.WriteEndObject();
            w.WriteStartObject("principal");
            WritePrincipal(w, start.Principal);
            w.WriteEndObject();
        }
    });

    private static void WriteSegment(Utf8JsonWriter w, PlanSegment segment)
    {
        w.WriteString("id", Codec.Id(segment.Id));
        w.WriteString("loanId", Codec.Id(segment.Loan.Value));
        w.WriteString("frequency", segment.Frequency.ToString());
        w.WriteString("start", Codec.Date(segment.Start));
        Payload.WriteNumberOrNull(w, "paymentDay", segment.PaymentDay);
        w.WriteString("amount", Codec.Amount(segment.Amount.Amount));
        w.WriteNumber("count", segment.Count);
        w.WriteString("source", segment.Source.ToString());
        w.WriteString("paymentId", segment.Payment is { } payment ? Codec.Id(payment) : null);
    }

    private static void WritePrincipal(Utf8JsonWriter w, PrincipalRecord principal)
    {
        w.WriteString("id", Codec.Id(principal.Id));
        w.WriteString("loanId", Codec.Id(principal.Loan.Value));
        w.WriteString("date", Codec.Date(principal.Date));
        w.WriteString("amount", Codec.Amount(principal.Amount.Amount));
        w.WriteString("source", principal.Source.ToString());
        w.WriteString("paymentId", principal.Payment is { } payment ? Codec.Id(payment) : null);
    }
}
