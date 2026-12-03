using HomeCoffer.Domain.Debts;
using HomeCoffer.Domain.Tracking;
using static HomeCoffer.Domain.Tests.Debts.DebtFixture;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Debts;

public sealed class DebtPlanTests
{
    private static DebtState State(PersonalDebt debt, IEnumerable<CellRecord>? records = null, IEnumerable<DebtIncrease>? increases = null) =>
        DebtState.Of(debt, increases ?? [], records ?? []);

    [Fact]
    public void Left_is_the_start_plus_increases_minus_every_payment()
    {
        var debt = NewDebt(total: 12000);
        var increase = new DebtIncrease(Guid.NewGuid(), debt.Id, D(2026, 2, 1), TL(3000));

        var state = State(debt, [Paid(debt, M(2026, 1), TL(4000)), Paid(debt, M(2025, 12), TL(1000))], [increase]);

        Assert.Equal(TL(15000), state.Total);
        Assert.Equal(TL(5000), state.Paid);
        Assert.Equal(TL(10000), state.Left);
        Assert.False(state.IsClosed);
    }

    [Fact]
    public void Records_and_increases_of_other_lines_are_ignored()
    {
        var debt = NewDebt();
        var other = NewDebt();

        var state = State(debt, [Paid(other, M(2026, 1), TL(4000))], [new DebtIncrease(Guid.NewGuid(), other.Id, D(2026, 1, 1), TL(1))]);

        Assert.Equal(TL(12000), state.Left);
        Assert.Empty(state.Records);
    }

    [Fact]
    public void Nothing_left_closes_the_debt()
    {
        var debt = NewDebt(total: 12000);

        Assert.True(State(debt, [Paid(debt, M(2026, 1), TL(12000))]).IsClosed);
    }

    [Fact]
    public void A_monthly_plan_never_exceeds_what_is_left()
    {
        var state = State(NewDebt(total: 12000, monthly: 5000, day: 15));

        Assert.Equal(TL(5000), DebtPlan.PlanOf(state, M(2026, 1), Calendar));
        Assert.Equal(TL(5000), DebtPlan.PlanOf(state, M(2026, 2), Calendar));
        Assert.Equal(TL(2000), DebtPlan.PlanOf(state, M(2026, 3), Calendar));
        Assert.Null(DebtPlan.PlanOf(state, M(2026, 4), Calendar));
        Assert.Null(DebtPlan.PlanOf(state, M(2025, 12), Calendar)); // before the start month
    }

    [Fact]
    public void A_partial_payment_extends_the_plan_instead_of_carrying_over()
    {
        var debt = NewDebt(total: 12000, monthly: 5000, day: 15);

        var state = State(debt, [Paid(debt, M(2026, 1), TL(3000), plan: TL(5000))]);

        Assert.Equal(TL(9000), state.Left);
        Assert.Equal(TL(5000), DebtPlan.PlanOf(state, M(2026, 2), Calendar));
        Assert.Equal(TL(4000), DebtPlan.PlanOf(state, M(2026, 3), Calendar));
        Assert.Null(DebtPlan.PlanOf(state, M(2026, 4), Calendar));
    }

    [Fact]
    public void Unpaid_earlier_months_take_their_share_first()
    {
        var debt = NewDebt(total: 12000, monthly: 5000, day: 15);

        // March was paid early (5,000); January and February are still unpaid.
        var state = State(debt, [Paid(debt, M(2026, 3), TL(5000), plan: TL(2000))]);

        Assert.Equal(TL(5000), DebtPlan.PlanOf(state, M(2026, 1), Calendar));
        Assert.Equal(TL(2000), DebtPlan.PlanOf(state, M(2026, 2), Calendar));
        Assert.Null(DebtPlan.PlanOf(state, M(2026, 4), Calendar));
    }

    [Fact]
    public void A_due_date_without_a_monthly_plan_plans_everything_left_in_its_month()
    {
        var debt = NewDebt(total: 8000, due: D(2026, 9, 20));

        var state = State(debt, [Paid(debt, M(2026, 2), TL(1000))]);

        Assert.Equal(TL(7000), DebtPlan.PlanOf(state, M(2026, 9), Calendar));
        Assert.Null(DebtPlan.PlanOf(state, M(2026, 8), Calendar));
        Assert.Equal(D(2026, 9, 20), DebtPlan.DueDateIn(debt, M(2026, 9), Calendar));
        Assert.Null(DebtPlan.DueDateIn(debt, M(2026, 8), Calendar));
    }

    [Fact]
    public void A_due_date_before_the_start_month_plans_nothing()
    {
        var state = State(NewDebt(due: D(2025, 12, 1), start: M(2026, 1)));

        Assert.Null(DebtPlan.PlanOf(state, M(2025, 12), Calendar));
        Assert.Null(DebtPlan.NextPlanned(state, Calendar));
    }

    [Fact]
    public void Without_a_plan_or_a_due_date_nothing_is_planned()
    {
        var state = State(NewDebt());

        Assert.Null(DebtPlan.PlanOf(state, M(2026, 1), Calendar));
        Assert.Null(DebtPlan.NextPlanned(state, Calendar));
    }

    [Fact]
    public void A_closed_debt_plans_nothing()
    {
        var debt = NewDebt(total: 12000, monthly: 5000, day: 15);

        var state = State(debt, [Paid(debt, M(2026, 1), TL(12000), plan: TL(5000))]);

        Assert.Null(DebtPlan.PlanOf(state, M(2026, 2), Calendar));
        Assert.Null(DebtPlan.NextPlanned(state, Calendar));
    }

    [Fact]
    public void An_overpaid_debt_is_closed_and_plans_nothing()
    {
        var debt = NewDebt(total: 12000, monthly: 5000, day: 15);

        var state = State(debt, [Paid(debt, M(2026, 1), TL(13000), plan: TL(5000))]);

        Assert.True(state.IsClosed);
        Assert.Null(DebtPlan.PlanOf(state, M(2026, 2), Calendar));
        Assert.Null(DebtPlan.NextPlanned(state, Calendar));
    }

    [Fact]
    public void The_next_planned_month_is_the_earliest_unpaid_month_with_a_plan()
    {
        var debt = NewDebt(total: 12000, monthly: 5000, day: 31);

        var next = DebtPlan.NextPlanned(State(debt, [Paid(debt, M(2026, 1), TL(5000), plan: TL(5000))]), Calendar);

        Assert.Equal(new DebtMonthPlan(M(2026, 2), TL(5000), D(2026, 2, 28)), next);
    }

    [Fact]
    public void The_start_month_is_the_month_of_the_first_payment_day_from_today()
    {
        Assert.Equal(M(2026, 7), DebtPlan.StartMonthFor(5, D(2026, 6, 10), Calendar));
        Assert.Equal(M(2026, 6), DebtPlan.StartMonthFor(15, D(2026, 6, 10), Calendar));
        Assert.Equal(M(2026, 6), DebtPlan.StartMonthFor(null, D(2026, 6, 10), Calendar));
    }
}
