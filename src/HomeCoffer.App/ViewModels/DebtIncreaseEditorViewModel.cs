using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Data;
using HomeCoffer.Domain.Debts;
using HomeCoffer.Domain.Monetary;

namespace HomeCoffer.App.ViewModels;

/// <summary>Borrowed or lent more: an amount and a date that raise the total and what is left.</summary>
public sealed partial class DebtIncreaseEditorViewModel : ObservableObject
{
    private readonly BudgetStore _store;
    private readonly DebtsViewModel _screen;
    private readonly PersonalDebt _debt;
    private readonly bool _ready;
    private decimal? _amount;

    public DebtIncreaseEditorViewModel(BudgetStore store, DebtsViewModel screen, PersonalDebtId id)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _screen = screen ?? throw new ArgumentNullException(nameof(screen));
        _debt = store.LoadDebt(id);
        Title = DisplayText.Format(
            _debt.Direction == DebtDirection.Debt ? Strings.Debt_IncreaseDebtLabel : Strings.Debt_IncreaseReceivableLabel, _debt.Counterparty);
        Date = screen.Today.ToDateTime(TimeOnly.MinValue);
        _ready = true;
        Validate();
    }

    public string Title { get; }

    [ObservableProperty] public partial string AmountText { get; set; } = "";
    [ObservableProperty] public partial DateTime? Date { get; set; }
    [ObservableProperty] public partial string? AmountError { get; private set; }
    [ObservableProperty] public partial string? SaveError { get; private set; }
    [ObservableProperty] public partial bool CanSave { get; private set; }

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

        var day = Date is { } date ? DateOnly.FromDateTime(date) : _screen.Today;
        try
        {
            _store.AddDebtIncrease(new DebtIncrease(Guid.NewGuid(), _debt.Id, day, new Money(amount, _debt.Currency)));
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
        _amount = InputNumber.ParseDecimal(AmountText, out var bad);
        AmountError = bad ? InputNumber.ErrorFor(AmountText, Strings.CardEditor_NotANumber)
            : _amount is <= 0 ? Strings.CardEditor_Positive
            : null;
        CanSave = !bad && _amount > 0;
        return CanSave;
    }
}
