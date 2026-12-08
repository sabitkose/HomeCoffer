using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Data;
using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Monetary;
using System.Globalization;

namespace HomeCoffer.App.ViewModels;

public sealed record InterestPeriodOption(InterestPeriod Period, string Label)
{
    public override string ToString() => Label;
}

/// <summary>Add or edit a card. A new card also asks for its current statement. Close/Delete live here.</summary>
public sealed partial class CardEditorViewModel : ObservableObject
{
    private readonly BudgetStore _store;
    private readonly DebtsViewModel _screen;
    private readonly Card? _existing;
    private readonly IReadOnlyList<CurrencyOption> _currencies;
    private readonly bool _ready;
    private CardDraft? _draft;

    private CardEditorViewModel(BudgetStore store, DebtsViewModel screen, Card? existing, CardDraft draft, bool hasPayments)
    {
        _store = store;
        _screen = screen;
        _existing = existing;
        _currencies = CurrencyCatalog.Options(store.LoadItems().Select(i => i.Currency).Concat(store.LoadCards().Select(c => c.Currency)));
        IsNew = existing is null;
        Title = IsNew ? Strings.CardEditor_TitleNew : Strings.CardEditor_TitleEdit;
        IsCurrencyLocked = hasPayments;
        ShowsStatement = IsNew;
        CanDelete = !IsNew && !hasPayments;
        CanClose = !IsNew && hasPayments;
        CurrencyChoices = _currencies.Select(c => c.Display).ToArray();
        InterestPeriodOptions = [new(InterestPeriod.Monthly, Strings.CardEditor_Monthly), new(InterestPeriod.Yearly, Strings.CardEditor_Yearly)];

        Name = draft.Name;
        CurrencyText = _currencies.FirstOrDefault(c => c.Currency == draft.Currency)?.Display ?? draft.Currency.Code;
        DueDayText = Text(draft.DueDay);
        EstimateText = Text(draft.EstimatedStatement);
        ClosingDayText = Text(draft.ClosingDay);
        LimitText = Text(draft.CreditLimit);
        FutureText = Text(draft.FutureInstallments);
        InterestText = Text(draft.InterestRate);
        SelectedInterestPeriod = InterestPeriodOptions.Single(o => o.Period == draft.InterestPeriod);
        ShowsDeleteButton = CanDelete;
        ShowsCloseButton = CanClose;
        _ready = true;
        Update();
    }

    public static CardEditorViewModel ForNew(BudgetStore store, DebtsViewModel screen)
    {
        ArgumentNullException.ThrowIfNull(store);
        var currency = CurrencyCatalog.DefaultFor(store.LoadItems().Select(i => i.Currency), store.MainCurrency);
        return new CardEditorViewModel(store, screen, null, CardDraft.New(currency), hasPayments: false);
    }

    public static CardEditorViewModel ForExisting(BudgetStore store, DebtsViewModel screen, CardId id)
    {
        ArgumentNullException.ThrowIfNull(store);
        var card = store.LoadCard(id);
        return new CardEditorViewModel(store, screen, card, CardDraft.FromCard(card), store.HasRealizedCells(id));
    }

    public string Title { get; }

    public bool IsNew { get; }

    public bool IsCurrencyLocked { get; }

    public bool ShowsStatement { get; }

    public bool CanDelete { get; }

    public bool CanClose { get; }

    public IReadOnlyList<string> CurrencyChoices { get; }

    public IReadOnlyList<InterestPeriodOption> InterestPeriodOptions { get; }

    [ObservableProperty] public partial string Name { get; set; } = "";
    [ObservableProperty] public partial string CurrencyText { get; set; } = "";
    [ObservableProperty] public partial string DueDayText { get; set; } = "";
    [ObservableProperty] public partial string EstimateText { get; set; } = "";
    [ObservableProperty] public partial string StatementText { get; set; } = "";
    [ObservableProperty] public partial string MinimumText { get; set; } = "";
    [ObservableProperty] public partial string ClosingDayText { get; set; } = "";
    [ObservableProperty] public partial string LimitText { get; set; } = "";
    [ObservableProperty] public partial string FutureText { get; set; } = "";
    [ObservableProperty] public partial string InterestText { get; set; } = "";
    [ObservableProperty] public partial InterestPeriodOption SelectedInterestPeriod { get; set; } = null!; // set in the constructor

