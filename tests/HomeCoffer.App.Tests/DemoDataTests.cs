using HomeCoffer.App.Demo;
using HomeCoffer.Data;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Loans;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Snapshots;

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

    [Fact]
    public void The_demo_budget_has_a_gold_account_with_a_purchase_and_a_value()
    {
        using var database = BudgetDatabase.OpenInMemory();
        var today = new DateOnly(2026, 6, 10);
        var store = new BudgetStore(database, TimeProvider.System);

        DemoData.Seed(store, today);

        var state = Assert.Single(store.LoadAssetStates(), s => s.Asset.Kind == AssetKind.Metal);
        var lira = Currency.Parse("TRY");
        Assert.Equal(lira, state.Asset.CostCurrency);
        var position = AssetLedger.Position(state);
        Assert.Equal(25m, position.Quantity);
        Assert.Equal(new Money(77500, lira), position.Cost);
        Assert.Equal(new Money(90000, lira), position.CurrentValue!.Amount);
        Assert.Equal(store.Calendar.RangeOf(store.Calendar.MonthOf(today).Previous()).Start, position.CurrentValue.Date);
        Assert.Equal(store.Calendar.RangeOf(store.Calendar.YearOf(today).First).Start, Assert.Single(state.Trades).Date);
        Assert.Null(AssetLedger.Problem(state, today));
    }

    /// <summary>The months of the budget year before the current one.</summary>
    private static int MonthsBeforeToday(BudgetStore store, DateOnly today) =>
        store.Calendar.YearOf(today).First.MonthsUntil(store.Calendar.MonthOf(today));

    [Fact]
    public void The_demo_budget_has_cash_a_bank_account_and_two_snapshots()
    {
        using var database = BudgetDatabase.OpenInMemory();
        var today = new DateOnly(2026, 6, 10);
        var store = new BudgetStore(database, TimeProvider.System);

        DemoData.Seed(store, today);

        var lira = Currency.Parse("TRY");
        var balances = store.LoadAssetStates().Where(s => s.Asset.Kind.IsBalance()).Select(s => s.Asset).ToArray();
        Assert.Equal([AssetKind.Cash, AssetKind.BankAccount], balances.Select(a => a.Kind));
        Assert.All(balances, a => Assert.Equal(lira, a.HeldCurrency));
        Assert.Equal(lira, store.MainCurrency);
        Assert.Equal([ValuationUnit.Of(lira), ValuationUnit.Usd, ValuationUnit.GoldGram], store.ValuationUnits);

        var month = store.Calendar.MonthOf(today);
        var snapshots = store.LoadSnapshots();
        Assert.Equal([store.Calendar.RangeOf(month.Previous()).Start, store.Calendar.RangeOf(month).Start], snapshots.Select(s => s.Date));
        Assert.All(snapshots, s =>
        {
            Assert.Equal(3, s.Accounts.Count);
            Assert.Contains(s.Lines, l => l.Source == DebtSource.Loan);
            Assert.NotNull(SnapshotValuation.In(s, ValuationUnit.Usd, store.LoadAssetStates().ToDictionary(a => a.Asset.Id, a => a.Asset)));
        });
    }
}
