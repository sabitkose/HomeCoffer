using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Data;
using HomeCoffer.Domain.Debts;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.App.ViewModels;

/// <summary>The dialog of one personal debt cell: plan, payments, what is left and warnings.</summary>
public sealed partial class DebtCellDetailsViewModel : ObservableObject
{
    private readonly BudgetStore _store;
    private readonly PersonalDebt _debt;
    private readonly BudgetMonth _month;
    private readonly PaymentTrackingViewModel _screen;

    public DebtCellDetailsViewModel(BudgetStore store, PersonalDebtId debtId, BudgetMonth month, PaymentTrackingViewModel screen)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _screen = screen ?? throw new ArgumentNullException(nameof(screen));
        _debt = store.LoadDebt(debtId);
        _month = month;
        Title = $"{_debt.Counterparty} · {DisplayText.MonthLong(month)}";
        DueText = DebtPlan.DueDateIn(_debt, month, store.Calendar) is { } due ? DisplayText.Date(due) : Strings.Modal_NoDue;
        ExcludedText = _debt.Direction == DebtDirection.Debt ? Strings.Modal_DebtExcluded : Strings.Modal_ReceivableExcluded;
        EntryDate = screen.Today.ToDateTime(TimeOnly.MinValue);
        Refresh();
    }

    public string Title { get; }

    public string DueText { get; }

    public string ExcludedText { get; }

    [ObservableProperty]
    public partial string StatusText { get; private set; } = "";

    [ObservableProperty]
    public partial string PlannedText { get; private set; } = "";

    [ObservableProperty]
    public partial string ActualText { get; private set; } = "";

    [ObservableProperty]
    public partial string LeftText { get; private set; } = "";

    [ObservableProperty]
    public partial string? DeviationText { get; private set; }

    [ObservableProperty]
    public partial string? OverdueText { get; private set; }

    [ObservableProperty]
    public partial bool CanRealizeAsPlanned { get; private set; }

    [ObservableProperty]
    public partial bool CanUndo { get; private set; }

    [ObservableProperty]
    public partial string AmountInput { get; set; } = "";

    [ObservableProperty]
    public partial DateTime? EntryDate { get; set; }

    [ObservableProperty]
    public partial string? Error { get; private set; }

    public ObservableCollection<string> Entries { get; } = [];

    private DateOnly Date => EntryDate is { } date ? DateOnly.FromDateTime(date) : _screen.Today;

    private DebtState State() => _store.LoadDebtState(_debt.Id);

    private DebtCell Evaluate(DebtState state) => DebtEvaluator.Evaluate(state, _month, _screen.Today, _store.Calendar);

    private void Refresh()
    {
        var state = State();
        var cell = Evaluate(state);
        StatusText = DisplayText.Status(cell.Status);
        PlannedText = cell.Planned is { } planned ? DisplayText.AmountWithCurrency(planned) : Strings.Modal_Unplanned;
        ActualText = cell.Actual is { } actual ? DisplayText.AmountWithCurrency(actual) : Strings.Modal_NotRealized;
        LeftText = DisplayText.AmountWithCurrency(state.Left);
        DeviationText = cell.AdverseDeviation && cell.Planned is { } p && cell.Actual is { } a
            ? DisplayText.Format(Strings.Modal_DeviationText, DisplayText.AmountWithCurrency(p), DisplayText.AmountWithCurrency(a),
                DisplayText.AmountWithCurrency(a - p)) + " " + Strings.Modal_DebtUnpaidStays
            : null;
        OverdueText = cell.Status == CellStatus.Overdue ? Strings.Modal_OverdueText : null;
        CanRealizeAsPlanned = cell.Status is CellStatus.Planned or CellStatus.Overdue;
        CanUndo = cell.Status == CellStatus.Realized;

        Entries.Clear();
        foreach (var entry in state.RecordOf(_month)?.SubEntries ?? [])
        {
            Entries.Add($"{DisplayText.Date(entry.Date)}   {DisplayText.AmountWithCurrency(entry.Amount)}");
        }
    }

    [RelayCommand]
    private void RealizeAsPlanned()
    {
        if (Evaluate(State()).Planned is { } planned)
        {
            Save(planned);
        }
    }

    [RelayCommand]
    private void AddEntry()
    {
        if (InputNumber.ParseDecimal(AmountInput, out _) is not { } amount || amount <= 0)
        {
            Error = InputNumber.ErrorFor(AmountInput, Strings.Modal_InvalidAmount);
            return;
        }

        if (Save(new Money(amount, _debt.Currency)))
        {
            AmountInput = "";
        }
    }

    [RelayCommand]
    private void Undo()
    {
        _store.UndoRealization(_debt.Id, _month);
        Changed();
    }

    [RelayCommand]
    private void OpenDebts() => _screen.ShowDebts();

    /// <summary>Records the payment unless it is above what is left (then says so).</summary>
    private bool Save(Money amount)
    {
        var left = State().Left;
        if (amount > left)
        {
            Error = DisplayText.Format(Strings.Debt_AboveLeft, DisplayText.AmountWithCurrency(left));
            return false;
        }

        try
        {
            _store.AddEntry(_debt.Id, _month, amount, Date);
        }
        catch (InvalidOperationException)
        {
            Error = DisplayText.Format(Strings.Debt_AboveLeft, DisplayText.AmountWithCurrency(State().Left));
            return false;
        }

        Changed();
        return true;
    }

    private void Changed()
    {
        Error = null;
        Refresh();
        _screen.Rebuild();
    }
}
