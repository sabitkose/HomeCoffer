using HomeCoffer.Domain.Cards;
using static HomeCoffer.Domain.Tests.Cards.CardFixture;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Cards;

public class CardPlanTests
{
    private static readonly Card Everyday = NewCard();

    [Fact]
    public void No_plan_before_the_start_month_or_after_the_closed_month()
    {
        var closed = Everyday with { ClosedMonth = M(2026, 6) };

        Assert.Null(CardPlan.PlanOf(Everyday, M(2025, 12), null, null));
        Assert.NotNull(CardPlan.PlanOf(closed, M(2026, 6), null, null));
        Assert.Null(CardPlan.PlanOf(closed, M(2026, 7), null, null));
    }

    [Fact]
    public void A_month_with_a_statement_plans_the_statement_and_its_minimum()
    {
        var plan = CardPlan.PlanOf(Everyday, M(2026, 6), new Statement(Everyday.Id, M(2026, 6), TL(14500), TL(4350)), null)!;

        Assert.Equal(TL(14500), plan.Amount);
        Assert.Equal(TL(4350), plan.Minimum);
        Assert.True(plan.CarryOver.IsZero);
    }

    [Fact]
    public void A_month_without_a_statement_plans_the_estimate()
    {
        var plan = CardPlan.PlanOf(Everyday, M(2026, 7), null, null)!;

        Assert.Equal(TL(12000), plan.Amount);
        Assert.Null(plan.Minimum);
        Assert.True(plan.CarryOver.IsZero);
    }

    [Fact]
    public void A_partial_payment_carries_the_unpaid_part_into_the_next_month()
    {
        var june = Paid(Everyday, M(2026, 6), TL(5000), plan: TL(14500));

        var plan = CardPlan.PlanOf(Everyday, M(2026, 7), null, june)!;

        Assert.Equal(TL(9500), plan.CarryOver);
        Assert.Equal(TL(21500), plan.Amount);
    }

    [Fact]
    public void An_actual_statement_replaces_the_carry_over()
    {
        var june = Paid(Everyday, M(2026, 6), TL(5000), plan: TL(14500));

        var plan = CardPlan.PlanOf(Everyday, M(2026, 7), new Statement(Everyday.Id, M(2026, 7), TL(23000)), june)!;

        Assert.Equal(TL(23000), plan.Amount);
        Assert.True(plan.CarryOver.IsZero);
    }

    [Fact]
    public void Paying_in_full_or_more_carries_nothing()
    {
        Assert.True(CardPlan.PlanOf(Everyday, M(2026, 7), null, Paid(Everyday, M(2026, 6), TL(14500), TL(14500)))!.CarryOver.IsZero);
        Assert.True(CardPlan.PlanOf(Everyday, M(2026, 7), null, Paid(Everyday, M(2026, 6), TL(15000), TL(14500)))!.CarryOver.IsZero);
    }

    [Fact]
    public void An_unpaid_previous_month_carries_nothing()
    {
        Assert.True(CardPlan.PlanOf(Everyday, M(2026, 7), null, previous: null)!.CarryOver.IsZero);
    }

    [Fact]
    public void A_previous_record_without_a_plan_carries_nothing()
    {
        Assert.True(CardPlan.PlanOf(Everyday, M(2026, 7), null, Paid(Everyday, M(2026, 6), TL(100), plan: null))!.CarryOver.IsZero);
    }

    [Fact]
    public void December_carries_into_january()
    {
        var december = Paid(Everyday, M(2026, 12), TL(2000), plan: TL(12000));

        Assert.Equal(TL(10000), CardPlan.PlanOf(Everyday, M(2027, 1), null, december)!.CarryOver);
    }

    [Fact]
    public void The_suggested_statement_month_is_the_first_unpaid_month_from_now()
    {
        Assert.Equal(M(2026, 12), CardPlan.SuggestedStatementMonth(Everyday, M(2026, 12), _ => false));
        Assert.Equal(M(2027, 1), CardPlan.SuggestedStatementMonth(Everyday, M(2026, 12), m => m == M(2026, 12)));
        Assert.Equal(M(2027, 3), CardPlan.SuggestedStatementMonth(NewCard(start: M(2027, 3)), M(2026, 12), _ => false));
    }

    [Fact]
    public void Statement_months_are_the_unpaid_active_months_up_to_a_year_ahead()
    {
        var started = NewCard(start: M(2026, 12));
        var closed = started with { ClosedMonth = M(2027, 2) };

        var months = CardPlan.StatementMonths(closed, M(2026, 12), m => m == M(2027, 1));

        Assert.Equal(new[] { M(2026, 12), M(2027, 2) }, months);
        Assert.Equal(13, CardPlan.StatementMonths(started, M(2026, 12), _ => false).Count);
    }

    [Fact]
    public void Statement_months_start_at_the_first_unrealized_month_since_the_start_month()
    {
        var card = NewCard(start: M(2026, 10));

        var months = CardPlan.StatementMonths(card, M(2026, 12), m => m == M(2026, 10));

        Assert.Equal(M(2026, 11), months[0]);
        Assert.Equal(M(2026, 12), months[1]);
        Assert.Equal(M(2027, 12), months[^1]);
        Assert.Equal(14, months.Count);
    }
}
