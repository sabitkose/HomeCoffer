using HomeCoffer.Domain.Debts;
using HomeCoffer.Domain.Tracking;
using static HomeCoffer.Domain.Tests.Debts.DebtFixture;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Debts;

/// <summary>Brother: 12,000, 5,000 a month on the 15th from January 2026.</summary>
public sealed class DebtEvaluatorTests
{
    private readonly PersonalDebt _debt = NewDebt(total: 12000, monthly: 5000, day: 15);

    private DebtCell Evaluate(int month, DateOnly today, params CellRecord[] records) =>
        DebtEvaluator.Evaluate(DebtState.Of(_debt, [], records), M(2026, month), today, Calendar);

    [Fact]
    public void A_month_is_planned_until_its_payment_day_then_overdue()
    {
        Assert.Equal(CellStatus.Planned, Evaluate(1, D(2026, 1, 15)).Status);
        Assert.Equal(CellStatus.Overdue, Evaluate(1, D(2026, 1, 16)).Status);
        Assert.Equal(TL(5000), Evaluate(1, D(2026, 1, 16)).Planned);
    }

    [Fact]
    public void A_due_date_month_is_overdue_once_the_month_has_ended()
    {
        var debt = NewDebt(total: 8000, due: D(2026, 9, 20));

        var cell = DebtEvaluator.Evaluate(DebtState.Of(debt, [], []), M(2026, 9), D(2026, 10, 1), Calendar);

        Assert.Equal(CellStatus.Overdue, cell.Status);
        Assert.Equal(TL(8000), cell.Effective);
    }

    [Fact]
    public void Paying_less_than_the_plan_is_an_adverse_deviation_but_more_is_not()
    {
        var less = Evaluate(1, D(2026, 6, 1), Paid(_debt, M(2026, 1), TL(3000), plan: TL(5000)));
        var more = Evaluate(1, D(2026, 6, 1), Paid(_debt, M(2026, 1), TL(6000), plan: TL(5000)));

        Assert.Equal(CellStatus.Realized, less.Status);
        Assert.True(less.AdverseDeviation);
        Assert.Equal(TL(-2000), less.Deviation);
        Assert.Equal(TL(3000), less.Effective);
        Assert.False(more.AdverseDeviation);
    }

    [Fact]
    public void A_month_without_a_plan_is_empty()
    {
        var cell = Evaluate(4, D(2026, 1, 1)); // 5,000 + 5,000 + 2,000 end in March

        Assert.Equal(CellStatus.Empty, cell.Status);
        Assert.Null(cell.Planned);
        Assert.Equal(TL(0), cell.Effective);
    }

    [Fact]
    public void The_overdue_amount_sums_the_plans_of_overdue_months()
    {
        var state = DebtState.Of(_debt, [], []);

        Assert.Equal(TL(10000), DebtEvaluator.OverdueAmount(state, D(2026, 2, 20), Calendar));
        Assert.Equal(TL(0), DebtEvaluator.OverdueAmount(state, D(2026, 1, 10), Calendar));
    }
}
