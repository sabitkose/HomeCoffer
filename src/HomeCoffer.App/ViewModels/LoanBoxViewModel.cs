using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Loans;
using HomeCoffer.Domain.Periods;

namespace HomeCoffer.App.ViewModels;

/// <summary>One open loan on the Debts screen.</summary>
public sealed class LoanBoxViewModel
{
    public LoanBoxViewModel(LoanState state, IReadOnlyList<Instalment> instalments, DebtsViewModel screen, PeriodCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(instalments);
        ArgumentNullException.ThrowIfNull(screen);
        ArgumentNullException.ThrowIfNull(calendar);
        var loan = state.Loan;
        Id = loan.Id;
        Name = loan.Name;
        InterestText = loan.InterestRate is { } rate
            ? DisplayText.Format(loan.InterestPeriod == InterestPeriod.Monthly ? Strings.Card_InterestMonthly : Strings.Card_InterestYearly, rate)
            : null;
        var latest = state.LatestPrincipal;
        PrincipalText = DisplayText.Format(Strings.Loan_PrincipalUpdated, DisplayText.AmountWithCurrency(latest.Amount), DisplayText.Date(latest.Date));
        PlanText = LoanPlan.Next(state, instalments) is { } next
            ? DisplayText.Format(Strings.Loan_Plan, DisplayText.AmountWithCurrency(next.Amount), DisplayText.Date(next.Date),
                DisplayText.MonthLong(instalments[^1].Month))
            : null;
        if (LoanPlan.Progress(state, instalments) is { } progress)
        {
            ProgressText = $"{progress.Paid}/{progress.Total}";
            ProgressPercent = progress.Paid * 100.0 / progress.Total;
            ProgressLabel = DisplayText.Format(Strings.Loan_ProgressLabel, progress.Paid, progress.Total);
        }

        var overdue = LoanEvaluator.OverdueAmount(state, instalments, screen.Today, calendar);
        OverdueText = overdue.IsZero ? null : DisplayText.Format(Strings.Debt_Overdue, DisplayText.AmountWithCurrency(overdue));
        Note = loan.Note;
        EditCommand = new RelayCommand(() => screen.EditLoan(loan.Id));
        EditLabel = DisplayText.Format(Strings.Card_EditLabel, loan.Name);
        UpdatePrincipalCommand = new RelayCommand(() => screen.UpdatePrincipal(loan.Id));
        PrepayCommand = new RelayCommand(() => screen.Prepay(loan.Id));
        ChangeInstalmentCommand = new RelayCommand(() => screen.ChangeInstalment(loan.Id));
        PayOffCommand = new RelayCommand(() => screen.PayOff(loan.Id));
        UpdatePrincipalLabel = DisplayText.Format(Strings.Loan_ActionLabel, Strings.Loan_UpdatePrincipal, loan.Name);
        PrepayLabel = DisplayText.Format(Strings.Loan_ActionLabel, Strings.Loan_Prepay, loan.Name);
        ChangeInstalmentLabel = DisplayText.Format(Strings.Loan_ActionLabel, Strings.Loan_ChangeInstalment, loan.Name);
        PayOffLabel = DisplayText.Format(Strings.Loan_ActionLabel, Strings.Loan_PayOff, loan.Name);
    }

    public LoanId Id { get; }

    public string Name { get; }

    public string? InterestText { get; }

    /// <summary>"1,187,000 TRY · updated 10.01.2026".</summary>
    public string PrincipalText { get; }

    /// <summary>"25,000 TRY · next 10.02.2026 · ends June 2031"; null when nothing is planned.</summary>
    public string? PlanText { get; }

    /// <summary>"61/120"; null without a total number of instalments.</summary>
    public string? ProgressText { get; }

    public double ProgressPercent { get; }

    public string? ProgressLabel { get; }

    public bool HasProgress => ProgressText is not null;

    public string? OverdueText { get; }

    public string? Note { get; }

    public IRelayCommand EditCommand { get; }

    public string EditLabel { get; }

    public IRelayCommand UpdatePrincipalCommand { get; }

    public IRelayCommand PrepayCommand { get; }

    public IRelayCommand ChangeInstalmentCommand { get; }

    public IRelayCommand PayOffCommand { get; }

    public string UpdatePrincipalLabel { get; }

    public string PrepayLabel { get; }

    public string ChangeInstalmentLabel { get; }

    public string PayOffLabel { get; }
}

/// <summary>One closed loan in the collapsed "Closed loans" list: when and how it closed; opens the edit dialog only.</summary>
public sealed class ClosedLoanRowViewModel
{
    public ClosedLoanRowViewModel(LoanState state, IReadOnlyList<Instalment> instalments, DebtsViewModel screen)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(screen);
        var (date, paidOff) = LoanPlan.ClosedOn(state, instalments) ?? throw new ArgumentException("The loan is not closed.", nameof(state));
        var loan = state.Loan;
        Name = loan.Name;
        Text = DisplayText.Format(paidOff ? Strings.Loan_ClosedPaidOff : Strings.Loan_ClosedLastInstalment, DisplayText.Date(date));
        EditCommand = new RelayCommand(() => screen.EditLoan(loan.Id));
        EditLabel = DisplayText.Format(Strings.Card_EditLabel, loan.Name);
    }

    public string Name { get; }

    public string Text { get; }

    public IRelayCommand EditCommand { get; }

    public string EditLabel { get; }
}
