using HomeCoffer.Domain.Debts;
using HomeCoffer.Domain.Tracking;
using static HomeCoffer.Domain.Tests.Debts.DebtFixture;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Debts;

public sealed class PersonalDebtTests
{
    [Fact]
    public void A_debt_id_is_a_line_id()
    {
        var id = PersonalDebtId.New();
        LineId line = id;

        Assert.Equal(id.Value, line.Value);
    }

    [Fact]
    public void A_debt_needs_a_person_and_positive_amounts_in_its_currency()
    {
        var id = PersonalDebtId.New();

        Assert.Throws<ArgumentException>(() => new PersonalDebt(id, DebtDirection.Debt, " ", Try, TL(100), TL(100), M(2026, 1)));
        Assert.Throws<ArgumentException>(() => new PersonalDebt(id, DebtDirection.Debt, "Brother", Try, TL(0), TL(0), M(2026, 1)));
        Assert.Throws<ArgumentException>(() => new PersonalDebt(id, DebtDirection.Debt, "Brother", Try, Dollars(100), Dollars(100), M(2026, 1)));
    }

    [Fact]
    public void What_is_left_at_the_start_is_positive_and_not_above_the_total()
    {
        var id = PersonalDebtId.New();

        Assert.Throws<ArgumentException>(() => new PersonalDebt(id, DebtDirection.Debt, "Brother", Try, TL(100), TL(0), M(2026, 1)));
        Assert.Throws<ArgumentException>(() => new PersonalDebt(id, DebtDirection.Debt, "Brother", Try, TL(100), TL(101), M(2026, 1)));
        Assert.Equal(TL(60), new PersonalDebt(id, DebtDirection.Debt, "Brother", Try, TL(100), TL(60), M(2026, 1)).StartRemaining);
    }

    [Fact]
    public void Optional_fields_are_checked()
    {
        var debt = NewDebt();

        Assert.Throws<ArgumentException>(() => debt with { MonthlyAmount = TL(0) });
        Assert.Throws<ArgumentException>(() => debt with { MonthlyAmount = Dollars(5) });
        Assert.Throws<ArgumentOutOfRangeException>(() => debt with { PaymentDay = 32 });
        Assert.Throws<ArgumentOutOfRangeException>(() => debt with { InterestRate = -1m });
    }

    [Fact]
    public void A_monthly_plan_needs_both_the_amount_and_the_day()
    {
        Assert.True(NewDebt(monthly: 5000, day: 15).HasMonthlyPlan);
        Assert.False(NewDebt(monthly: 5000).HasMonthlyPlan);
        Assert.False(NewDebt(day: 15).HasMonthlyPlan);
    }

    [Fact]
    public void An_increase_is_a_positive_amount()
    {
        var debt = PersonalDebtId.New();

        Assert.Throws<ArgumentException>(() => new DebtIncrease(Guid.NewGuid(), debt, D(2026, 3, 1), TL(0)));
        Assert.Equal(TL(500), new DebtIncrease(Guid.NewGuid(), debt, D(2026, 3, 1), TL(500)).Amount);
    }
}
