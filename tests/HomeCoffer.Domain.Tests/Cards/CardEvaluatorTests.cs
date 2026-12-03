using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Tracking;
using static HomeCoffer.Domain.Tests.Cards.CardFixture;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Cards;

public class CardEvaluatorTests
{
    private static readonly Card Everyday = NewCard();

    private static CardCell Eval(Statement? statement, CellRecord? record, CellRecord? previous, DateOnly today) =>
        CardEvaluator.Evaluate(Everyday, M(2026, 6), statement, record, previous, today, Calendar);

    [Fact]
    public void An_unpaid_month_is_planned_until_its_due_date_then_overdue()
    {
        Assert.Equal(CellStatus.Planned, Eval(null, null, null, D(2026, 6, 15)).Status);
        Assert.Equal(CellStatus.Overdue, Eval(null, null, null, D(2026, 6, 16)).Status);
    }

    [Fact]
    public void A_month_outside_the_card_is_empty()
    {
        var cell = CardEvaluator.Evaluate(Everyday, M(2025, 12), null, null, null, D(2025, 12, 1), Calendar);

        Assert.Equal(CellStatus.Empty, cell.Status);
        Assert.True(cell.Effective.IsZero);
    }

    [Fact]
    public void A_month_with_nothing_to_pay_is_empty_even_after_its_due_date()
    {
        var zeroStatement = new Statement(Everyday.Id, M(2026, 6), TL(0));
        Assert.Equal(CellStatus.Empty, Eval(zeroStatement, null, null, D(2026, 6, 20)).Status);

        var unused = NewCard() with { EstimatedStatement = TL(0) };
        var cell = CardEvaluator.Evaluate(unused, M(2026, 6), null, null, null, D(2026, 6, 20), Calendar);
        Assert.Equal(CellStatus.Empty, cell.Status);
        Assert.True(cell.Effective.IsZero);
    }

    [Fact]
    public void A_planned_cell_reports_its_carry_over()
    {
        var may = Paid(Everyday, M(2026, 5), TL(3000), TL(12000));

        var cell = Eval(null, null, may, D(2026, 6, 1));

        Assert.Equal(TL(21000), cell.Planned);
        Assert.Equal(TL(9000), cell.CarryOver);
        Assert.Equal(TL(21000), cell.Effective);
    }

    [Fact]
    public void Paying_less_than_the_plan_is_an_adverse_deviation()
    {
        var statement = new Statement(Everyday.Id, M(2026, 6), TL(14500), TL(4350));
        var record = Paid(Everyday, M(2026, 6), TL(5000), TL(14500));

        var cell = Eval(statement, record, null, D(2026, 6, 20));

        Assert.Equal(CellStatus.Realized, cell.Status);
        Assert.True(cell.AdverseDeviation);
        Assert.Equal(TL(-9500), cell.Deviation);
        Assert.False(cell.BelowMinimum);
        Assert.Equal(TL(4350), cell.Minimum);
    }

    [Fact]
    public void Paying_more_than_the_plan_is_not_adverse()
    {
        var cell = Eval(null, Paid(Everyday, M(2026, 6), TL(13000), TL(12000)), null, D(2026, 6, 20));

        Assert.False(cell.AdverseDeviation);
        Assert.Equal(TL(1000), cell.Deviation);
    }

    [Fact]
    public void Paying_below_the_minimum_is_flagged()
    {
        var statement = new Statement(Everyday.Id, M(2026, 6), TL(14500), TL(4350));

        var cell = Eval(statement, Paid(Everyday, M(2026, 6), TL(4000), TL(14500)), null, D(2026, 6, 20));

        Assert.True(cell.BelowMinimum);
    }
}
