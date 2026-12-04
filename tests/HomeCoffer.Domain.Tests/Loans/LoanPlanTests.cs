using HomeCoffer.Domain.Loans;
using static HomeCoffer.Domain.Tests.Loans.LoanFixture;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Loans;

public sealed class LoanPlanTests
{
    [Fact]
    public void Monthly_instalments_fall_on_the_payment_day_or_the_last_day_of_shorter_months()
    {
        var loan = NewLoan();
        var state = State(loan, [Segment(loan, D(2026, 1, 31), count: 3, day: 31)]);

        var instalments = Instalments(state);

        Assert.Equal([D(2026, 1, 31), D(2026, 2, 28), D(2026, 3, 31)], instalments.Select(i => i.Date));
        Assert.Equal([M(2026, 1), M(2026, 2), M(2026, 3)], instalments.Select(i => i.Month));
        Assert.All(instalments, i => Assert.Equal(TL(25000), i.Amount));
    }

    [Theory]
    [InlineData(LoanFrequency.Weekly, 7)]
    [InlineData(LoanFrequency.Biweekly, 14)]
    public void Weekly_and_biweekly_instalments_repeat_from_the_start_date(LoanFrequency frequency, int days)
    {
        var loan = NewLoan();
        var state = State(loan, [Segment(loan, D(2026, 1, 5), amount: 500, count: 3, frequency: frequency)]);

        Assert.Equal([D(2026, 1, 5), D(2026, 1, 5).AddDays(days), D(2026, 1, 5).AddDays(2 * days)],
            Instalments(state).Select(i => i.Date));
    }

    [Fact]
    public void A_grace_period_has_no_plan_before_the_first_instalment()
    {
        var loan = NewLoan();
        var state = State(loan, [Segment(loan, D(2026, 9, 10), count: 2)]);
        var instalments = Instalments(state);

        Assert.Null(LoanPlan.PlanOf(instalments, M(2026, 6), Try));
        Assert.Equal(TL(25000), LoanPlan.PlanOf(instalments, M(2026, 9), Try));
    }

    [Fact]
    public void The_plan_of_a_month_adds_up_its_instalments()
    {
        var loan = NewLoan();
        var state = State(loan, [Segment(loan, D(2026, 1, 1), amount: 500, count: 6, frequency: LoanFrequency.Weekly)]);

        Assert.Equal(TL(2500), LoanPlan.PlanOf(Instalments(state), M(2026, 1), Try)); // 1, 8, 15, 22, 29 January
        Assert.Equal(TL(500), LoanPlan.PlanOf(Instalments(state), M(2026, 2), Try));
    }

    [Fact]
    public void A_later_segment_cuts_the_earlier_one_where_it_starts()
    {
        var loan = NewLoan();
        var change = Segment(loan, D(2026, 4, 10), amount: 20000, count: 2, source: SegmentSource.Change);
        var state = State(loan, [change, Segment(loan, D(2026, 1, 10), count: 60)]);

        var instalments = Instalments(state);

        Assert.Equal([25000m, 25000m, 25000m, 20000m, 20000m], instalments.Select(i => i.Amount.Amount));
        Assert.Equal(D(2026, 5, 10), instalments[^1].Date);
    }

    [Fact]
    public void A_segment_starting_with_the_latest_one_replaces_it()
    {
        var loan = NewLoan();
        var first = Segment(loan, D(2026, 4, 10), amount: 20000, count: 2, source: SegmentSource.Change);
        var second = Segment(loan, D(2026, 4, 10), amount: 18000, count: 1, source: SegmentSource.Change);
        var state = State(loan, [Segment(loan, D(2026, 1, 10), count: 60), first, second]);

        Assert.Equal([25000m, 25000m, 25000m, 18000m], Instalments(state).Select(i => i.Amount.Amount));
        Assert.Same(second, state.Segments[^1]);
    }

    [Fact]
    public void A_payoff_drops_the_instalments_after_its_date_and_closes_the_loan()
    {
        var loan = NewLoan();
        var payoff = new LoanPayment(Guid.NewGuid(), loan.Id, LoanPaymentKind.Payoff, D(2026, 3, 20), TL(200000));
        var state = State(loan, payments: [payoff]);

        var instalments = Instalments(state);

        Assert.Equal(3, instalments.Count);
        Assert.True(LoanPlan.IsClosed(state, instalments));
        Assert.Equal((D(2026, 3, 20), true), LoanPlan.ClosedOn(state, instalments));
        Assert.Null(LoanPlan.Next(state, instalments));
    }

