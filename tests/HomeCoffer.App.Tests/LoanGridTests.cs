using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.App.ViewModels;
using HomeCoffer.Domain.Loans;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;

namespace HomeCoffer.App.Tests;

/// <summary>10 June 2026; "Home loan" pays 25,000 TRY on the 10th of every month of 2026.</summary>
public sealed class LoanGridTests : EditorFixture
{
    private static readonly BudgetMonth July = new(2026, 7);

    private readonly Loan _loan;

    public LoanGridTests()
    {
        _loan = LoanSeed.AddLoan(Store);
        Screen.Rebuild();
    }

    private LineRowViewModel Row(string label) => Screen.Rows.OfType<LineRowViewModel>().Single(r => r.Label == label);

    private string ExpenseTotal(int month) =>
        Screen.Totals.Single(t => t.Label == DisplayText.Format(Strings.Total_Expense, "TRY")).Cells[month].Text;

    [Fact]
    public void The_loans_heading_ends_the_expenses_and_counts_in_the_totals()
    {
        var rows = Screen.Rows.ToList();
        var heading = Row(Strings.Section_Loans);

        Assert.True(heading.IsGroup);
        Assert.False(heading.HasToggle);
        Assert.Same(Row("Home loan"), rows[rows.IndexOf(heading) + 1]);
        Assert.True(rows.IndexOf(heading) > rows.FindIndex(r => r is SectionRowViewModel s && s.Title == Strings.Section_Expense));
        Assert.Equal(DisplayText.Format(Strings.Loan_RowSubtitle, DisplayText.AmountWithCurrency(new Money(280000, Try))), Row("Home loan").Subtitle);
        Assert.True(Row("Home loan").Cells[6].IsPlanned);
        Assert.Equal(DisplayText.Amount(new Money(40900, Try)), ExpenseTotal(6)); // rent 15,000 + electricity 900 + loan 25,000
    }

    [Fact]
    public void Each_currency_gets_its_own_loans_heading()
    {
        LoanSeed.AddLoan(Store, "Dollar loan", "USD", amount: 300, principal: 3000);
        Screen.Rebuild();

        Assert.NotNull(Row(DisplayText.Format(Strings.Section_LoansIn, "TRY")));
        Assert.NotNull(Row(DisplayText.Format(Strings.Section_LoansIn, "USD")));
    }

    [Fact]
    public void Realizing_an_instalment_can_record_the_principal_too()
    {
        Row("Home loan").Cells[6].OpenCommand!.Execute(null);
        var details = Assert.IsType<LoanCellDetailsViewModel>(Screen.Details);

        details.PrincipalInput = "270000";
        details.RealizeAsPlannedCommand.Execute(null);

        var state = Store.LoadLoanState(_loan.Id);
        Assert.Equal(new Money(25000, Try), state.RecordOf(July)!.Actual);
        Assert.Equal((new Money(270000, Try), PrincipalSource.Instalment), (state.LatestPrincipal.Amount, state.LatestPrincipal.Source));
        Assert.True(Row("Home loan").Cells[6].IsRealized);
    }

    [Fact]
    public void An_invalid_principal_writes_nothing()
    {
        Screen.OpenLoanDetails(_loan.Id, July);
        var details = (LoanCellDetailsViewModel)Screen.Details!;

        details.PrincipalInput = "-1";
        details.RealizeAsPlannedCommand.Execute(null);

        Assert.Equal(Strings.CardEditor_NotNegative, details.Error);
        Assert.Null(Store.RecordOf(_loan.Id, July));
    }

    [Fact]
    public void A_principal_dated_in_the_future_writes_nothing()
    {
        Screen.OpenLoanDetails(_loan.Id, July);
        var details = (LoanCellDetailsViewModel)Screen.Details!;

        details.EntryDate = new DateTime(2026, 7, 10);
        details.PrincipalInput = "270000";
        details.RealizeAsPlannedCommand.Execute(null);

        Assert.Equal(Strings.LoanEditor_DateInFuture, details.Error);
        Assert.Null(Store.RecordOf(_loan.Id, July));
        Assert.Single(Store.LoadLoanState(_loan.Id).Principals);
    }

