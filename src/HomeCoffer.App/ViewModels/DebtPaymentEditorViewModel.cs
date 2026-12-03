using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Data;
using HomeCoffer.Domain.Debts;
using HomeCoffer.Domain.Monetary;

namespace HomeCoffer.App.ViewModels;

/// <summary>
/// Pay a personal debt or collect a receivable: amount (suggested: the earliest planned month's plan, else all that is
/// left) and date (today). The payment goes into the budget month the date falls in.
/// </summary>
public sealed partial class DebtPaymentEditorViewModel : ObservableObject
{
    private readonly BudgetStore _store;
    private readonly DebtsViewModel _screen;
    private readonly PersonalDebt _debt;
    private readonly Money _left;
    private readonly bool _ready;
    private decimal? _amount;

    public DebtPaymentEditorViewModel(BudgetStore store, DebtsViewModel screen, PersonalDebtId id)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _screen = screen ?? throw new ArgumentNullException(nameof(screen));
        var state = store.LoadDebtState(id);
        _debt = state.Debt;
        _left = state.Left;
        Title = DisplayText.Format(_debt.Direction == DebtDirection.Debt ? Strings.Debt_PayLabel : Strings.Debt_CollectLabel, _debt.Counterparty);
        LeftText = DisplayText.AmountWithCurrency(_left);
        var suggested = DebtPlan.NextPlanned(state, store.Calendar)?.Amount ?? _left;
        AmountText = suggested.Amount.ToString(CultureInfo.CurrentCulture);
        Date = screen.Today.ToDateTime(TimeOnly.MinValue);
        _ready = true;
        Validate();
    }

    public string Title { get; }

    public string LeftText { get; }

    [ObservableProperty] public partial string AmountText { get; set; } = "";
    [ObservableProperty] public partial DateTime? Date { get; set; }
    [ObservableProperty] public partial string MonthText { get; private set; } = "";
    [ObservableProperty] public partial string? AmountError { get; private set; }
    [ObservableProperty] public partial string? SaveError { get; private set; }
    [ObservableProperty] public partial bool CanSave { get; private set; }

    private DateOnly Day => Date is { } date ? DateOnly.FromDateTime(date) : _screen.Today;

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (_ready && e.PropertyName is nameof(AmountText) or nameof(Date))
        {
            Validate();
        }
    }

    [RelayCommand]
    private void Save()
    {
        if (!Validate() || _amount is not { } amount)
        {
            return;
        }

        try
        {
            _store.AddEntry(_debt.Id, _store.Calendar.MonthOf(Day), new Money(amount, _debt.Currency), Day);
            _screen.DebtsChanged();
        }
        catch (InvalidOperationException)
        {
            SaveError = Strings.Editor_SaveFailed;
        }
    }

    [RelayCommand]
    private void Cancel() => _screen.CloseDebtDialog();

    private bool Validate()
    {
        SaveError = null;
        MonthText = DisplayText.Format(Strings.PaymentEditor_Month, DisplayText.MonthLong(_store.Calendar.MonthOf(Day)));
        _amount = InputNumber.ParseDecimal(AmountText, out var bad);
        AmountError = bad ? InputNumber.ErrorFor(AmountText, Strings.CardEditor_NotANumber)
            : _amount is null ? null // no "required" nag before typing
            : _amount <= 0 ? Strings.CardEditor_Positive
            : _amount > _left.Amount ? DisplayText.Format(Strings.Debt_AboveLeft, LeftText)
            : null;
        CanSave = !bad && _amount is not null && AmountError is null;
        return CanSave;
    }
}
