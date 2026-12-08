using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Data;
using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Debts;
using HomeCoffer.Domain.Monetary;

namespace HomeCoffer.App.ViewModels;

/// <summary>One increase in the debt dialog, with its delete button.</summary>
public sealed record DebtIncreaseRowViewModel(string Text, IRelayCommand DeleteCommand, string DeleteLabel);

/// <summary>Add or edit a personal debt or receivable. Delete and the increases list live here.</summary>
public sealed partial class PersonalDebtEditorViewModel : ObservableObject
{
    private readonly BudgetStore _store;
    private readonly DebtsViewModel _screen;
    private readonly PersonalDebt? _existing;
    private readonly IReadOnlyList<CurrencyOption> _currencies;
    private readonly decimal _paid;
    private readonly bool _ready;
    private decimal _increased;
    private DebtDraft? _draft;

    private PersonalDebtEditorViewModel(BudgetStore store, DebtsViewModel screen, DebtDirection direction, PersonalDebt? existing, DebtDraft draft)
    {
        _store = store;
        _screen = screen;
        _existing = existing;
        var hasPayments = existing is not null && store.HasRealizedCells(existing.Id);
        _paid = existing is null ? 0m : store.LoadDebtState(existing.Id).Paid.Amount;
        _currencies = CurrencyCatalog.Options(store.LoadItems().Select(i => i.Currency)
            .Concat(store.LoadCards().Select(c => c.Currency)).Concat(store.LoadDebts().Select(d => d.Currency)));
        Direction = direction;
        IsNew = existing is null;
        Title = (IsNew, direction) switch
        {
            (true, DebtDirection.Debt) => Strings.DebtEditor_TitleNewDebt,
            (true, _) => Strings.DebtEditor_TitleNewReceivable,
            (false, DebtDirection.Debt) => Strings.DebtEditor_TitleEditDebt,
            _ => Strings.DebtEditor_TitleEditReceivable,
        };
        PersonLabel = direction == DebtDirection.Debt ? Strings.DebtEditor_PersonDebt : Strings.DebtEditor_PersonReceivable;
        IsCurrencyLocked = hasPayments;
        CanDelete = !IsNew && !hasPayments;
        ShowsDeleteBlocked = !IsNew && hasPayments;
        CurrencyChoices = _currencies.Select(c => c.Display).ToArray();
        InterestPeriodOptions = [new(InterestPeriod.Monthly, Strings.CardEditor_Monthly), new(InterestPeriod.Yearly, Strings.CardEditor_Yearly)];

        CounterpartyText = draft.Counterparty;
        CurrencyText = _currencies.FirstOrDefault(c => c.Currency == draft.Currency)?.Display ?? draft.Currency.Code;
        TotalText = Text(draft.Total);
        StartRemainingText = Text(draft.StartRemaining);
        MonthlyText = Text(draft.MonthlyAmount);
        PaymentDayText = draft.PaymentDay?.ToString(CultureInfo.CurrentCulture) ?? "";
        DueDate = draft.DueDate?.ToDateTime(TimeOnly.MinValue);
        InterestText = Text(draft.InterestRate);
        SelectedInterestPeriod = InterestPeriodOptions.Single(o => o.Period == draft.InterestPeriod);
        NoteText = draft.Note ?? "";
        ShowsDeleteButton = CanDelete;
        RefreshIncreases();
        _ready = true;
        Update();
    }

    public static PersonalDebtEditorViewModel ForNew(BudgetStore store, DebtsViewModel screen, DebtDirection direction)
    {
        ArgumentNullException.ThrowIfNull(store);
        var currency = CurrencyCatalog.DefaultFor(store.LoadItems().Select(i => i.Currency), store.MainCurrency);
        return new PersonalDebtEditorViewModel(store, screen, direction, null, DebtDraft.New(direction, currency));
    }

    public static PersonalDebtEditorViewModel ForExisting(BudgetStore store, DebtsViewModel screen, PersonalDebtId id)
    {
        ArgumentNullException.ThrowIfNull(store);
        var debt = store.LoadDebt(id);
        return new PersonalDebtEditorViewModel(store, screen, debt.Direction, debt, DebtDraft.FromDebt(debt));
    }

