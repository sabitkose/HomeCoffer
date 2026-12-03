using HomeCoffer.App.ViewModels;
using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;

namespace HomeCoffer.App.Tests;

/// <summary>Debts screen on 10 June 2026 (fixture clock).</summary>
public sealed class DebtsTests : EditorFixture
{
    private static readonly TimeProvider June10 = new FixedTime(new DateTimeOffset(2026, 6, 10, 12, 0, 0, TimeSpan.Zero));

    private DebtsViewModel NewDebts() => new(Store, June10);

    private Card AddEveryday()
    {
        var card = new Card(CardId.New(), "Everyday card", Try, 15, new Money(12000, Try), new BudgetMonth(2026, 6))
        {
            CreditLimit = new Money(100000, Try), FutureInstallments = new Money(20000, Try), InterestRate = 4.25m,
        };
        Store.AddCard(card, new Statement(card.Id, new BudgetMonth(2026, 6), new Money(14500, Try), new Money(4350, Try)));
        return card;
    }

    [Fact]
    public void Without_cards_the_screen_says_so()
    {
        var debts = NewDebts();

        Assert.True(debts.HasNoCards);
        Assert.Empty(debts.Cards);
    }

    [Fact]
    public void A_card_box_shows_statement_minimum_due_date_and_limit_usage()
    {
        AddEveryday();

        var box = Assert.Single(NewDebts().Cards);

        Assert.Equal("Everyday card", box.Name);
        Assert.Contains("14", box.CurrentStatementText, StringComparison.Ordinal);
        Assert.NotNull(box.MinimumText);
        Assert.Contains("15", box.DueDateText, StringComparison.Ordinal);
        Assert.Contains("35", box.LimitText!, StringComparison.Ordinal); // (14500 + 20000) / 100000
        Assert.NotNull(box.InterestText);
        Assert.Null(box.CarryOverText);
    }

    [Fact]
    public void A_partial_payment_last_month_shows_the_carry_over_warning()
    {
        var card = AddEveryday();
        Store.AddEntry(card.Id, new BudgetMonth(2026, 6), new Money(5000, Try), new DateOnly(2026, 6, 9));

        var box = Assert.Single(NewDebts().Cards);

        Assert.NotNull(box.CarryOverText); // July is now the current statement month
        Assert.Contains("12", box.CurrentStatementText, StringComparison.Ordinal); // not entered, estimate 12,000
    }

    [Fact]
    public void Closed_cards_leave_the_list()
    {
        var card = AddEveryday();
        Store.CloseCard(card.Id, new BudgetMonth(2026, 6));

        Assert.Empty(NewDebts().Cards);
    }

    [Fact]
    public void Adding_a_card_through_the_dialog_saves_it_with_its_first_statement()
    {
        var debts = NewDebts();
        debts.AddCardCommand.Execute(null);
        var editor = debts.Editor!;

        editor.Name = "Everyday card";
        editor.DueDayText = "15";
        editor.EstimateText = "12000";
        editor.StatementText = "14500";
        Assert.True(editor.CanSave);
        editor.SaveCommand.Execute(null);

        Assert.Null(debts.Editor);
        var card = Assert.Single(Store.LoadCards());
        Assert.Equal(new BudgetMonth(2026, 6), card.StartMonth); // due 15 June is still ahead on 10 June
        Assert.Equal(new Money(14500, Try), Store.StatementOf(card.Id, card.StartMonth)!.Amount);
        Assert.Single(debts.Cards);
    }

    [Fact]
    public void A_card_rarely_used_can_be_added_with_zero_estimate_and_zero_statement()
    {
        var debts = NewDebts();
        debts.AddCardCommand.Execute(null);
        var editor = debts.Editor!;

        editor.Name = "Spare card";
        editor.DueDayText = "15";
        editor.EstimateText = "0";
        editor.StatementText = "0";
        Assert.True(editor.CanSave);
        editor.SaveCommand.Execute(null);

        var card = Assert.Single(Store.LoadCards());
        Assert.True(card.EstimatedStatement.IsZero);
        Assert.True(Store.StatementOf(card.Id, card.StartMonth)!.Amount.IsZero);
    }

    [Fact]
    public void The_dialog_shows_errors_under_fields_and_blocks_saving()
    {
        var debts = NewDebts();
        debts.AddCardCommand.Execute(null);
        var editor = debts.Editor!;

        editor.Name = "Everyday card";
        editor.DueDayText = "40";
        editor.EstimateText = "abc";
        editor.StatementText = "100";
        editor.MinimumText = "200";

        Assert.NotNull(editor.DueDayError);
        Assert.NotNull(editor.EstimateError);
        Assert.NotNull(editor.MinimumError);
        Assert.False(editor.CanSave);
    }

    [Fact]
    public void Editing_keeps_the_statement_fields_hidden_and_saves_changes()
    {
        var card = AddEveryday();
        var debts = NewDebts();
        debts.EditCard(card.Id);
        var editor = debts.Editor!;

        Assert.False(editor.ShowsStatement);
        editor.Name = "Everyday card Gold";
        editor.SaveCommand.Execute(null);

        Assert.Equal("Everyday card Gold", Store.LoadCard(card.Id).Name);
    }

    [Fact]
    public void A_card_with_payments_is_closed_not_deleted_and_its_currency_is_locked()
    {
        var card = AddEveryday();
        Store.AddEntry(card.Id, new BudgetMonth(2026, 6), new Money(14500, Try), new DateOnly(2026, 6, 9));
        var debts = NewDebts();
        debts.EditCard(card.Id);
        var editor = debts.Editor!;

        Assert.True(editor.IsCurrencyLocked);
        Assert.True(editor.ShowsCloseButton);
        Assert.False(editor.ShowsDeleteButton);
        editor.CloseCardCommand.Execute(null);
        editor.ConfirmCloseCommand.Execute(null);

        Assert.Equal(new BudgetMonth(2026, 6), Store.LoadCard(card.Id).ClosedMonth);
        Assert.Empty(debts.Cards);
    }

    [Fact]
    public void A_card_without_payments_can_be_deleted()
    {
        var card = AddEveryday();
        var debts = NewDebts();
        debts.EditCard(card.Id);

        debts.Editor!.DeleteCommand.Execute(null);
        debts.Editor!.ConfirmDeleteCommand.Execute(null);

        Assert.Empty(Store.LoadCards());
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
