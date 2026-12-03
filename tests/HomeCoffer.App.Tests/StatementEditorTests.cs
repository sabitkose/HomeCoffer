using HomeCoffer.App.ViewModels;
using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;

namespace HomeCoffer.App.Tests;

public sealed class StatementEditorTests : EditorFixture
{
    private readonly Card _card;
    private readonly DebtsViewModel _debts;

    public StatementEditorTests()
    {
        _card = new Card(CardId.New(), "Everyday card", Try, 15, new Money(12000, Try), new BudgetMonth(2026, 6));
        Store.AddCard(_card, new Statement(_card.Id, new BudgetMonth(2026, 6), new Money(14500, Try)));
        _debts = new DebtsViewModel(Store, new FixedTime(new DateTimeOffset(2026, 6, 10, 12, 0, 0, TimeSpan.Zero)));
    }

    [Fact]
    public void The_dialog_opens_on_the_first_unpaid_month_with_its_current_statement()
    {
        _debts.Cards[0].UpdateStatementCommand.Execute(null);
        var editor = _debts.StatementEditor!;

        Assert.Equal(new BudgetMonth(2026, 6), editor.SelectedMonth.Month);
        Assert.Equal(new BudgetMonth(2026, 6), editor.MonthOptions[0].Month);
        Assert.Contains("14500", editor.AmountText.Replace(".", "", StringComparison.Ordinal).Replace(",", "", StringComparison.Ordinal), StringComparison.Ordinal);
    }

    [Fact]
    public void Paid_months_are_not_offered()
    {
        Store.AddEntry(_card.Id, new BudgetMonth(2026, 6), new Money(14500, Try), new DateOnly(2026, 6, 9));

        _debts.UpdateStatement(_card.Id);

        Assert.Equal(new BudgetMonth(2026, 7), _debts.StatementEditor!.SelectedMonth.Month);
        Assert.DoesNotContain(_debts.StatementEditor.MonthOptions, o => o.Month == new BudgetMonth(2026, 6));
    }

    [Fact]
    public void Saving_writes_the_statement_and_refreshes_the_box()
    {
        _debts.UpdateStatement(_card.Id);
        var editor = _debts.StatementEditor!;
        editor.SelectedMonth = editor.MonthOptions.Single(o => o.Month == new BudgetMonth(2026, 7));
        editor.AmountText = "9000";
        editor.MinimumText = "900";

        editor.SaveCommand.Execute(null);

        Assert.Null(_debts.StatementEditor);
        Assert.Equal(new Statement(_card.Id, new BudgetMonth(2026, 7), new Money(9000, Try), new Money(900, Try)),
            Store.StatementOf(_card.Id, new BudgetMonth(2026, 7)));
    }

    [Fact]
    public void A_minimum_above_the_statement_blocks_saving()
    {
        _debts.UpdateStatement(_card.Id);
        var editor = _debts.StatementEditor!;
        editor.AmountText = "100";
        editor.MinimumText = "200";

        Assert.NotNull(editor.MinimumError);
        Assert.False(editor.CanSave);
    }

    [Fact]
    public void A_zero_statement_can_be_saved_and_a_negative_one_cannot()
    {
        _debts.UpdateStatement(_card.Id);
        var editor = _debts.StatementEditor!;
        editor.AmountText = "-1";
        Assert.NotNull(editor.AmountError);
        Assert.False(editor.CanSave);

        editor.AmountText = "0";
        Assert.Null(editor.AmountError);
        editor.SaveCommand.Execute(null);

        Assert.True(Store.StatementOf(_card.Id, new BudgetMonth(2026, 6))!.Amount.IsZero);
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
