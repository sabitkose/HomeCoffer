using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.App.ViewModels;
using HomeCoffer.Domain.Loans;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;

namespace HomeCoffer.App.Tests;

/// <summary>The Debts screen on 10 June 2026.</summary>
public sealed class LoansScreenTests : EditorFixture
{
    private DebtsViewModel NewScreen() => new(Store, Time);

    private static string TL(decimal amount) => DisplayText.AmountWithCurrency(new Money(amount, Try));

    private static LoanEditorViewModel Editor(DebtsViewModel screen) => Assert.IsType<LoanEditorViewModel>(screen.LoanDialog);

    [Fact]
    public void Without_loans_the_section_says_so()
    {
        var screen = NewScreen();

        Assert.True(screen.HasNoLoans);
        Assert.False(screen.HasClosedLoans);
    }

    [Fact]
    public void Adding_a_loan_shows_its_box()
    {
        var screen = NewScreen();
        screen.AddLoanCommand.Execute(null);
        var editor = Editor(screen);

        Assert.False(editor.CanSave);
        Assert.Null(editor.NameError);
        editor.NameText = "Home loan";
        editor.PrincipalText = "280000";
        editor.AmountText = "25000";
        editor.CountText = "12";
        editor.TotalText = "120";
        editor.NextDate = new DateTime(2026, 7, 10);
        Assert.True(editor.CanSave);
        editor.SaveCommand.Execute(null);

        Assert.Null(screen.LoanDialog);
        var box = Assert.Single(screen.Loans);
        Assert.Equal("Home loan", box.Name);
        Assert.Equal(DisplayText.Format(Strings.Loan_PrincipalUpdated, TL(280000), DisplayText.Date(new DateOnly(2026, 6, 10))), box.PrincipalText);
        Assert.Equal(DisplayText.Format(Strings.Loan_Plan, TL(25000), DisplayText.Date(new DateOnly(2026, 7, 10)),
            DisplayText.MonthLong(new BudgetMonth(2027, 6))), box.PlanText);
        Assert.Equal("108/120", box.ProgressText);
        Assert.Null(box.OverdueText);
    }

    [Fact]
    public void The_next_date_must_fall_on_the_payment_day()
    {
        var screen = NewScreen();
        screen.AddLoanCommand.Execute(null);
        var editor = Editor(screen);

        editor.NameText = "Home loan";
        editor.NextDate = new DateTime(2026, 7, 10);
        editor.PaymentDayText = "15";

        Assert.Equal(Strings.LoanEditor_NotOnPaymentDay, editor.NextDateError);
        Assert.False(editor.CanSave);
    }

    [Fact]
    public void A_new_loan_refuses_a_next_instalment_in_the_past()
    {
        var screen = NewScreen();
        screen.AddLoanCommand.Execute(null);
        var editor = Editor(screen);

        editor.NameText = "Home loan";
        editor.PrincipalText = "280000";
        editor.AmountText = "25000";
        editor.CountText = "12";
        editor.NextDate = new DateTime(2026, 5, 10);

        Assert.Equal(Strings.LoanEditor_NextInPast, editor.NextDateError);
        Assert.False(editor.CanSave);
        editor.NextDate = new DateTime(2026, 6, 10);
        Assert.Null(editor.NextDateError);
        Assert.True(editor.CanSave);
    }

    [Fact]
    public void A_loan_without_history_can_correct_its_start()
    {
        var loan = LoanSeed.AddLoan(Store);
        var screen = NewScreen();

        screen.EditLoan(loan.Id);
        var editor = Editor(screen);
        Assert.True(editor.IncludesStart);
        editor.AmountText = "24000";
        editor.SaveCommand.Execute(null);

        Assert.Equal(new Money(24000, Try), Assert.Single(Store.LoadLoanState(loan.Id).Segments).Amount);
    }

    [Fact]
    public void Correcting_the_start_keeps_the_date_of_the_initial_principal()
    {
        var loan = LoanSeed.AddLoan(Store);
        var screen = NewScreen();

        screen.EditLoan(loan.Id);
        var editor = Editor(screen);
        editor.PrincipalText = "275000";
        editor.SaveCommand.Execute(null);

        var principal = Assert.Single(Store.LoadLoanState(loan.Id).Principals);
        Assert.Equal((new Money(275000, Try), new DateOnly(2026, 1, 1)), (principal.Amount, principal.Date));
    }

    [Fact]
    public void A_principal_update_locks_the_start()
    {
        var loan = LoanSeed.AddLoan(Store);
        Store.SetPrincipal(new PrincipalRecord(Guid.NewGuid(), loan.Id, new DateOnly(2026, 3, 1), new Money(250000, Try), PrincipalSource.Manual));
        var screen = NewScreen();

        screen.EditLoan(loan.Id);
        var editor = Editor(screen);

        Assert.False(editor.IncludesStart);
        Assert.True(editor.ShowsStartLocked);
        Assert.True(editor.IsCurrencyLocked);
    }

