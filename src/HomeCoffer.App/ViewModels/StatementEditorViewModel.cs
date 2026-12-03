using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Data;
using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;

namespace HomeCoffer.App.ViewModels;

public sealed record StatementMonthOption(BudgetMonth Month, string Label)
{
    public override string ToString() => Label;
}

/// <summary>Enter or replace a card's statement for one unpaid month (preselected: the next statement to pay).</summary>
public sealed partial class StatementEditorViewModel : ObservableObject
{
    private readonly BudgetStore _store;
    private readonly DebtsViewModel _screen;
    private readonly Card _card;
    private bool _ready;

    public StatementEditorViewModel(BudgetStore store, DebtsViewModel screen, CardId cardId)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _screen = screen ?? throw new ArgumentNullException(nameof(screen));
        _card = store.LoadCard(cardId);
        Title = DisplayText.Format(Strings.StatementEditor_Title, _card.Name);
        bool Paid(BudgetMonth m) => store.RecordOf(_card.Id, m) is not null;
        MonthOptions = CardPlan.StatementMonths(_card, screen.CurrentMonth, Paid)
            .Select(m => new StatementMonthOption(m, DisplayText.MonthLong(m)))
            .ToArray();
        var suggested = CardPlan.SuggestedStatementMonth(_card, screen.CurrentMonth, Paid);
        _ready = true;
        SelectedMonth = MonthOptions.FirstOrDefault(o => o.Month == suggested) ?? MonthOptions[0];
    }

    public string Title { get; }

    public IReadOnlyList<StatementMonthOption> MonthOptions { get; }

    [ObservableProperty]
    public partial StatementMonthOption SelectedMonth { get; set; } = null!; // set in the constructor

    [ObservableProperty]
    public partial string AmountText { get; set; } = "";

    [ObservableProperty]
    public partial string MinimumText { get; set; } = "";

    [ObservableProperty]
    public partial string? AmountError { get; private set; }

    [ObservableProperty]
    public partial string? MinimumError { get; private set; }

    [ObservableProperty]
    public partial string? SaveError { get; private set; }

    [ObservableProperty]
    public partial bool CanSave { get; private set; }

    /// <summary>Choosing a month fills in its statement, if one was entered.</summary>
    partial void OnSelectedMonthChanged(StatementMonthOption value)
    {
        var existing = value is null ? null : _store.StatementOf(_card.Id, value.Month);
        AmountText = existing?.Amount.Amount.ToString(CultureInfo.CurrentCulture) ?? "";
        MinimumText = existing?.Minimum?.Amount.ToString(CultureInfo.CurrentCulture) ?? "";
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (_ready && e.PropertyName is nameof(AmountText) or nameof(MinimumText) or nameof(SelectedMonth))
        {
            Validate(out _, out _);
        }
    }

    [RelayCommand]
    private void Save()
    {
        if (!Validate(out var amount, out var minimum))
        {
            return;
        }

        try
        {
            _store.SetStatement(new Statement(_card.Id, SelectedMonth.Month, new Money(amount!.Value, _card.Currency),
                minimum is { } min ? new Money(min, _card.Currency) : null));
            _screen.StatementSaved();
        }
        catch (InvalidOperationException)
        {
            SaveError = Strings.Editor_SaveFailed;
        }
    }

    [RelayCommand]
    private void Cancel() => _screen.CloseStatementEditor();

    private bool Validate(out decimal? amount, out decimal? minimum)
    {
        SaveError = null;
        amount = InputNumber.ParseDecimal(AmountText, out var amountBad);
        minimum = InputNumber.ParseDecimal(MinimumText, out var minimumBad);
        var errors = CardDraft.ValidateStatement(amount, minimum);
        AmountError = amountBad ? InputNumber.ErrorFor(AmountText, Strings.CardEditor_NotANumber)
            : string.IsNullOrEmpty(AmountText) ? null // no "required" nag before typing
            : errors.Any(e => e.Field == CardField.Statement) ? Strings.CardEditor_NotNegative : null;
        MinimumError = minimumBad ? InputNumber.ErrorFor(MinimumText, Strings.CardEditor_NotANumber)
            : errors.FirstOrDefault(e => e.Field == CardField.Minimum) is { Field: CardField.Minimum } error
                ? error.Problem == CardProblem.AboveStatement ? Strings.CardEditor_MinimumAbove : Strings.CardEditor_Positive
                : null;
        CanSave = !amountBad && !minimumBad && errors.Count == 0;
        return CanSave;
    }
}
