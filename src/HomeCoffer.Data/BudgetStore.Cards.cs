using System.Globalization;
using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using Microsoft.Data.Sqlite;

namespace HomeCoffer.Data;

public sealed partial class BudgetStore
{
    private const string CardColumns =
        "id, name, currency, due_day, estimated_statement, start_month, closing_day, credit_limit, future_installments, interest_rate, interest_period, closed_month";

    public IReadOnlyList<Card> LoadCards()
    {
        using var command = _database.Command($"SELECT {CardColumns} FROM cards ORDER BY sort_order;");
        return ReadCards(command);
    }

    /// <exception cref="KeyNotFoundException">No card has this id.</exception>
    public Card LoadCard(CardId id) => FindCard(id.Value) ?? throw new KeyNotFoundException($"No card with id {id.Value}.");

    public IReadOnlyList<Statement> LoadStatements()
    {
        using var command = _database.Command(
            "SELECT s.card_id, s.month, s.amount, s.minimum, c.currency FROM card_statements s JOIN cards c ON c.id = s.card_id;");
        return ReadStatements(command);
    }

    public Statement? StatementOf(CardId card, BudgetMonth month)
    {
        using var command = _database.Command(
            """
            SELECT s.card_id, s.month, s.amount, s.minimum, c.currency FROM card_statements s JOIN cards c ON c.id = s.card_id
            WHERE s.card_id = $card AND s.month = $month;
            """);
        Add(command, "$card", Codec.Id(card.Value));
        Add(command, "$month", Codec.Month(month));
        return ReadStatements(command).SingleOrDefault();
    }

    /// <summary>Adds a card with the statement of its first month.</summary>
    /// <exception cref="ArgumentException">The statement is not the card's, not for its start month, or in another currency.</exception>
    public void AddCard(Card card, Statement current)
    {
        ArgumentNullException.ThrowIfNull(card);
        ArgumentNullException.ThrowIfNull(current);
        if (current.Card != card.Id || current.Month != card.StartMonth || current.Amount.Currency != card.Currency)
        {
            throw new ArgumentException("The first statement must be the card's, for its start month, in its currency.", nameof(current));
        }

        Write("CardAdded", CardPayload(card, current), transaction =>
        {
            using var command = _database.Command(
                $"""
                INSERT INTO cards ({CardColumns}, sort_order)
                VALUES ($id, $name, $currency, $dueDay, $estimate, $start, $closingDay, $limit, $future, $rate, $period, $closed,
                        (SELECT COALESCE(MAX(sort_order), 0) + 1 FROM cards));
                """, transaction);
            BindCard(command, card);
            command.ExecuteNonQuery();
            UpsertStatement(transaction, current);
        });
    }

    /// <summary>Replaces a card's fields; its start and closed months stay as stored.</summary>
    /// <exception cref="KeyNotFoundException">No card has this id.</exception>
    /// <exception cref="InvalidOperationException">The currency changed after a payment was recorded.</exception>
    public void UpdateCard(Card card)
    {
        ArgumentNullException.ThrowIfNull(card);
        var current = LoadCard(card.Id);
        var updated = card with { StartMonth = current.StartMonth, ClosedMonth = current.ClosedMonth };
        if (updated == current)
        {
            return;
        }

        if (updated.Currency != current.Currency && HasRealizedCells(card.Id))
        {
            throw new InvalidOperationException($"Card '{current.Name}' has recorded payments; its currency cannot change.");
        }

        Write("CardChanged", CardPayload(updated), transaction =>
        {
            using var command = _database.Command(
                """
                UPDATE cards
                SET name = $name, currency = $currency, due_day = $dueDay, estimated_statement = $estimate, start_month = $start,
                    closing_day = $closingDay, credit_limit = $limit, future_installments = $future, interest_rate = $rate,
                    interest_period = $period, closed_month = $closed
                WHERE id = $id;
                """, transaction);
            BindCard(command, updated);
            command.ExecuteNonQuery();
        });
    }

