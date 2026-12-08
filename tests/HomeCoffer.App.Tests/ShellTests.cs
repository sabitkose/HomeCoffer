using HomeCoffer.App.Demo;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.App.ViewModels;
using HomeCoffer.Data;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Debts;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;

namespace HomeCoffer.App.Tests;

public sealed class ShellTests : EditorFixture
{
    [Fact]
    public void The_shell_starts_on_the_dashboard_and_switches_screens()
    {
        var shell = new ShellViewModel(Store, TimeProvider.System);

        Assert.Same(shell.Dashboard, shell.Current);
        Assert.True(shell.IsDashboardSelected);
        shell.ShowPaymentTrackingCommand.Execute(null);
        Assert.Same(shell.PaymentTracking, shell.Current);
        Assert.True(shell.IsPaymentTrackingSelected);
        shell.ShowDebtsCommand.Execute(null);
        Assert.Same(shell.Debts, shell.Current);
        Assert.True(shell.IsDebtsSelected);
    }

    [Fact]
    public void A_card_added_on_debts_appears_in_the_grid_when_switching_back()
    {
        var shell = new ShellViewModel(Store, TimeProvider.System);
        shell.ShowDebtsCommand.Execute(null);
        var card = new Card(CardId.New(), "Everyday card", Try, 15, new Money(12000, Try), new BudgetMonth(2026, 1));
        Store.AddCard(card, new Statement(card.Id, new BudgetMonth(2026, 1), new Money(100, Try)));

        shell.ShowPaymentTrackingCommand.Execute(null);
        shell.PaymentTracking.SelectedYear = new BudgetYear(2026, 1);

        Assert.Contains(shell.PaymentTracking.Rows, r => r is LineRowViewModel { Label: "Everyday card" });
    }

    [Fact]
    public void Opening_a_card_row_header_shows_debts()
    {
        var card = new Card(CardId.New(), "Everyday card", Try, 15, new Money(12000, Try), new BudgetMonth(2026, 1));
        Store.AddCard(card, new Statement(card.Id, new BudgetMonth(2026, 1), new Money(100, Try)));
        var shell = new ShellViewModel(Store, TimeProvider.System);
        shell.PaymentTracking.SelectedYear = new BudgetYear(2026, 1);

        shell.PaymentTracking.Rows.OfType<LineRowViewModel>().Single(r => r.Label == "Everyday card").EditCommand!.Execute(null);

        Assert.Same(shell.Debts, shell.Current);
    }

    [Fact]
    public void Switching_is_ignored_while_a_dialog_is_open()
    {
        var shell = new ShellViewModel(Store, TimeProvider.System);
        shell.ShowPaymentTrackingCommand.Execute(null);
        shell.PaymentTracking.AddItem(Domain.Tracking.ItemKind.Expense);

        shell.ShowDebtsCommand.Execute(null);

        Assert.Same(shell.PaymentTracking, shell.Current);
    }

    [Fact]
    public void Ctrl_4_shows_the_assets_screen_refreshed()
    {
        var shell = new ShellViewModel(Store, Time);
        Store.AddAsset(new Asset(AssetId.New(), "Gold", AssetKind.Metal, null, Try, new StartPosition(20, 60000, new DateOnly(2025, 6, 1))));

        shell.ShowAssetsCommand.Execute(null);

        Assert.Same(shell.Assets, shell.Current);
        Assert.True(shell.IsAssetsSelected);
        Assert.False(shell.IsDebtsSelected);
        Assert.False(shell.IsPaymentTrackingSelected);
        Assert.Single(shell.Assets.Groups);
    }

    [Fact]
    public void Opening_an_asset_row_header_shows_assets()
    {
        var gold = new Asset(AssetId.New(), "Gold", AssetKind.Metal, null, Try, new StartPosition(20, 60000, new DateOnly(2025, 6, 1)));
        Store.AddAsset(gold);
        Store.AddTrade(new AssetTrade(Guid.NewGuid(), gold.Id, TradeKind.Buy, new DateOnly(2026, 3, 5), 1, new Money(3000, Try)));
        var shell = new ShellViewModel(Store, Time);

        shell.PaymentTracking.Rows.OfType<LineRowViewModel>().Single(r => r.Label == "Gold").EditCommand!.Execute(null);

        Assert.Same(shell.Assets, shell.Current);
    }

