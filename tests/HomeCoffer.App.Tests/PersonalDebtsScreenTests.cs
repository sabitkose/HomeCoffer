using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.App.ViewModels;
using HomeCoffer.Domain.Debts;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;

namespace HomeCoffer.App.Tests;

/// <summary>The Debts screen's PERSONAL DEBTS and RECEIVABLES sections on 10 June 2026.</summary>
public sealed class PersonalDebtsScreenTests : EditorFixture
{
    private static Money TL(decimal amount) => new(amount, Try);

    private static string Text(decimal amount) => DisplayText.AmountWithCurrency(TL(amount));

    private DebtsViewModel NewScreen() => new(Store, Time);

    private PersonalDebt AddBrother(BudgetMonth? start = null)
    {
        var debt = new PersonalDebt(PersonalDebtId.New(), DebtDirection.Debt, "Brother", Try, TL(20000), TL(15000), start ?? new BudgetMonth(2026, 6))
        {
            MonthlyAmount = TL(5000), PaymentDay = 15, Note = "For the car",
        };
        Store.AddDebt(debt);
        return debt;
    }

    [Fact]
    public void Empty_sections_say_so()
    {
        var screen = NewScreen();

        Assert.True(screen.HasNoPersonalDebts);
        Assert.True(screen.HasNoReceivables);
    }

    [Fact]
    public void A_box_shows_what_is_left_the_plan_and_the_note()
    {
        AddBrother();

        var box = Assert.Single(NewScreen().PersonalDebts);

        Assert.Equal("Brother", box.Name);
        Assert.Equal(DisplayText.Format(Strings.Debt_LeftOfTotal, Text(15000), Text(20000)), box.LeftText);
        Assert.Equal(25d, box.PaidPercent);
        Assert.Equal(DisplayText.Format(Strings.Debt_PlanMonthly, Text(5000), DisplayText.Date(new DateOnly(2026, 6, 15))), box.PlanText);
        Assert.Null(box.OverdueText);
        Assert.Equal("For the car", box.Note);
    }

    [Fact]
    public void Overdue_months_show_a_warning()
    {
        AddBrother(start: new BudgetMonth(2026, 4)); // April and May are unpaid

        var box = Assert.Single(NewScreen().PersonalDebts);

        Assert.Equal(DisplayText.Format(Strings.Debt_Overdue, Text(10000)), box.OverdueText);
    }

    [Fact]
    public void Receivables_have_their_own_section_and_closed_records_leave()
    {
        var friend = new PersonalDebt(PersonalDebtId.New(), DebtDirection.Receivable, "Friend", Try, TL(8000), TL(8000), new BudgetMonth(2026, 6))
        {
            DueDate = new DateOnly(2026, 9, 20),
        };
        Store.AddDebt(friend);
        var brother = AddBrother();
        Store.AddEntry(brother.Id, new BudgetMonth(2026, 6), TL(15000), new DateOnly(2026, 6, 10));

        var screen = NewScreen();

        Assert.True(screen.HasNoPersonalDebts);
        var box = Assert.Single(screen.Receivables);
        Assert.Equal(DisplayText.Format(Strings.Debt_DueOn, DisplayText.Date(new DateOnly(2026, 9, 20))), box.PlanText);
    }

    [Fact]
    public void Adding_a_debt_with_a_monthly_plan_starts_at_the_next_payment_day()
    {
        var screen = NewScreen();
        screen.AddDebtCommand.Execute(null);
        var editor = screen.DebtEditor!;

        Assert.Equal(Strings.DebtEditor_TitleNewDebt, editor.Title);
        editor.CounterpartyText = "Brother";
        editor.TotalText = "12000";
        editor.MonthlyText = "5000";
        editor.PaymentDayText = "5";
        editor.SaveCommand.Execute(null);

        Assert.Null(screen.DebtEditor);
        var debt = Assert.Single(Store.LoadDebts());
        Assert.Equal(new BudgetMonth(2026, 7), debt.StartMonth); // 5 June has passed
        Assert.Equal(TL(12000), debt.StartRemaining);
        Assert.Single(screen.PersonalDebts);
    }

    [Fact]
    public void Adding_a_receivable_uses_its_direction()
    {
        var screen = NewScreen();
        screen.AddReceivableCommand.Execute(null);
        var editor = screen.DebtEditor!;

        Assert.Equal(Strings.DebtEditor_PersonReceivable, editor.PersonLabel);
        editor.CounterpartyText = "Friend";
        editor.TotalText = "8000";
        editor.SaveCommand.Execute(null);

        Assert.Equal(DebtDirection.Receivable, Assert.Single(Store.LoadDebts()).Direction);
        Assert.Single(screen.Receivables);
    }

    [Fact]
    public void The_dialog_explains_what_is_wrong()
    {
        var screen = NewScreen();
        screen.AddDebtCommand.Execute(null);
        var editor = screen.DebtEditor!;

        Assert.Null(editor.CounterpartyError); // nothing typed yet
        editor.CounterpartyText = "Brother";
        editor.TotalText = "100";
        editor.StartRemainingText = "150";
        editor.MonthlyText = "50";

        Assert.Equal(Strings.DebtEditor_AboveTotal, editor.StartRemainingError);
        Assert.Equal(Strings.CardEditor_Required, editor.PaymentDayError);
        Assert.False(editor.CanSave);
        editor.TotalText = "abc";
        Assert.Equal(Strings.CardEditor_NotANumber, editor.TotalError);
    }