    /// <summary>Closes a card: no plan after <paramref name="month"/>; recorded payments stay.</summary>
    public void CloseCard(CardId id, BudgetMonth month)
    {
        var card = LoadCard(id);
        var payload = Payload.Write(w =>
        {
            w.WriteString("cardId", Codec.Id(id.Value));
            w.WriteString("closedMonth", Codec.Month(month));
        });
        Write("CardClosed", payload, transaction =>
        {
            using var command = _database.Command("UPDATE cards SET closed_month = $closed WHERE id = $id;", transaction);
            Add(command, "$closed", Codec.Month(month));
            Add(command, "$id", Codec.Id(card.Id.Value));
            command.ExecuteNonQuery();
        });
    }

    /// <summary>Deletes a card that has no recorded payment, with its statements.</summary>
    /// <exception cref="InvalidOperationException">The card has recorded payments; close it instead.</exception>
    public void DeleteCard(CardId id)
    {
        var card = LoadCard(id);
        if (HasRealizedCells(id))
        {
            throw new InvalidOperationException($"Card '{card.Name}' has recorded payments; it can only be closed.");
        }

        var payload = Payload.Write(w => w.WriteString("cardId", Codec.Id(id.Value)));
        Write("CardDeleted", payload, transaction =>
        {
            using var command = _database.Command("DELETE FROM cards WHERE id = $id;", transaction); // statements cascade
            Add(command, "$id", Codec.Id(id.Value));
            command.ExecuteNonQuery();
        });
    }

    /// <summary>Enters or replaces the statement of one card month.</summary>
    /// <exception cref="InvalidOperationException">The card is not active that month, or the month is already paid.</exception>
    public void SetStatement(Statement statement)
    {
        ArgumentNullException.ThrowIfNull(statement);
        var card = LoadCard(statement.Card);
        if (statement.Amount.Currency != card.Currency)
        {
            throw new ArgumentException($"The statement must be in {card.Currency}.", nameof(statement));
        }

        if (!card.IsActiveIn(statement.Month))
        {
            throw new InvalidOperationException($"Card '{card.Name}' has no payment in {statement.Month}.");
        }

        if (RecordOf(card.Id, statement.Month) is not null)
        {
            throw new InvalidOperationException($"The {statement.Month} payment of '{card.Name}' is recorded; undo it first.");
        }

        Write("StatementSet", StatementPayload(statement), transaction => UpsertStatement(transaction, statement));
    }

    private Card? FindCard(Guid id)
    {
        using var command = _database.Command($"SELECT {CardColumns} FROM cards WHERE id = $id;");
        Add(command, "$id", Codec.Id(id));
        return ReadCards(command).SingleOrDefault();
    }

    private void UpsertStatement(SqliteTransaction transaction, Statement statement)
    {
        using var command = _database.Command(
            """
            INSERT INTO card_statements (card_id, month, amount, minimum) VALUES ($card, $month, $amount, $minimum)
            ON CONFLICT (card_id, month) DO UPDATE SET amount = excluded.amount, minimum = excluded.minimum;
            """, transaction);
        Add(command, "$card", Codec.Id(statement.Card.Value));
        Add(command, "$month", Codec.Month(statement.Month));
        Add(command, "$amount", Codec.Amount(statement.Amount.Amount));
        Add(command, "$minimum", statement.Minimum is { } min ? Codec.Amount(min.Amount) : null);
        command.ExecuteNonQuery();
    }

    private static void BindCard(SqliteCommand command, Card card)
    {
        Add(command, "$id", Codec.Id(card.Id.Value));
        Add(command, "$name", card.Name);
        Add(command, "$currency", card.Currency.Code);
        Add(command, "$dueDay", card.DueDay);
        Add(command, "$estimate", Codec.Amount(card.EstimatedStatement.Amount));
        Add(command, "$start", Codec.Month(card.StartMonth));
        Add(command, "$closingDay", card.ClosingDay);
        Add(command, "$limit", card.CreditLimit is { } limit ? Codec.Amount(limit.Amount) : null);
        Add(command, "$future", card.FutureInstallments is { } future ? Codec.Amount(future.Amount) : null);
        Add(command, "$rate", card.InterestRate is { } rate ? Codec.Amount(rate) : null);
        Add(command, "$period", card.InterestPeriod.ToString());
        Add(command, "$closed", card.ClosedMonth is { } closed ? Codec.Month(closed) : null);
    }

