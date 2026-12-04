using HomeCoffer.App.Demo;
using HomeCoffer.Data;
using HomeCoffer.Domain.Loans;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;

namespace HomeCoffer.App.Tests;

public sealed class DemoDataTests
{
    [Fact]
    public void The_demo_budget_has_a_home_loan_paid_up_to_last_month()
    {
        using var database = BudgetDatabase.OpenInMemory();
        var today = new DateOnly(2026, 6, 10);
        var store = new BudgetStore(database, TimeProvider.System);

        DemoData.Seed(store, today);

        var state = Assert.Single(store.LoadLoanStates());
        Assert.Equal(MonthsBeforeToday(store, today), state.Records.Count);
        Assert.Equal(PrincipalSource.Instalment, state.LatestPrincipal.Source);
        Assert.Equal(new Money(1187000, Currency.Parse("TRY")), state.LatestPrincipal.Amount);
        Assert.False(store.IsEmpty);
    }

    /// <summary>The months of the budget year before the current one.</summary>
    private static int MonthsBeforeToday(BudgetStore store, DateOnly today) =>
        store.Calendar.YearOf(today).First.MonthsUntil(store.Calendar.MonthOf(today));
}