    [ObservableProperty] public partial string? NameError { get; private set; }
    [ObservableProperty] public partial string? CurrencyError { get; private set; }
    [ObservableProperty] public partial string? DueDayError { get; private set; }
    [ObservableProperty] public partial string? EstimateError { get; private set; }
    [ObservableProperty] public partial string? StatementError { get; private set; }
    [ObservableProperty] public partial string? MinimumError { get; private set; }
    [ObservableProperty] public partial string? ClosingDayError { get; private set; }
    [ObservableProperty] public partial string? LimitError { get; private set; }
    [ObservableProperty] public partial string? FutureError { get; private set; }
    [ObservableProperty] public partial string? InterestError { get; private set; }
    [ObservableProperty] public partial string? SaveError { get; private set; }
    [ObservableProperty] public partial bool CanSave { get; private set; }
    [ObservableProperty] public partial bool ConfirmingDelete { get; private set; }
    [ObservableProperty] public partial bool ConfirmingClose { get; private set; }
    [ObservableProperty] public partial bool ShowsDeleteButton { get; private set; }
    [ObservableProperty] public partial bool ShowsCloseButton { get; private set; }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is nameof(Name) or nameof(CurrencyText) or nameof(DueDayText) or nameof(EstimateText) or nameof(StatementText)
            or nameof(MinimumText) or nameof(ClosingDayText) or nameof(LimitText) or nameof(FutureText) or nameof(InterestText)
            or nameof(SelectedInterestPeriod))
        {
            Update();
        }
    }

    partial void OnConfirmingDeleteChanged(bool value) => ShowsDeleteButton = CanDelete && !value;

    partial void OnConfirmingCloseChanged(bool value) => ShowsCloseButton = CanClose && !value;

    [RelayCommand]
    private void Save()
    {
        Update();
        if (!CanSave || _draft is not { } draft)
        {
            return;
        }

        try
        {
            if (_existing is null)
            {
                var start = Card.StartMonthFor(draft.DueDay!.Value, _screen.Today, _store.Calendar);
                var card = draft.ToCard(CardId.New(), start);
                var minimum = draft.Minimum is { } min ? new Money(min, card.Currency) : (Money?)null;
                _store.AddCard(card, new Statement(card.Id, start, new Money(draft.Statement!.Value, card.Currency), minimum));
            }
            else
            {
                _store.UpdateCard(draft.ToCard(_existing.Id, _existing.StartMonth));
            }

            _screen.CardsChanged();
        }
        catch (InvalidOperationException)
        {
            SaveError = Strings.Editor_SaveFailed;
        }
    }

    [RelayCommand]
    private void Cancel() => _screen.CloseEditor();

    [RelayCommand]
    private void Delete() => ConfirmingDelete = true;

    [RelayCommand]
    private void CancelDelete() => ConfirmingDelete = false;

    [RelayCommand]
    private void ConfirmDelete()
    {
        if (_existing is null || !CanDelete)
        {
            return;
        }

        try
        {
            _store.DeleteCard(_existing.Id);
            _screen.CardsChanged();
        }
        catch (InvalidOperationException)
        {
            SaveError = Strings.Editor_DeleteFailed;
        }
    }

    [RelayCommand]
    private void CloseCard() => ConfirmingClose = true;

    [RelayCommand]
    private void CancelClose() => ConfirmingClose = false;

    [RelayCommand]
    private void ConfirmClose()
    {
        if (_existing is null || !CanClose)
        {
            return;
        }

        var month = _screen.CurrentMonth < _existing.StartMonth ? _existing.StartMonth : _screen.CurrentMonth;
        _store.CloseCard(_existing.Id, month);
        _screen.CardsChanged();
    }

    private void Update()
    {
        if (!_ready)
        {
            return;
        }

        SaveError = null;
        var currency = CurrencyCatalog.Find(_currencies, CurrencyText)?.Currency;
        CurrencyError = currency is null ? Strings.Editor_CurrencyUnknown : null;
        var dueDay = InputNumber.ParseInt(DueDayText, out var dueDayBad);
        var estimate = InputNumber.ParseDecimal(EstimateText, out var estimateBad);
        var statement = InputNumber.ParseDecimal(StatementText, out var statementBad);
        var minimum = InputNumber.ParseDecimal(MinimumText, out var minimumBad);
        var closingDay = InputNumber.ParseInt(ClosingDayText, out var closingBad);
        var limit = InputNumber.ParseDecimal(LimitText, out var limitBad);
        var future = InputNumber.ParseDecimal(FutureText, out var futureBad);
        var interest = InputNumber.ParseDecimal(InterestText, out var interestBad);

        var draft = new CardDraft
        {
            Name = Name,
            Currency = currency ?? _existing?.Currency ?? CurrencyCatalog.DefaultFor([]),
            DueDay = dueDay,
            EstimatedStatement = estimate,
            Statement = statement,
            Minimum = minimum,
            ClosingDay = closingDay,
            CreditLimit = limit,
            FutureInstallments = future,
            InterestRate = interest,
            InterestPeriod = SelectedInterestPeriod.Period,
            IsNew = IsNew,
        };
        var errors = draft.Validate();
        string? ErrorOf(CardField field, bool notANumber, string? text = null) =>
            notANumber ? InputNumber.ErrorFor(text, Strings.CardEditor_NotANumber) : errors.Where(e => e.Field == field).Select(Message).FirstOrDefault();

        NameError = ErrorOf(CardField.Name, false);
        DueDayError = ErrorOf(CardField.DueDay, dueDayBad);
        EstimateError = ErrorOf(CardField.EstimatedStatement, estimateBad, EstimateText);
        StatementError = IsNew ? ErrorOf(CardField.Statement, statementBad, StatementText) : null;
        MinimumError = IsNew ? ErrorOf(CardField.Minimum, minimumBad, MinimumText) : null;
        ClosingDayError = ErrorOf(CardField.ClosingDay, closingBad);
        LimitError = ErrorOf(CardField.CreditLimit, limitBad, LimitText);
        FutureError = ErrorOf(CardField.FutureInstallments, futureBad, FutureText);
        InterestError = ErrorOf(CardField.InterestRate, interestBad, InterestText);

        // A pristine new dialog shows no "required" errors until the user has typed something.
        if (IsNew && string.IsNullOrEmpty(Name) && string.IsNullOrEmpty(DueDayText) && string.IsNullOrEmpty(EstimateText) && string.IsNullOrEmpty(StatementText))
        {
            NameError = DueDayError = EstimateError = StatementError = null;
        }

        var anyInvalidNumber = dueDayBad || estimateBad || (IsNew && (statementBad || minimumBad)) || closingBad || limitBad || futureBad || interestBad;
        _draft = errors.Count == 0 && currency is not null && !anyInvalidNumber ? draft : null;
        CanSave = _draft is not null;
    }

    private static string Message(CardDraftError error) => error.Problem switch
    {
        CardProblem.Required when error.Field == CardField.Name => Strings.CardEditor_NameRequired,
        CardProblem.Required => Strings.CardEditor_Required,
        CardProblem.OutOfRange => Strings.CardEditor_DayRange,
        CardProblem.Negative => Strings.CardEditor_NotNegative,
        CardProblem.AboveStatement => Strings.CardEditor_MinimumAbove,
        _ => Strings.CardEditor_Positive,
    };

    private static string Text(int? value) => value?.ToString(CultureInfo.CurrentCulture) ?? "";

    private static string Text(decimal? value) => value?.ToString(CultureInfo.CurrentCulture) ?? "";
}
