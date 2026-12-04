using System.Globalization;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.App.ViewModels;
using HomeCoffer.Domain.Loans;
using HomeCoffer.Domain.Monetary;

namespace HomeCoffer.App.Tests;

/// <summary>10 June 2026; "Home loan" pays 25,000 TRY on the 10th of every month of 2026, principal 280,000.</summary>
public sealed class LoanDialogTests : EditorFixture
{
    private readonly Loan _loan;
    private readonly DebtsViewModel _screen;

    public LoanDialogTests()
    {
        _loan = LoanSeed.AddLoan(Store);
        _screen = new DebtsViewModel(Store, Time);
    }

    private LoanBoxViewModel Box => Assert.Single(_screen.Loans);

    private LoanState State => Store.LoadLoanState(_loan.Id);

    private static string Number(decimal value) => value.ToString(CultureInfo.CurrentCulture);

    [Fact]
    public void Updating_the_principal_adds_a_manual_record()
    {
        Box.UpdatePrincipalCommand.Execute(null);
        var editor = Assert.IsType<PrincipalEditorViewModel>(_screen.LoanDialog);

        editor.AmountText = "-5";
        Assert.Equal(Strings.CardEditor_NotNegative, editor.AmountError);
        Assert.False(editor.CanSave);
        editor.AmountText = "250000";
        editor.SaveCommand.Execute(null);

        Assert.Null(_screen.LoanDialog);
        Assert.Equal((new Money(250000, Try), PrincipalSource.Manual), (State.LatestPrincipal.Amount, State.LatestPrincipal.Source));
    }

    [Fact]
    public void Prepaying_suggests_the_principal_and_shortens_the_term()
    {
        Box.PrepayCommand.Execute(null);
        var editor = Assert.IsType<PrepaymentEditorViewModel>(_screen.LoanDialog);

        Assert.Equal(Number(6), editor.CountText); // July–December
        editor.AmountText = "50000";
        Assert.Equal(Number(230000), editor.PrincipalText);
        Assert.Equal(DisplayText.Format(Strings.PrepaymentEditor_FromInstalment, DisplayText.Date(new DateOnly(2026, 7, 10))), editor.FromText);
        editor.CountText = "4";
        editor.SaveCommand.Execute(null);

        Assert.Null(_screen.LoanDialog);
        Assert.Single(State.Payments);
        Assert.Equal((new DateOnly(2026, 7, 10), 4, SegmentSource.Prepayment), (State.Segments[^1].Start, State.Segments[^1].Count, State.Segments[^1].Source));
        Assert.Equal(new Money(230000, Try), State.LatestPrincipal.Amount);
    }

    [Fact]
    public void Prepay_defaults_follow_the_date_until_edited()
    {
        Box.PrepayCommand.Execute(null);
        var editor = (PrepaymentEditorViewModel)_screen.LoanDialog!;

        editor.Date = new DateTime(2026, 5, 15);
        Assert.Equal(Number(7), editor.CountText); // June–December
        Assert.Equal(Number(25000), editor.NewAmountText);
        editor.CountText = "4";
        editor.NewAmountText = "20000";
        editor.Date = new DateTime(2026, 6, 10);

        Assert.Equal("4", editor.CountText);
        Assert.Equal("20000", editor.NewAmountText);
    }

    [Fact]
    public void An_edited_principal_is_kept_and_a_payoff_amount_is_refused()
    {
        Box.PrepayCommand.Execute(null);
        var editor = (PrepaymentEditorViewModel)_screen.LoanDialog!;

        editor.PrincipalText = "200000";
        editor.AmountText = "1000";
        Assert.Equal("200000", editor.PrincipalText);
        editor.AmountText = "280000";

        Assert.Equal(Strings.PrepaymentEditor_PaysOff, editor.AmountError);
        Assert.False(editor.CanSave);
    }

    [Fact]
    public void Lowering_the_instalment_keeps_the_count()
    {
        Box.PrepayCommand.Execute(null);
        var editor = (PrepaymentEditorViewModel)_screen.LoanDialog!;

        editor.AmountText = "50000";
        editor.SelectedMode = editor.ModeOptions.Single(o => o.Mode == PrepaymentMode.LowerInstalment);
        Assert.True(editor.IsLower);
        editor.NewAmountText = "20000";
        editor.SaveCommand.Execute(null);

        Assert.Equal((new Money(20000, Try), 6), (State.Segments[^1].Amount, State.Segments[^1].Count));
    }

