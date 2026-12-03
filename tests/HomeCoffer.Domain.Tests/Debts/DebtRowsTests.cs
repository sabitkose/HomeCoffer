using HomeCoffer.Domain.Debts;
using HomeCoffer.Domain.Periods;
using static HomeCoffer.Domain.Tests.Debts.DebtFixture;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Debts;

public sealed class DebtRowsTests
{
    private static readonly BudgetYear Year2026 = new(2026, 1);

    [Fact]
    public void Debts_and_receivables_go_to_their_own_subgroup_in_the_given_order()
    {
        var debt = NewDebt(total: 12000, monthly: 5000, day: 15);
        var receivable = NewDebt(total: 8000, due: D(2026, 9, 20), direction: DebtDirection.Receivable);

        var sections = DebtRows.Build(Year2026, [DebtState.Of(debt, [], []), DebtState.Of(receivable, [], [])], D(2026, 1, 1), Calendar);

        Assert.Equal(debt, Assert.Single(sections.Debts).Debt);
        Assert.Equal(receivable, Assert.Single(sections.Receivables).Debt);
        Assert.Equal(12, sections.Debts[0].Cells.Count);
        Assert.Equal(TL(12000), sections.Debts[0].AnnualTotal);
        Assert.False(sections.IsEmpty);
    }

    [Fact]
    public void A_record_with_nothing_in_the_year_is_hidden_unless_show_all_is_on()
    {
        var states = new[] { DebtState.Of(NewDebt(), [], []) }; // no plan, no payment

        Assert.True(DebtRows.Build(Year2026, states, D(2026, 1, 1), Calendar).IsEmpty);
        Assert.Single(DebtRows.Build(Year2026, states, D(2026, 1, 1), Calendar, showAll: true).Debts);
    }

    [Fact]
    public void Past_payments_of_a_closed_record_stay_visible()
    {
        var debt = NewDebt(total: 12000);
        var state = DebtState.Of(debt, [], [Paid(debt, M(2026, 3), TL(12000))]);

        var row = Assert.Single(DebtRows.Build(Year2026, [state], D(2026, 6, 1), Calendar).Debts);

        Assert.Equal(TL(12000), row.AnnualTotal);
    }
}