    public DebtDirection Direction { get; }

    public string Title { get; }

    public string PersonLabel { get; }

    public bool IsNew { get; }

    public bool IsCurrencyLocked { get; }

    public bool CanDelete { get; }

    public bool ShowsDeleteBlocked { get; }

    public IReadOnlyList<string> CurrencyChoices { get; }

    public IReadOnlyList<InterestPeriodOption> InterestPeriodOptions { get; }

    public ObservableCollection<DebtIncreaseRowViewModel> Increases { get; } = [];

    [ObservableProperty] public partial string CounterpartyText { get; set; } = "";
    [ObservableProperty] public partial string CurrencyText { get; set; } = "";
    [ObservableProperty] public partial string TotalText { get; set; } = "";
    [ObservableProperty] public partial string StartRemainingText { get; set; } = "";
    [ObservableProperty] public partial string MonthlyText { get; set; } = "";
    [ObservableProperty] public partial string PaymentDayText { get; set; } = "";
    [ObservableProperty] public partial DateTime? DueDate { get; set; }
    [ObservableProperty] public partial string InterestText { get; set; } = "";
    [ObservableProperty] public partial InterestPeriodOption SelectedInterestPeriod { get; set; } = null!; // set in the constructor
    [ObservableProperty] public partial string NoteText { get; set; } = "";