    [Fact]
    public void A_principal_the_store_refuses_after_the_entry_shows_why()
    {
        // The screen's day has moved past the store's (midnight between opening and saving): the store refuses the date.
        var screen = new PaymentTrackingViewModel(Store, new Clock(new DateTimeOffset(2026, 6, 20, 12, 0, 0, TimeSpan.Zero)));
        screen.OpenLoanDetails(_loan.Id, July);
        var details = (LoanCellDetailsViewModel)screen.Details!;

        details.PrincipalInput = "270000";
        details.RealizeAsPlannedCommand.Execute(null);

        Assert.Equal(Strings.LoanEditor_DateInFuture, details.Error);
        Assert.NotNull(Store.RecordOf(_loan.Id, July));
        Assert.Single(Store.LoadLoanState(_loan.Id).Principals);
        Assert.Equal("270000", details.PrincipalInput);
    }

    [Fact]
    public void Space_pays_the_planned_instalment_today()
    {
        Row("Home loan").Cells[6].QuickRealizeCommand!.Execute(null);

        Assert.Equal(new DateOnly(2026, 6, 10), Store.RecordOf(_loan.Id, July)!.SubEntries[0].Date);
    }

    [Fact]
    public void Prepayments_show_in_the_movements_section_and_can_be_undone_there()
    {
        var state = Store.LoadLoanState(_loan.Id);
        var prepayment = (PrepaymentDraft.For(state, new DateOnly(2026, 3, 15), Store.Calendar) with { Amount = 50000, Principal = 230000 })
            .ToPrepayment(state, new DateOnly(2026, 6, 10), Store.Calendar);
        Store.Prepay(prepayment);
        Screen.Rebuild();
        var rows = Screen.Rows.ToList();
        var subheading = rows.IndexOf(new SubheadingRowViewModel(Strings.Section_LoanMovements));
        var movement = (LineRowViewModel)rows[subheading + 1];
        var before = ExpenseTotal(2);

        Assert.True(rows.FindIndex(r => r is NoteSectionRowViewModel n && n.Title == Strings.Section_Movements) < subheading);
        Assert.True(movement.Cells[2].IsRealized);
        Assert.Null(movement.Cells[3].OpenCommand);
        Assert.Null(movement.Cells[2].QuickRealizeCommand);
        movement.Cells[2].OpenCommand!.Execute(null);
        var details = Assert.IsType<LoanMovementDetailsViewModel>(Screen.Details);
        details.Payments.Single().UndoCommand.Execute(null);

        Assert.True(details.HasNoPayments);
        Assert.Empty(Store.LoadLoanState(_loan.Id).Payments);
        Assert.Equal(before, ExpenseTotal(2));
        Assert.DoesNotContain(new SubheadingRowViewModel(Strings.Section_LoanMovements), Screen.Rows);
    }

    [Fact]
    public void A_prepayment_with_a_later_plan_change_cannot_be_undone_and_the_dialog_says_why()
    {
        var state = Store.LoadLoanState(_loan.Id);
        var prepayment = (PrepaymentDraft.For(state, new DateOnly(2026, 3, 15), Store.Calendar) with { Amount = 50000, Principal = 230000 })
            .ToPrepayment(state, new DateOnly(2026, 6, 10), Store.Calendar);
        Store.Prepay(prepayment);
        Store.ChangeInstalment(new PlanSegment(Guid.NewGuid(), _loan.Id, LoanFrequency.Monthly, new DateOnly(2026, 8, 10), 10,
            new Money(20000, Try), 3, SegmentSource.Change));
        Screen.OpenLoanMovementDetails(_loan.Id, new BudgetMonth(2026, 3));
        var details = Assert.IsType<LoanMovementDetailsViewModel>(Screen.Details);
        var row = details.Payments.Single();

        Assert.False(row.UndoCommand.CanExecute(null));
        Assert.Equal(Strings.Loan_UndoLater, details.UndoError);
        row.UndoCommand.Execute(null);

        Assert.Single(Store.LoadLoanState(_loan.Id).Payments);
        Assert.Equal(Strings.Loan_UndoLater, details.UndoError);
    }

    [Fact]
    public void The_row_header_opens_the_debts_screen()
    {
        var shown = false;
        var screen = new PaymentTrackingViewModel(Store, Time, () => shown = true);

        screen.Rows.OfType<LineRowViewModel>().Single(r => r.Label == "Home loan").EditCommand!.Execute(null);

        Assert.True(shown);
    }

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