    [Fact]
    public void A_debt_with_payments_keeps_its_currency_cannot_be_deleted_and_needs_at_least_what_was_paid()
    {
        var brother = AddBrother();
        Store.AddEntry(brother.Id, new BudgetMonth(2026, 6), TL(5000), new DateOnly(2026, 6, 10));
        var screen = NewScreen();

        screen.EditDebt(brother.Id);
        var editor = screen.DebtEditor!;
        editor.StartRemainingText = "4000";

        Assert.True(editor.IsCurrencyLocked);
        Assert.False(editor.ShowsDeleteButton);
        Assert.True(editor.ShowsDeleteBlocked);
        Assert.Equal(DisplayText.Format(Strings.DebtEditor_BelowPaid, Text(5000)), editor.StartRemainingError);
        Assert.False(editor.CanSave);
    }

    [Fact]
    public void Changing_the_monthly_plan_restarts_it_from_the_next_payment_day()
    {
        var brother = AddBrother(start: new BudgetMonth(2026, 1));
        var screen = NewScreen();

        screen.EditDebt(brother.Id);
        screen.DebtEditor!.MonthlyText = "4000";
        screen.DebtEditor.SaveCommand.Execute(null);

        Assert.Equal(new BudgetMonth(2026, 6), Store.LoadDebt(brother.Id).StartMonth);
        Assert.Equal(TL(4000), Store.LoadDebt(brother.Id).MonthlyAmount);
    }

    [Fact]
    public void Editing_only_the_note_keeps_the_start_month()
    {
        var brother = AddBrother(start: new BudgetMonth(2026, 1));
        var screen = NewScreen();

        screen.EditDebt(brother.Id);
        screen.DebtEditor!.NoteText = "Car";
        screen.DebtEditor.SaveCommand.Execute(null);

        Assert.Equal(brother with { Note = "Car" }, Store.LoadDebt(brother.Id));
    }

    [Fact]
    public void A_debt_without_payments_can_be_deleted_after_confirming()
    {
        var brother = AddBrother();
        var screen = NewScreen();
        screen.EditDebt(brother.Id);
        var editor = screen.DebtEditor!;

        editor.DeleteCommand.Execute(null);
        Assert.True(editor.ConfirmingDelete);
        editor.ConfirmDeleteCommand.Execute(null);

        Assert.Empty(Store.LoadDebts());
        Assert.Null(screen.DebtEditor);
        Assert.True(screen.HasNoPersonalDebts);
    }

    [Fact]
    public void Increases_are_listed_and_can_be_deleted_unless_already_paid()
    {
        var brother = AddBrother();
        Store.AddDebtIncrease(new DebtIncrease(Guid.NewGuid(), brother.Id, new DateOnly(2026, 6, 1), TL(1000)));
        Store.AddDebtIncrease(new DebtIncrease(Guid.NewGuid(), brother.Id, new DateOnly(2026, 6, 2), TL(2000)));
        Store.AddEntry(brother.Id, new BudgetMonth(2026, 6), TL(16500), new DateOnly(2026, 6, 10)); // 1,500 left
        var screen = NewScreen();
        screen.EditDebt(brother.Id);
        var editor = screen.DebtEditor!;

        Assert.Equal(2, editor.Increases.Count);
        var count = editor.Increases.Count;
        editor.Increases[0].Deletion.AskCommand.Execute(null);
        editor.Increases[0].Deletion.KeepCommand.Execute(null);
        editor.Increases[0].Deletion.ConfirmCommand.Execute(null); // kept: nothing is deleted
        Assert.Equal(count, editor.Increases.Count);
        editor.Increases[0].Deletion.AskCommand.Execute(null);
        editor.Increases[0].Deletion.ConfirmCommand.Execute(null); // 1,000 ≤ 1,500 left
        Assert.Single(editor.Increases);
        editor.Increases[0].Deletion.AskCommand.Execute(null);
        editor.Increases[0].Deletion.ConfirmCommand.Execute(null); // 2,000 > 500 left

        Assert.Single(editor.Increases);
        Assert.Equal(Strings.DebtEditor_IncreasePaid, editor.SaveError);
    }

    [Fact]
    public void Deleting_an_increase_refreshes_the_boxes_even_if_the_dialog_is_cancelled()
    {
        var brother = AddBrother(); // 20,000 total, 15,000 left
        Store.AddDebtIncrease(new DebtIncrease(Guid.NewGuid(), brother.Id, new DateOnly(2026, 6, 1), TL(2000)));
        var screen = NewScreen();
        Assert.Equal(DisplayText.Format(Strings.Debt_LeftOfTotal, Text(17000), Text(22000)), Assert.Single(screen.PersonalDebts).LeftText);
        screen.EditDebt(brother.Id);

        screen.DebtEditor!.Increases[0].Deletion.AskCommand.Execute(null);
        screen.DebtEditor!.Increases[0].Deletion.ConfirmCommand.Execute(null);

        Assert.NotNull(screen.DebtEditor);
        Assert.Equal(DisplayText.Format(Strings.Debt_LeftOfTotal, Text(15000), Text(20000)), Assert.Single(screen.PersonalDebts).LeftText);
    }

    [Fact]
    public void Deleting_an_increase_that_closes_the_record_removes_it_from_the_list()
    {
        var brother = AddBrother();
        Store.AddDebtIncrease(new DebtIncrease(Guid.NewGuid(), brother.Id, new DateOnly(2026, 6, 1), TL(2000)));
        Store.AddEntry(brother.Id, new BudgetMonth(2026, 6), TL(15000), new DateOnly(2026, 6, 10)); // 2,000 left
        var screen = NewScreen();
        Assert.Single(screen.PersonalDebts);
        screen.EditDebt(brother.Id);

        screen.DebtEditor!.Increases[0].Deletion.AskCommand.Execute(null);
        screen.DebtEditor!.Increases[0].Deletion.ConfirmCommand.Execute(null);

        Assert.Empty(screen.PersonalDebts);
    }
}
