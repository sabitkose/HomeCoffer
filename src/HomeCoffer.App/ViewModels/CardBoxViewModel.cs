using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Data;
using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Monetary;

namespace HomeCoffer.App.ViewModels;

/// <summary>One card on the Debts screen. "Current" is the first unpaid month from today (the statement to pay next).</summary>
public sealed class CardBoxViewModel
{
    public CardBoxViewModel(BudgetStore store, Card card, DebtsViewModel screen)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(card);
        ArgumentNullException.ThrowIfNull(screen);
        var month = CardPlan.SuggestedStatementMonth(card, screen.CurrentMonth, m => store.RecordOf(card.Id, m) is not null);
        var statement = store.StatementOf(card.Id, month);
        var previous = month.Previous();
        var plan = CardPlan.PlanOf(card, month, null, store.RecordOf(card.Id, previous));

        Name = card.Name;
        InterestText = card.InterestRate is { } rate
            ? DisplayText.Format(card.InterestPeriod == InterestPeriod.Monthly ? Strings.Card_InterestMonthly : Strings.Card_InterestYearly, rate)
            : null;
        CurrentStatementText = statement is not null
            ? DisplayText.AmountWithCurrency(statement.Amount)
            : DisplayText.Format(Strings.Card_NoStatement, DisplayText.AmountWithCurrency(card.EstimatedStatement));
        MinimumText = statement?.Minimum is { } min ? DisplayText.AmountWithCurrency(min) : null;
        DueDateText = DisplayText.Date(card.DueDateIn(month, store.Calendar));
        FutureText = card.FutureInstallments is { } future ? DisplayText.AmountWithCurrency(future) : null;
        EstimateText = DisplayText.AmountWithCurrency(card.EstimatedStatement);
        LimitText = card.CreditLimit is { } limit ? LimitUsage(limit, statement?.Amount, card.FutureInstallments) : null;
        CarryOverText = plan is { CarryOver.IsZero: false }
            ? DisplayText.Format(Strings.Card_CarryOverWarning, DisplayText.AmountWithCurrency(plan.CarryOver), DisplayText.MonthLong(previous))
            : null;
        UpdateStatementCommand = new RelayCommand(() => screen.UpdateStatement(card.Id));
        UpdateStatementLabel = DisplayText.Format(Strings.Card_UpdateStatementLabel, card.Name);
        EditCommand = new RelayCommand(() => screen.EditCard(card.Id));
        EditLabel = DisplayText.Format(Strings.Card_EditLabel, card.Name);
    }

    public string Name { get; }

    public string? InterestText { get; }

    public string CurrentStatementText { get; }

    public string? MinimumText { get; }

    public string DueDateText { get; }

    public string? FutureText { get; }

    public string EstimateText { get; }

    public string? LimitText { get; }

    public string? CarryOverText { get; }

    public IRelayCommand UpdateStatementCommand { get; }

    public string UpdateStatementLabel { get; }

    public IRelayCommand EditCommand { get; }

    public string EditLabel { get; }

    private static string LimitUsage(Money limit, Money? statement, Money? future)
    {
        var used = (statement?.Amount ?? 0m) + (future?.Amount ?? 0m);
        var percent = Math.Round(used / limit.Amount * 100m, 0, MidpointRounding.AwayFromZero);
        return DisplayText.Format(Strings.Card_LimitUsage, DisplayText.AmountWithCurrency(limit), percent);
    }
}