    [Fact]
    public void Changing_the_instalment_starts_at_a_chosen_future_instalment()
    {
        Box.ChangeInstalmentCommand.Execute(null);
        var editor = Assert.IsType<PlanChangeEditorViewModel>(_screen.LoanDialog);

        Assert.Equal(new DateOnly(2026, 6, 10), editor.Options[0].Date);
        Assert.Equal(7, editor.Options.Count); // June–December
        editor.SelectedInstalment = editor.Options.Single(o => o.Date == new DateOnly(2026, 8, 10));
        Assert.Equal(Number(5), editor.DefaultCountText);
        editor.AmountText = "20000";
        editor.SaveCommand.Execute(null);

        Assert.Equal((new DateOnly(2026, 8, 10), new Money(20000, Try), 5, SegmentSource.Change),
            (State.Segments[^1].Start, State.Segments[^1].Amount, State.Segments[^1].Count, State.Segments[^1].Source));
    }

    [Fact]
    public void Paying_off_moves_the_loan_to_the_closed_list()
    {
        Box.PayOffCommand.Execute(null);
        var editor = Assert.IsType<PayoffEditorViewModel>(_screen.LoanDialog);

        Assert.Equal(Number(280000), editor.AmountText);
        editor.SaveCommand.Execute(null);

        Assert.Empty(_screen.Loans);
        Assert.Single(_screen.ClosedLoans);
        Assert.Equal(LoanPaymentKind.Payoff, Assert.Single(State.Payments).Kind);
    }

    [Fact]
    public void Principal_prepayment_and_payoff_dates_run_from_the_loan_start_to_today()
    {
        var tomorrow = new DateTime(2026, 6, 11);
        var beforeStart = new DateTime(2025, 12, 31); // the loan's initial principal is dated 1 January 2026

        Box.UpdatePrincipalCommand.Execute(null);
        var principal = (PrincipalEditorViewModel)_screen.LoanDialog!;
        principal.AmountText = "250000";
        principal.Date = tomorrow;
        Assert.Equal(Strings.LoanEditor_DateInFuture, principal.DateError);
        Assert.False(principal.CanSave);
        principal.Date = beforeStart;
        Assert.Equal(Strings.LoanEditor_DateBeforeStart, principal.DateError);
        Assert.False(principal.CanSave);
        principal.CancelCommand.Execute(null);

        Box.PrepayCommand.Execute(null);
        var prepay = (PrepaymentEditorViewModel)_screen.LoanDialog!;
        prepay.AmountText = "1000";
        prepay.Date = tomorrow;
        Assert.Equal(Strings.LoanEditor_DateInFuture, prepay.DateError);
        Assert.False(prepay.CanSave);
        prepay.CancelCommand.Execute(null);

        Box.PayOffCommand.Execute(null);
        var payoff = (PayoffEditorViewModel)_screen.LoanDialog!;
        payoff.Date = beforeStart;
        Assert.Equal(Strings.LoanEditor_DateBeforeStart, payoff.DateError);
        Assert.False(payoff.CanSave);
        payoff.Date = new DateTime(2026, 1, 1);
        Assert.Null(payoff.DateError);
        Assert.True(payoff.CanSave);
    }

    [Fact]
    public void A_store_refusal_shows_its_reason()
    {
        Box.PrepayCommand.Execute(null);
        var editor = (PrepaymentEditorViewModel)_screen.LoanDialog!;
        editor.AmountText = "50000";
        Store.ChangeInstalment(new PlanSegment(Guid.NewGuid(), _loan.Id, LoanFrequency.Monthly, new DateOnly(2026, 8, 10), 10,
            new Money(20000, Try), 5, SegmentSource.Change)); // meanwhile, elsewhere

        editor.SaveCommand.Execute(null);

        Assert.Equal(Strings.PrepaymentEditor_ChangeLater, editor.SaveError);
        Assert.Empty(State.Payments);
    }

    [Fact]
    public void Cancel_closes_the_dialog_without_writing()
    {
        Box.PayOffCommand.Execute(null);

        ((PayoffEditorViewModel)_screen.LoanDialog!).CancelCommand.Execute(null);

        Assert.Null(_screen.LoanDialog);
        Assert.Empty(State.Payments);
    }
}