    private static List<Card> ReadCards(SqliteCommand command)
    {
        using var reader = command.ExecuteReader();
        var cards = new List<Card>();
        while (reader.Read())
        {
            var currency = Currency.Parse(reader.GetString(2));
            Money M(string text) => new(Codec.ParseAmount(text), currency);
            cards.Add(new Card(new CardId(Guid.Parse(reader.GetString(0))), reader.GetString(1), currency, reader.GetInt32(3),
                M(reader.GetString(4)), Codec.ParseMonth(reader.GetString(5)))
            {
                ClosingDay = Int(reader, 6),
                CreditLimit = Text(reader, 7) is { } limit ? M(limit) : null,
                FutureInstallments = Text(reader, 8) is { } future ? M(future) : null,
                InterestRate = Text(reader, 9) is { } rate ? Codec.ParseAmount(rate) : null,
                InterestPeriod = Codec.ParseEnum<InterestPeriod>(reader.GetString(10)),
                ClosedMonth = Text(reader, 11) is { } closed ? Codec.ParseMonth(closed) : null,
            });
        }

        return cards;
    }

    private static List<Statement> ReadStatements(SqliteCommand command)
    {
        using var reader = command.ExecuteReader();
        var statements = new List<Statement>();
        while (reader.Read())
        {
            var currency = Currency.Parse(reader.GetString(4));
            statements.Add(new Statement(new CardId(Guid.Parse(reader.GetString(0))), Codec.ParseMonth(reader.GetString(1)),
                new Money(Codec.ParseAmount(reader.GetString(2)), currency),
                Text(reader, 3) is { } min ? new Money(Codec.ParseAmount(min), currency) : null));
        }

        return statements;
    }

    private static string CardPayload(Card card, Statement? statement = null) => Payload.Write(w =>
    {
        w.WriteString("id", Codec.Id(card.Id.Value));
        w.WriteString("name", card.Name);
        w.WriteString("currency", card.Currency.Code);
        w.WriteNumber("dueDay", card.DueDay);
        w.WriteString("estimatedStatement", Codec.Amount(card.EstimatedStatement.Amount));
        w.WriteString("startMonth", Codec.Month(card.StartMonth));
        Payload.WriteNumberOrNull(w, "closingDay", card.ClosingDay);
        w.WriteString("creditLimit", card.CreditLimit is { } limit ? Codec.Amount(limit.Amount) : null);
        w.WriteString("futureInstallments", card.FutureInstallments is { } future ? Codec.Amount(future.Amount) : null);
        w.WriteString("interestRate", card.InterestRate is { } rate ? rate.ToString(CultureInfo.InvariantCulture) : null);
        w.WriteString("interestPeriod", card.InterestPeriod.ToString());
        w.WriteString("closedMonth", card.ClosedMonth is { } closed ? Codec.Month(closed) : null);
        if (statement is not null)
        {
            w.WriteStartObject("statement");
            WriteStatement(w, statement);
            w.WriteEndObject();
        }
    });

    private static string StatementPayload(Statement statement) => Payload.Write(w =>
    {
        w.WriteString("cardId", Codec.Id(statement.Card.Value));
        WriteStatement(w, statement);
    });

    private static void WriteStatement(System.Text.Json.Utf8JsonWriter w, Statement statement)
    {
        w.WriteString("month", Codec.Month(statement.Month));
        w.WriteString("amount", Codec.Amount(statement.Amount.Amount));
        w.WriteString("minimum", statement.Minimum is { } min ? Codec.Amount(min.Amount) : null);
    }
}
