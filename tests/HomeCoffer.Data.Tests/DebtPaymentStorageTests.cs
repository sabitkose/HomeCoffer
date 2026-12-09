using HomeCoffer.Domain.Debts;
using static HomeCoffer.Data.Tests.StoreFixture;

namespace HomeCoffer.Data.Tests;

/// <summary>Brother: 12,000 left of 12,000, 5,000 a month on the 15th from June 2026.</summary>
public sealed class DebtPaymentStorageTests : IDisposable
{
    private readonly BudgetDatabase _database = BudgetDatabase.OpenInMemory();
    private readonly BudgetStore _store;
    private readonly PersonalDebt _debt = new(PersonalDebtId.New(), DebtDirection.Debt, "Brother", Try, TL(12000), TL(12000), M(2026, 6))
    {
        MonthlyAmount = TL(5000), PaymentDay = 15,
    };

    public DebtPaymentStorageTests()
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
    public void The_first_payment_freezes_the_current_plan_and_lowers_what_is_left()
    {
        _store.AddEntry(_debt.Id, M(2026, 7), TL(3000), D(2026, 7, 15));

        var record = _store.RecordOf(_debt.Id, M(2026, 7))!;
        Assert.Equal(TL(5000), record.PlannedAtRealization);
        Assert.Equal(TL(9000), _store.LoadDebtState(_debt.Id).Left);
        var log = Log(_database).Last();
        Assert.Equal("SubEntryAdded", log.Kind);
        Assert.Contains("\"debtId\"", log.Payload, StringComparison.Ordinal);
    }

    [Fact]
    public void A_payment_above_what_is_left_is_refused_and_nothing_is_written()
    {
        _store.AddEntry(_debt.Id, M(2026, 6), TL(10000), D(2026, 6, 15));

        Assert.Throws<InvalidOperationException>(() => _store.AddEntry(_debt.Id, M(2026, 7), TL(2001), D(2026, 7, 15)));
        Assert.Null(_store.RecordOf(_debt.Id, M(2026, 7)));
        _store.AddEntry(_debt.Id, M(2026, 7), TL(2000), D(2026, 7, 15));
        Assert.True(_store.LoadDebtState(_debt.Id).IsClosed);
    }

    [Fact]
    public void A_payment_must_be_positive_and_in_the_debts_currency()
    {
        Assert.Throws<ArgumentException>(() => _store.AddEntry(_debt.Id, M(2026, 6), TL(0), D(2026, 6, 15)));
        Assert.Throws<ArgumentException>(() => _store.AddEntry(_debt.Id, M(2026, 6), TL(-5), D(2026, 6, 15)));
        Assert.Throws<ArgumentException>(() => _store.AddEntry(_debt.Id, M(2026, 6), Dollars(5), D(2026, 6, 15)));
        Assert.Single(Log(_database));
    }

    [Fact]
    public void Undoing_a_payment_reopens_the_debt()
    {
        _store.AddEntry(_debt.Id, M(2026, 6), TL(12000), D(2026, 6, 15));

        _store.UndoRealization(_debt.Id, M(2026, 6));

        Assert.Equal(TL(12000), _store.LoadDebtState(_debt.Id).Left);
        var log = Log(_database).Last();
        Assert.Equal("RealizationUndone", log.Kind);
        Assert.Contains("\"debtId\"", log.Payload, StringComparison.Ordinal);
    }

    [Fact]
    public void A_debt_with_payments_cannot_be_deleted_or_change_currency()
    {
        _store.AddEntry(_debt.Id, M(2026, 6), TL(5000), D(2026, 6, 15));

        Assert.Throws<InvalidOperationException>(() => _store.DeleteDebt(_debt.Id));
        var dollars = _debt with { Currency = Usd, Total = Dollars(12000), StartRemaining = Dollars(12000), MonthlyAmount = Dollars(5000) };
        Assert.Throws<InvalidOperationException>(() => _store.UpdateDebt(dollars));
    }

    [Fact]
    public void Remaining_at_start_cannot_drop_below_what_was_paid()
    {
        _store.AddEntry(_debt.Id, M(2026, 6), TL(5000), D(2026, 6, 15));

        Assert.Throws<InvalidOperationException>(() => _store.UpdateDebt(_debt with { StartRemaining = TL(4999) }));
        _store.UpdateDebt(_debt with { StartRemaining = TL(5000) });
        Assert.True(_store.LoadDebtState(_debt.Id).IsClosed);
    }

    [Fact]
    public void An_increase_cannot_be_deleted_once_it_has_been_paid_off()
    {
        var increase = new DebtIncrease(Guid.NewGuid(), _debt.Id, D(2026, 6, 1), TL(1000));
        _store.AddDebtIncrease(increase);
        _store.AddEntry(_debt.Id, M(2026, 6), TL(12500), D(2026, 6, 15)); // 500 left

        Assert.Throws<InvalidOperationException>(() => _store.DeleteDebtIncrease(increase.Id));
        Assert.Single(_store.LoadIncreases(_debt.Id));
    }

    [Fact]
    public void States_include_every_payment_of_any_year()
    {
        _store.AddEntry(_debt.Id, M(2025, 12), TL(1000), D(2025, 12, 1));
        _store.AddEntry(_debt.Id, M(2026, 6), TL(5000), D(2026, 6, 15));

        Assert.Equal(TL(6000), Assert.Single(_store.LoadDebtStates()).Paid);
    }

    [Fact]
    public void An_increase_in_another_currency_is_refused_and_nothing_is_logged()
    {
        var increase = new DebtIncrease(Guid.NewGuid(), _debt.Id, D(2026, 6, 1), Dollars(10));

        Assert.Throws<ArgumentException>(() => _store.AddDebtIncrease(increase));
        Assert.Single(Log(_database));
        Assert.Empty(_store.LoadIncreases(_debt.Id));
    }

    [Fact]
    public void Deleting_an_unknown_increase_is_refused()
    {
        Assert.Throws<KeyNotFoundException>(() => _store.DeleteDebtIncrease(Guid.NewGuid()));
    }

    [Fact]
    public void A_debt_without_payments_can_change_currency()
    {
        var dollars = _debt with { Currency = Usd, Total = Dollars(12000), StartRemaining = Dollars(12000), MonthlyAmount = Dollars(5000) };

        _store.UpdateDebt(dollars);

        Assert.Equal(dollars, _store.LoadDebt(_debt.Id));
    }
}
