using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Debts;
using HomeCoffer.Domain.Periods;

namespace HomeCoffer.App.ViewModels;

/// <summary>One open personal debt or receivable on the Debts screen.</summary>
public sealed class PersonalDebtBoxViewModel
{
    public PersonalDebtBoxViewModel(DebtState state, DebtsViewModel screen, PeriodCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(screen);
        ArgumentNullException.ThrowIfNull(calendar);
        var debt = state.Debt;
        Id = debt.Id;
        Name = debt.Counterparty;
        InterestText = debt.InterestRate is { } rate
            ? DisplayText.Format(debt.InterestPeriod == InterestPeriod.Monthly ? Strings.Card_InterestMonthly : Strings.Card_InterestYearly, rate)
            : null;
        LeftText = DisplayText.Format(Strings.Debt_LeftOfTotal, DisplayText.AmountWithCurrency(state.Left), DisplayText.AmountWithCurrency(state.Total));
        PaidPercent = (double)Math.Round((state.Total - state.Left).Amount / state.Total.Amount * 100m, 1);
        var next = DebtPlan.NextPlanned(state, calendar);
        PlanText = debt.HasMonthlyPlan && next is not null
            ? DisplayText.Format(Strings.Debt_PlanMonthly, DisplayText.AmountWithCurrency(debt.MonthlyAmount!.Value), DisplayText.Date(next.DueDate))
            : debt.DueDate is { } due ? DisplayText.Format(Strings.Debt_DueOn, DisplayText.Date(due))
            : null;
        var overdue = DebtEvaluator.OverdueAmount(state, screen.Today, calendar);
        OverdueText = overdue.IsZero ? null : DisplayText.Format(Strings.Debt_Overdue, DisplayText.AmountWithCurrency(overdue));
        Note = debt.Note;
        EditCommand = new RelayCommand(() => screen.EditDebt(debt.Id));
        EditLabel = DisplayText.Format(Strings.Card_EditLabel, debt.Counterparty);
        var isDebt = debt.Direction == DebtDirection.Debt;
        PayText = isDebt ? Strings.Debt_Pay : Strings.Debt_Collect;
        PayLabel = DisplayText.Format(isDebt ? Strings.Debt_PayLabel : Strings.Debt_CollectLabel, debt.Counterparty);
        PayCommand = new RelayCommand(() => screen.PayDebt(debt.Id));
        IncreaseText = isDebt ? Strings.Debt_AddToDebt : Strings.Debt_AddToReceivable;
        IncreaseLabel = DisplayText.Format(isDebt ? Strings.Debt_IncreaseDebtLabel : Strings.Debt_IncreaseReceivableLabel, debt.Counterparty);
        IncreaseCommand = new RelayCommand(() => screen.IncreaseDebt(debt.Id));
    }

    public PersonalDebtId Id { get; }

    public string Name { get; }

    public string? InterestText { get; }

    /// <summary>"15,000 TRY left of 20,000 TRY".</summary>
    public string LeftText { get; }

    /// <summary>The paid share of the total, 0–100, for the progress bar.</summary>
    public double PaidPercent { get; }

    /// <summary>The monthly plan with the next payment date, or the due date; null without either.</summary>
    public string? PlanText { get; }

    public string? OverdueText { get; }

    public string? Note { get; }

    public IRelayCommand EditCommand { get; }

    public string EditLabel { get; }

    /// <summary>"Pay" for a debt, "Collect" for a receivable.</summary>
    public string PayText { get; }

    public string PayLabel { get; }

    public IRelayCommand PayCommand { get; }

    /// <summary>"Add to debt" or "Add to receivable".</summary>
    public string IncreaseText { get; }

    public string IncreaseLabel { get; }

    public IRelayCommand IncreaseCommand { get; }
}