    [Fact]
    public void A_start_the_store_refuses_shows_why()
    {
        var loan = LoanSeed.AddLoan(Store);
        var screen = NewScreen();
        screen.EditLoan(loan.Id);
        var editor = Editor(screen);
        Store.SetPrincipal(new PrincipalRecord(Guid.NewGuid(), loan.Id, new DateOnly(2026, 3, 1), new Money(250000, Try), PrincipalSource.Manual));

        editor.AmountText = "24000";
        editor.SaveCommand.Execute(null);

        Assert.Equal(Strings.LoanEditor_StartLocked, editor.SaveError);
        Assert.Equal(new Money(25000, Try), Assert.Single(Store.LoadLoanState(loan.Id).Segments).Amount);
    }

    [Fact]
    public void A_loan_with_history_locks_its_start_currency_and_delete()
    {
        var loan = LoanSeed.AddLoan(Store);
        Store.AddEntry(loan.Id, new BudgetMonth(2026, 1), new Money(25000, Try), new DateOnly(2026, 1, 10));
        var screen = NewScreen();

        screen.EditLoan(loan.Id);
        var editor = Editor(screen);
        editor.NameText = "Mortgage";
        editor.SaveCommand.Execute(null);

        Assert.False(editor.IncludesStart);
        Assert.True(editor.ShowsStartLocked);
        Assert.True(editor.IsCurrencyLocked);
        Assert.False(editor.CanDelete);
        Assert.True(editor.ShowsDeleteBlocked);
        Assert.Equal("Mortgage", Store.LoadLoan(loan.Id).Name);
    }

    [Fact]
    public void The_latest_plan_change_can_be_deleted_from_the_history()
    {
        var loan = LoanSeed.AddLoan(Store);
        Store.ChangeInstalment(new PlanSegment(Guid.NewGuid(), loan.Id, LoanFrequency.Monthly, new DateOnly(2026, 8, 10), 10,
            new Money(20000, Try), 5, SegmentSource.Change));
        var screen = NewScreen();
        screen.EditLoan(loan.Id);
        var editor = Editor(screen);

        Assert.Equal([false, true], editor.Segments.Select(s => s.CanDelete));
        Assert.Equal([false], editor.Principals.Select(p => p.CanDelete));
        editor.Segments[1].Deletion!.AskCommand.Execute(null);
        editor.Segments[1].Deletion!.ConfirmCommand.Execute(null);

        Assert.Single(Store.LoadLoanState(loan.Id).Segments);
        Assert.Single(editor.Segments);
    }

    [Fact]
    public void A_loan_can_be_deleted_after_confirming()
    {
        var loan = LoanSeed.AddLoan(Store);
        var screen = NewScreen();
        screen.EditLoan(loan.Id);
        var editor = Editor(screen);

        editor.DeleteCommand.Execute(null);
        Assert.True(editor.ConfirmingDelete);
        editor.ConfirmDeleteCommand.Execute(null);

        Assert.Empty(Store.LoadLoans());
        Assert.True(screen.HasNoLoans);
    }

    [Fact]
    public void Overdue_instalments_show_a_warning()
    {
        LoanSeed.AddLoan(Store); // January–May are unpaid on 10 June

        Assert.Equal(DisplayText.Format(Strings.Debt_Overdue, TL(125000)), Assert.Single(NewScreen().Loans).OverdueText);
    }

    [Fact]
    public void Closed_loans_leave_the_boxes_for_a_collapsed_list()
    {
        var loan = LoanSeed.AddLoan(Store);
        Store.PayOff(new LoanPayment(Guid.NewGuid(), loan.Id, LoanPaymentKind.Payoff, new DateOnly(2026, 5, 20), new Money(200000, Try)));
        var screen = NewScreen();

        Assert.True(screen.HasNoLoans);
        var row = Assert.Single(screen.ClosedLoans);
        Assert.Equal(DisplayText.Format(Strings.Loan_ClosedPaidOff, DisplayText.Date(new DateOnly(2026, 5, 20))), row.Text);
        Assert.Equal(DisplayText.Format(Strings.Debts_ClosedLoans, 1), screen.ClosedLoansText);
        Assert.False(screen.ShowsClosedLoans);
        screen.ToggleClosedLoansCommand.Execute(null);
        Assert.True(screen.ShowsClosedLoans);
        row.EditCommand.Execute(null);
        Assert.IsType<LoanEditorViewModel>(screen.LoanDialog);
    }
}
