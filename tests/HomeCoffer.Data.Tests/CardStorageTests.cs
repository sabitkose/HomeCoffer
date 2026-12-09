using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Tracking;
using static HomeCoffer.Data.Tests.StoreFixture;

namespace HomeCoffer.Data.Tests;

public sealed class CardStorageTests : IDisposable
{
    private static readonly string[] ExpectedKinds = ["CardAdded", "StatementSet", "StatementSet"];

    private readonly BudgetDatabase _database = BudgetDatabase.OpenInMemory();
    private readonly BudgetStore _store;
    private readonly Card _card = new(CardId.New(), "Everyday card", Try, 15, TL(12000), M(2026, 6))
    {
        ClosingDay = 5, CreditLimit = TL(100000), FutureInstallments = TL(20000), InterestRate = 4.25m, InterestPeriod = InterestPeriod.Monthly,
    };

    public CardStorageTests()
    {
        _store = NewStore(_database);
        _store.AddCard(_card, new Statement(_card.Id, M(2026, 6), TL(14500), TL(4350)));
    }

    public void Dispose()
    {
        ReplayAssert.Matches(_database);
        _database.Dispose();
    }

    [Fact]
    public void A_store_with_a_card_but_no_items_is_not_empty()
    {
        Assert.Empty(_store.LoadItems());
        Assert.False(_store.IsEmpty);
    }

    [Fact]
    public void A_card_and_its_first_statement_round_trip()
    {
        Assert.Equal(_card, Assert.Single(_store.LoadCards()));
        Assert.Equal(new Statement(_card.Id, M(2026, 6), TL(14500), TL(4350)), _store.StatementOf(_card.Id, M(2026, 6)));
        var log = Log(_database).Single();
        Assert.Equal("CardAdded", log.Kind);
        Assert.Contains("\"statement\"", log.Payload, StringComparison.Ordinal);
    }

    [Fact]
    public void The_first_statement_must_be_for_the_start_month()
    {
        var other = _card with { Id = CardId.New() };

        Assert.Throws<ArgumentException>(() => _store.AddCard(other, new Statement(other.Id, M(2026, 7), TL(100))));
    }

    [Fact]
    public void Paying_freezes_the_card_plan_and_the_unpaid_part_carries_over()
    {
        _store.AddEntry(_card.Id, M(2026, 6), TL(5000), D(2026, 6, 15));

        var june = _store.RecordOf(_card.Id, M(2026, 6))!;
        Assert.Equal(TL(14500), june.PlannedAtRealization);
        Assert.Equal(TL(21500), CardPlan.PlanOf(_card, M(2026, 7), null, june)!.Amount);
        Assert.Contains("\"cardId\"", Log(_database).Last().Payload, StringComparison.Ordinal);
    }

    [Fact]
    public void Card_records_load_with_the_card_currency()
    {
        _store.AddEntry(_card.Id, M(2026, 6), TL(5000), D(2026, 6, 15));

        var record = Assert.Single(_store.LoadRecords(M(2026, 1), M(2026, 12)));

        Assert.Equal((LineId)_card.Id, record.Line);
        Assert.Equal(Try, record.Currency);
    }

    [Fact]
    public void Setting_a_statement_replaces_the_month_and_logs_once()
    {
        _store.SetStatement(new Statement(_card.Id, M(2026, 7), TL(9000)));
        _store.SetStatement(new Statement(_card.Id, M(2026, 7), TL(9500), TL(1000)));

        Assert.Equal(new Statement(_card.Id, M(2026, 7), TL(9500), TL(1000)), _store.StatementOf(_card.Id, M(2026, 7)));
        Assert.Equal(ExpectedKinds, Log(_database).Select(r => r.Kind));
        Assert.Equal(2, _store.LoadStatements().Count);
    }

    [Fact]
    public void A_statement_for_a_paid_or_inactive_month_is_refused()
    {
        _store.AddEntry(_card.Id, M(2026, 6), TL(14500), D(2026, 6, 15));

        Assert.Throws<InvalidOperationException>(() => _store.SetStatement(new Statement(_card.Id, M(2026, 6), TL(1))));
        Assert.Throws<InvalidOperationException>(() => _store.SetStatement(new Statement(_card.Id, M(2026, 5), TL(1))));
    }

    [Fact]
    public void Updating_keeps_start_and_close_and_locks_currency_after_a_payment()
    {
        _store.UpdateCard(_card with { Name = "Everyday card Gold", StartMonth = M(2020, 1) });
        Assert.Equal("Everyday card Gold", _store.LoadCard(_card.Id).Name);
        Assert.Equal(M(2026, 6), _store.LoadCard(_card.Id).StartMonth);

        _store.AddEntry(_card.Id, M(2026, 6), TL(14500), D(2026, 6, 15));
        var dollars = _store.LoadCard(_card.Id) with
        {
            Currency = Usd, EstimatedStatement = Dollars(500), CreditLimit = null, FutureInstallments = null,
        };
        Assert.Throws<InvalidOperationException>(() => _store.UpdateCard(dollars));
    }

    [Fact]
    public void Updating_with_no_change_writes_nothing()
    {
        _store.UpdateCard(_card);

        Assert.Single(Log(_database));
    }

    [Fact]
    public void Closing_sets_the_last_month()
    {
        _store.CloseCard(_card.Id, M(2026, 9));

        Assert.Equal(M(2026, 9), _store.LoadCard(_card.Id).ClosedMonth);
        Assert.Equal("CardClosed", Log(_database).Last().Kind);
    }

    [Fact]
    public void Deleting_removes_the_card_and_its_statements_only_without_payments()
    {
        var other = new Card(CardId.New(), "Spare", Try, 1, TL(100), M(2026, 7));
        _store.AddCard(other, new Statement(other.Id, M(2026, 7), TL(100)));
        _store.AddEntry(_card.Id, M(2026, 6), TL(14500), D(2026, 6, 15));

        Assert.Throws<InvalidOperationException>(() => _store.DeleteCard(_card.Id));
        _store.DeleteCard(other.Id);

        Assert.Equal(_card.Id, Assert.Single(_store.LoadCards()).Id);
        Assert.Null(_store.StatementOf(other.Id, M(2026, 7)));
    }

    [Fact]
    public void Undoing_a_card_payment_logs_the_card_id()
    {
        _store.AddEntry(_card.Id, M(2026, 6), TL(14500), D(2026, 6, 15));

        _store.UndoRealization(_card.Id, M(2026, 6));

        Assert.Null(_store.RecordOf(_card.Id, M(2026, 6)));
        Assert.Contains("\"cardId\"", Log(_database).Last().Payload, StringComparison.Ordinal);
    }

    [Fact]
    public void An_entry_for_an_unknown_line_is_refused() =>
        Assert.Throws<KeyNotFoundException>(() => _store.AddEntry(new LineId(Guid.NewGuid()), M(2026, 6), TL(1), D(2026, 6, 1)));
}