    [Fact]
    public void Switching_is_ignored_while_an_asset_dialog_is_open()
    {
        var shell = new ShellViewModel(Store, Time);
        shell.ShowAssetsCommand.Execute(null);
        shell.Assets.AddAssetCommand.Execute(null);

        shell.ShowPaymentTrackingCommand.Execute(null);

        Assert.Same(shell.Assets, shell.Current);
    }

    [Fact]
    public void Demo_data_includes_a_card_with_payments()
    {
        using var database = BudgetDatabase.OpenInMemory();
        var store = new BudgetStore(database, TimeProvider.System);

        DemoData.Seed(store, new DateOnly(2026, 6, 10));

        var card = Assert.Single(store.LoadCards());
        Assert.True(store.HasRealizedCells(card.Id));
    }

    private PersonalDebt AddBrother(Money? monthly = null)
    {
        var debt = new PersonalDebt(PersonalDebtId.New(), DebtDirection.Debt, "Brother", Try, new Money(12000, Try), new Money(12000, Try),
            new BudgetMonth(2026, 6)) { MonthlyAmount = monthly, PaymentDay = monthly is null ? null : 15 };
        Store.AddDebt(debt);
        return debt;
    }

    [Fact]
    public void A_payment_on_debts_shows_in_the_grid_when_switching_back()
    {
        var debt = AddBrother();
        var shell = new ShellViewModel(Store, Time);
        shell.ShowDebtsCommand.Execute(null);

        shell.Debts.PayDebt(debt.Id);
        shell.Debts.PaymentEditor!.SaveCommand.Execute(null);
        shell.ShowPaymentTrackingCommand.Execute(null);

        var row = shell.PaymentTracking.Rows.OfType<LineRowViewModel>().Single(r => r.Label == "Brother");
        Assert.True(row.Cells[5].IsRealized);
    }

    [Fact]
    public void A_payment_in_the_grid_shows_on_debts_when_switching()
    {
        var debt = AddBrother(new Money(5000, Try));
        var shell = new ShellViewModel(Store, Time);

        shell.PaymentTracking.QuickRealizeDebt(debt.Id, new BudgetMonth(2026, 6));
        shell.ShowDebtsCommand.Execute(null);

        Assert.Equal(DisplayText.Format(Strings.Debt_LeftOfTotal, DisplayText.AmountWithCurrency(new Money(7000, Try)),
            DisplayText.AmountWithCurrency(new Money(12000, Try))), shell.Debts.PersonalDebts[0].LeftText);
    }

    [Fact]
    public void Opening_a_debt_row_header_shows_debts()
    {
        AddBrother(new Money(5000, Try));
        var shell = new ShellViewModel(Store, Time);

        shell.PaymentTracking.Rows.OfType<LineRowViewModel>().Single(r => r.Label == "Brother").EditCommand!.Execute(null);

        Assert.Same(shell.Debts, shell.Current);
    }

    [Fact]
    public void Switching_is_ignored_while_a_debt_dialog_is_open()
    {
        var debt = AddBrother();
        var shell = new ShellViewModel(Store, Time);
        shell.ShowDebtsCommand.Execute(null);
        shell.Debts.PayDebt(debt.Id);

        shell.ShowPaymentTrackingCommand.Execute(null);

        Assert.Same(shell.Debts, shell.Current);
    }

    [Fact]
    public void Demo_data_includes_a_personal_debt_and_a_receivable()
    {
        using var database = BudgetDatabase.OpenInMemory();
        var store = new BudgetStore(database, TimeProvider.System);

        DemoData.Seed(store, new DateOnly(2026, 6, 10));

        var states = store.LoadDebtStates();
        var debt = Assert.Single(states, s => s.Debt.Direction == DebtDirection.Debt);
        var receivable = Assert.Single(states, s => s.Debt.Direction == DebtDirection.Receivable);
        Assert.True(debt.Debt.HasMonthlyPlan);
        Assert.Equal(5, debt.Records.Count); // January–May
        Assert.True(debt.Left.Amount > 0);
        Assert.NotNull(receivable.Debt.DueDate);
        Assert.Empty(receivable.Records);
    }
}