    [Fact]
    public void Realizing_every_planned_month_closes_the_loan_and_undoing_one_reopens_it()
    {
        var loan = NewLoan();
        var segment = Segment(loan, D(2026, 1, 10), count: 2);
        var paid = State(loan, [segment], records: [Paid(loan, M(2026, 1), TL(25000)), Paid(loan, M(2026, 2), TL(25000))]);
        var reopened = State(loan, [segment], records: [Paid(loan, M(2026, 1), TL(25000))]);

        Assert.True(LoanPlan.IsClosed(paid, Instalments(paid)));
        Assert.Equal((D(2026, 2, 10), false), LoanPlan.ClosedOn(paid, Instalments(paid)));
        Assert.False(LoanPlan.IsClosed(reopened, Instalments(reopened)));
        Assert.Equal(D(2026, 2, 10), LoanPlan.Next(reopened, Instalments(reopened))!.Date);
    }

    [Fact]
    public void Progress_counts_down_the_unrealized_instalments_from_the_total()
    {
        var loan = NewLoan() with { TotalInstalments = 120 };
        var state = State(loan, records: [Paid(loan, M(2026, 1), TL(25000))]);

        Assert.Equal(11, LoanPlan.Remaining(state, Instalments(state)));
        Assert.Equal((109, 120), LoanPlan.Progress(state, Instalments(state)));
        Assert.Null(LoanPlan.Progress(State(NewLoan()), Instalments(State(NewLoan()))));
    }

    [Fact]
    public void The_latest_principal_is_by_date_then_by_order()
    {
        var loan = NewLoan();
        var first = Principal(loan, D(2026, 3, 1), 250000, PrincipalSource.Manual);
        var second = Principal(loan, D(2026, 3, 1), 249000, PrincipalSource.Manual);
        var state = State(loan, principals: [second with { Date = D(2026, 3, 1) }, Principal(loan, D(2026, 1, 1), 280000)]);
        var both = State(loan, principals: [Principal(loan, D(2026, 1, 1), 280000), first, second]);

        Assert.Equal(TL(249000), state.LatestPrincipal.Amount);
        Assert.Same(second, both.LatestPrincipal);
    }

    [Fact]
    public void History_and_currency_lock()
    {
        var loan = NewLoan();

        Assert.False(State(loan).HasHistory);
        Assert.False(State(loan).IsCurrencyLocked);
        Assert.True(State(loan, records: [Paid(loan, M(2026, 1), TL(25000))]).HasHistory);
        var manual = State(loan, principals: [Principal(loan, D(2026, 1, 1), 280000), Principal(loan, D(2026, 2, 1), 260000, PrincipalSource.Manual)]);
        Assert.False(manual.HasHistory);
        Assert.True(manual.IsCurrencyLocked);
    }

    [Fact]
    public void Changeable_instalments_are_future_unrealized_and_not_before_the_latest_segment()
    {
        var loan = NewLoan();
        var state = State(loan, [Segment(loan, D(2026, 1, 10)), Segment(loan, D(2026, 8, 10), amount: 20000, count: 5, source: SegmentSource.Change)],
            records: [Paid(loan, M(2026, 9), TL(20000))]);

        var dates = LoanPlan.ChangeableFrom(state, Instalments(state), D(2026, 6, 10)).Select(i => i.Date);

        Assert.Equal([D(2026, 8, 10), D(2026, 10, 10), D(2026, 11, 10), D(2026, 12, 10)], dates);
    }

    [Fact]
    public void Helpers_find_instalments_around_a_date()
    {
        var loan = NewLoan();
        var state = State(loan, [Segment(loan, D(2026, 1, 10)), Segment(loan, D(2026, 4, 10), amount: 20000, count: 5, source: SegmentSource.Change)]);
        var instalments = Instalments(state);

        Assert.Equal(D(2026, 4, 10), LoanPlan.FirstAfter(instalments, D(2026, 3, 10))!.Date);
        Assert.Equal(5, LoanPlan.CountFrom(instalments, D(2026, 4, 10)));
        Assert.Equal(TL(25000), LoanPlan.SegmentAt(state, D(2026, 4, 9)).Amount);
        Assert.Equal(TL(20000), LoanPlan.SegmentAt(state, D(2026, 4, 10)).Amount);
        Assert.Equal(TL(25000), LoanPlan.SegmentAt(state, D(2025, 1, 1)).Amount);
    }

    [Fact]
    public void A_state_needs_a_segment_and_a_principal()
    {
        var loan = NewLoan();

        Assert.Throws<ArgumentException>(() => LoanState.Of(loan, [], [Principal(loan, D(2026, 1, 1), 1)], [], []));
        Assert.Throws<ArgumentException>(() => LoanState.Of(loan, [Segment(loan, D(2026, 1, 10))], [], [], []));
    }

    [Fact]
    public void Rows_of_other_loans_are_ignored()
    {
        var loan = NewLoan();
        var other = NewLoan("Car loan");

        var state = State(loan,
            segments: [Segment(loan, D(2026, 1, 10)), Segment(other, D(2026, 2, 10), source: SegmentSource.Change)],
            records: [Paid(other, M(2026, 1), TL(25000))]);

        Assert.Single(state.Segments);
        Assert.Empty(state.Records);
    }
}