    [ObservableProperty] public partial string? CounterpartyError { get; private set; }
    [ObservableProperty] public partial string? CurrencyError { get; private set; }
    [ObservableProperty] public partial string? TotalError { get; private set; }
    [ObservableProperty] public partial string? StartRemainingError { get; private set; }
    [ObservableProperty] public partial string? MonthlyError { get; private set; }
    [ObservableProperty] public partial string? PaymentDayError { get; private set; }
    [ObservableProperty] public partial string? InterestError { get; private set; }
    [ObservableProperty] public partial string? SaveError { get; private set; }
    [ObservableProperty] public partial bool CanSave { get; private set; }
    [ObservableProperty] public partial bool HasIncreases { get; private set; }
    [ObservableProperty] public partial bool ConfirmingDelete { get; private set; }
    [ObservableProperty] public partial bool ShowsDeleteButton { get; private set; }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is nameof(CounterpartyText) or nameof(CurrencyText) or nameof(TotalText) or nameof(StartRemainingText)
            or nameof(MonthlyText) or nameof(PaymentDayText) or nameof(DueDate) or nameof(InterestText) or nameof(SelectedInterestPeriod)
            or nameof(NoteText))
        {
            Update();
        }
    }

    partial void OnConfirmingDeleteChanged(bool value) => ShowsDeleteButton = CanDelete && !value;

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
                var start = DebtPlan.StartMonthFor(draft.PaymentDay, _screen.Today, _store.Calendar);
                _store.AddDebt(draft.ToDebt(PersonalDebtId.New(), start));
            }
            else
            {
                var start = draft.ChangesPlanOf(_existing)
                    ? DebtPlan.StartMonthFor(draft.PaymentDay, _screen.Today, _store.Calendar)
                    : _existing.StartMonth;
                _store.UpdateDebt(draft.ToDebt(_existing.Id, start));
            }

            _screen.DebtsChanged();
        }
        catch (InvalidOperationException)
        {
            SaveError = Strings.Editor_SaveFailed;
        }
    }

    [RelayCommand]
    private void Cancel() => _screen.CloseDebtDialog();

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
            _store.DeleteDebt(_existing.Id);
            _screen.DebtsChanged();
        }
        catch (InvalidOperationException)
        {
            SaveError = Strings.Editor_DeleteFailed;
        }
    }

    private void DeleteIncrease(Guid id)
    {
        try
        {
            _store.DeleteDebtIncrease(id);
            RefreshIncreases();
            Update();
            _screen.Refresh();
        }
        catch (InvalidOperationException)
        {
            SaveError = Strings.DebtEditor_IncreasePaid;
        }
    }

    private void RefreshIncreases()
    {
        Increases.Clear();
        _increased = 0m;
        if (_existing is null)
        {
            return;
        }

        foreach (var increase in _store.LoadIncreases(_existing.Id))
        {
            _increased += increase.Amount.Amount;
            var amount = DisplayText.AmountWithCurrency(increase.Amount);
            Increases.Add(new DebtIncreaseRowViewModel($"{DisplayText.Date(increase.Date)}   {amount}",
                new RelayCommand(() => DeleteIncrease(increase.Id)), DisplayText.Format(Strings.DebtEditor_DeleteIncreaseLabel, amount)));
        }

        HasIncreases = Increases.Count > 0;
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
        var total = InputNumber.ParseDecimal(TotalText, out var totalBad);
        var startRemaining = InputNumber.ParseDecimal(StartRemainingText, out var startBad);
        var monthly = InputNumber.ParseDecimal(MonthlyText, out var monthlyBad);
        var day = InputNumber.ParseInt(PaymentDayText, out var dayBad);
        var interest = InputNumber.ParseDecimal(InterestText, out var interestBad);

        var draft = new DebtDraft
        {
            Direction = Direction,
            Counterparty = CounterpartyText,
            Currency = currency ?? _existing?.Currency ?? CurrencyCatalog.DefaultFor([]),
            Total = total,
            StartRemaining = startRemaining,
            MonthlyAmount = monthly,
            PaymentDay = day,
            DueDate = DueDate is { } due ? DateOnly.FromDateTime(due) : null,
            InterestRate = interest,
            InterestPeriod = SelectedInterestPeriod.Period,
            Note = NoteText,
        };
        var errors = draft.Validate();
        string? ErrorOf(DebtField field, bool notANumber, string? text = null) =>
            notANumber ? InputNumber.ErrorFor(text, Strings.CardEditor_NotANumber) : errors.Where(e => e.Field == field).Select(Message).FirstOrDefault();

        CounterpartyError = ErrorOf(DebtField.Counterparty, false);
        TotalError = ErrorOf(DebtField.Total, totalBad, TotalText);
        StartRemainingError = ErrorOf(DebtField.StartRemaining, startBad, StartRemainingText);
        MonthlyError = ErrorOf(DebtField.MonthlyAmount, monthlyBad, MonthlyText);
        PaymentDayError = ErrorOf(DebtField.PaymentDay, dayBad);
        InterestError = ErrorOf(DebtField.InterestRate, interestBad, InterestText);

        // What was paid beyond the increases must stay covered by what was left at the start.
        var needed = _paid - _increased;
        if (StartRemainingError is null && _existing is not null && needed > 0 && (startRemaining ?? total) < needed)
        {
            StartRemainingError = DisplayText.Format(Strings.DebtEditor_BelowPaid, DisplayText.AmountWithCurrency(new Money(needed, draft.Currency)));
        }

        // A pristine new dialog shows no "required" errors until the user has typed something.
        if (IsNew && string.IsNullOrEmpty(CounterpartyText) && string.IsNullOrEmpty(TotalText))
        {
            CounterpartyError = TotalError = null;
        }

        var anyInvalid = totalBad || startBad || monthlyBad || dayBad || interestBad || StartRemainingError is not null;
        _draft = errors.Count == 0 && currency is not null && !anyInvalid ? draft : null;
        CanSave = _draft is not null;
    }

    private static string Message(DebtDraftError error) => error.Problem switch
    {
        DebtProblem.Required when error.Field == DebtField.Counterparty => Strings.DebtEditor_PersonRequired,
        DebtProblem.Required => Strings.CardEditor_Required,
        DebtProblem.OutOfRange => Strings.CardEditor_DayRange,
        DebtProblem.Negative => Strings.CardEditor_NotNegative,
        DebtProblem.AboveTotal => Strings.DebtEditor_AboveTotal,
        _ => Strings.CardEditor_Positive,
    };

    private static string Text(decimal? value) => value?.ToString(CultureInfo.CurrentCulture) ?? "";
}
