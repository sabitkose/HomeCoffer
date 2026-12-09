using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Debts;
using static HomeCoffer.Data.Tests.StoreFixture;

namespace HomeCoffer.Data.Tests;

public sealed class DebtStorageTests : IDisposable
{
    private readonly BudgetDatabase _database = BudgetDatabase.OpenInMemory();
    private readonly BudgetStore _store;
    private readonly PersonalDebt _debt = new(PersonalDebtId.New(), DebtDirection.Debt, "Brother", Try, TL(20000), TL(15000), M(2026, 6))
    {
        MonthlyAmount = TL(5000), PaymentDay = 15, DueDate = D(2026, 12, 31), InterestRate = 1.5m,
        InterestPeriod = InterestPeriod.Yearly, Note = "For the car",
    };

    public DebtStorageTests()
    {
        _store = NewStore(_database);
        _store.AddDebt(_debt);
    }

    public void Dispose()
    {
        ReplayAssert.Matches(_database);
        _database.Dispose();
    }

    [Fact]
    public void A_debt_round_trips_with_every_field()
    {
        Assert.Equal(_debt, Assert.Single(_store.LoadDebts()));
        Assert.Equal(_debt, _store.LoadDebt(_debt.Id));
        Assert.Equal("DebtAdded", Assert.Single(Log(_database)).Kind);
    }

    [Fact]
    public void A_store_with_only_a_debt_is_not_empty()
    {
        Assert.Empty(_store.LoadItems());
        Assert.Empty(_store.LoadCards());
        Assert.False(_store.IsEmpty);
    }

    [Fact]
    public void Debts_load_in_the_order_they_were_added()
    {
        var friend = new PersonalDebt(PersonalDebtId.New(), DebtDirection.Receivable, "Friend", Try, TL(8000), TL(8000), M(2026, 6));
        _store.AddDebt(friend);

        Assert.Equal(["Brother", "Friend"], _store.LoadDebts().Select(d => d.Counterparty));
    }

    [Fact]
    public void A_monthly_amount_without_a_payment_day_is_refused()
    {
        var half = new PersonalDebt(PersonalDebtId.New(), DebtDirection.Debt, "Neighbour", Try, TL(100), TL(100), M(2026, 6))
        {
            MonthlyAmount = TL(10),
        };

        Assert.Throws<ArgumentException>(() => _store.AddDebt(half));
        Assert.Throws<ArgumentException>(() => _store.UpdateDebt(_debt with { PaymentDay = null }));
    }

    [Fact]
    public void An_update_replaces_the_fields_but_keeps_the_direction()
    {
        var changed = _debt with { Counterparty = "Older brother", Note = null, Direction = DebtDirection.Receivable, StartMonth = M(2026, 7) };

        _store.UpdateDebt(changed);

        Assert.Equal(changed with { Direction = DebtDirection.Debt }, _store.LoadDebt(_debt.Id));
        Assert.Equal("DebtChanged", Log(_database).Last().Kind);
    }

    [Fact]
    public void An_unchanged_update_writes_nothing()
    {
        _store.UpdateDebt(_debt);

        Assert.Single(Log(_database));
    }

    [Fact]
    public void Increases_raise_the_total_and_what_is_left()
    {
        var increase = new DebtIncrease(Guid.NewGuid(), _debt.Id, D(2026, 7, 1), TL(2500));

        _store.AddDebtIncrease(increase);

        Assert.Equal(increase, Assert.Single(_store.LoadIncreases(_debt.Id)));
        var state = _store.LoadDebtState(_debt.Id);
        Assert.Equal(TL(22500), state.Total);
        Assert.Equal(TL(17500), state.Left);
        Assert.Equal("DebtIncreaseAdded", Log(_database).Last().Kind);
    }

    [Fact]
    public void An_increase_can_be_deleted()
    {
        var increase = new DebtIncrease(Guid.NewGuid(), _debt.Id, D(2026, 7, 1), TL(2500));
        _store.AddDebtIncrease(increase);

        _store.DeleteDebtIncrease(increase.Id);

        Assert.Empty(_store.LoadIncreases(_debt.Id));
        Assert.Equal("DebtIncreaseDeleted", Log(_database).Last().Kind);
    }

    [Fact]
    public void An_increase_of_an_unknown_debt_is_refused()
    {
        Assert.Throws<KeyNotFoundException>(() =>
            _store.AddDebtIncrease(new DebtIncrease(Guid.NewGuid(), PersonalDebtId.New(), D(2026, 7, 1), TL(1))));
    }

    [Fact]
    public void Deleting_a_debt_without_payments_removes_it_and_its_increases()
    {
        _store.AddDebtIncrease(new DebtIncrease(Guid.NewGuid(), _debt.Id, D(2026, 7, 1), TL(2500)));

        _store.DeleteDebt(_debt.Id);

        Assert.Empty(_store.LoadDebts());
        Assert.Equal(0L, _database.Scalar("SELECT COUNT(*) FROM debt_increases;"));
        Assert.Equal("DebtDeleted", Log(_database).Last().Kind);
        Assert.True(_store.IsEmpty);
    }

    [Fact]
    public void States_come_in_the_order_of_the_debts()
    {
        var friend = new PersonalDebt(PersonalDebtId.New(), DebtDirection.Receivable, "Friend", Try, TL(8000), TL(8000), M(2026, 6));
        _store.AddDebt(friend);

        Assert.Equal([_debt.Id, friend.Id], _store.LoadDebtStates().Select(s => s.Debt.Id));
        Assert.Equal(TL(15000), _store.LoadDebtStates()[0].Left);
    }
}
