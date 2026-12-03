using HomeCoffer.App.Demo;
using HomeCoffer.App.ViewModels;
using HomeCoffer.Data;
using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;

namespace HomeCoffer.App.Tests;

public sealed class ShellTests : EditorFixture
{
    [Fact]
    public void The_shell_starts_on_payment_tracking_and_switches_screens()
    {
        var shell = new ShellViewModel(Store, TimeProvider.System);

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
        shell.PaymentTracking.AddItem(Domain.Tracking.ItemKind.Expense);

        shell.ShowDebtsCommand.Execute(null);

        Assert.Same(shell.PaymentTracking, shell.Current);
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
}
