using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Data;
using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Debts;
using HomeCoffer.Domain.Periods;

namespace HomeCoffer.App.ViewModels;

/// <summary>The Debts screen: CREDIT CARDS, PERSONAL DEBTS and RECEIVABLES, one box per open record.</summary>
public sealed partial class DebtsViewModel : ObservableObject
{
    private readonly BudgetStore _store;
    private readonly TimeProvider _time;

    public DebtsViewModel(BudgetStore store, TimeProvider time)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _time = time ?? throw new ArgumentNullException(nameof(time));
        Refresh();
    }

    internal DateOnly Today => DateOnly.FromDateTime(_time.GetLocalNow().DateTime);

    internal BudgetMonth CurrentMonth => _store.Calendar.MonthOf(Today);

    public string TodayText => DisplayText.Format(Strings.PaymentTracking_Today, DisplayText.LongDate(Today));

    public ObservableCollection<CardBoxViewModel> Cards { get; } = [];

    [ObservableProperty]
    public partial bool HasNoCards { get; private set; }

    [ObservableProperty]
    public partial CardEditorViewModel? Editor { get; set; }

    [ObservableProperty]
    public partial StatementEditorViewModel? StatementEditor { get; set; }

    public bool IsDialogOpen =>
        Editor is not null || StatementEditor is not null || DebtEditor is not null || PaymentEditor is not null || IncreaseEditor is not null;

    partial void OnEditorChanged(CardEditorViewModel? value) => OnPropertyChanged(nameof(IsDialogOpen));

    partial void OnStatementEditorChanged(StatementEditorViewModel? value) => OnPropertyChanged(nameof(IsDialogOpen));

    public ObservableCollection<PersonalDebtBoxViewModel> PersonalDebts { get; } = [];

    public ObservableCollection<PersonalDebtBoxViewModel> Receivables { get; } = [];

    [ObservableProperty]
    public partial bool HasNoPersonalDebts { get; private set; }

    [ObservableProperty]
    public partial bool HasNoReceivables { get; private set; }

    [ObservableProperty]
    public partial PersonalDebtEditorViewModel? DebtEditor { get; set; }

    partial void OnDebtEditorChanged(PersonalDebtEditorViewModel? value) => OnPropertyChanged(nameof(IsDialogOpen));

    [RelayCommand]
    private void AddDebt() => DebtEditor = PersonalDebtEditorViewModel.ForNew(_store, this, DebtDirection.Debt);

    [RelayCommand]
    private void AddReceivable() => DebtEditor = PersonalDebtEditorViewModel.ForNew(_store, this, DebtDirection.Receivable);

    [ObservableProperty]
    public partial DebtPaymentEditorViewModel? PaymentEditor { get; set; }

    [ObservableProperty]
    public partial DebtIncreaseEditorViewModel? IncreaseEditor { get; set; }

    partial void OnPaymentEditorChanged(DebtPaymentEditorViewModel? value) => OnPropertyChanged(nameof(IsDialogOpen));

    partial void OnIncreaseEditorChanged(DebtIncreaseEditorViewModel? value) => OnPropertyChanged(nameof(IsDialogOpen));

    internal void PayDebt(PersonalDebtId debt) => PaymentEditor = new DebtPaymentEditorViewModel(_store, this, debt);

    internal void IncreaseDebt(PersonalDebtId debt) => IncreaseEditor = new DebtIncreaseEditorViewModel(_store, this, debt);

    internal void EditDebt(PersonalDebtId debt) => DebtEditor = PersonalDebtEditorViewModel.ForExisting(_store, this, debt);

    /// <summary>Closes whichever personal debt dialog is open.</summary>
    internal void CloseDebtDialog()
    {
        DebtEditor = null;
        PaymentEditor = null;
        IncreaseEditor = null;
    }

    /// <summary>After a save, payment or delete: close the dialog and redraw.</summary>
    internal void DebtsChanged()
    {
        CloseDebtDialog();
        Refresh();
    }

    internal void UpdateStatement(CardId card) => StatementEditor = new StatementEditorViewModel(_store, this, card);

    internal void CloseStatementEditor() => StatementEditor = null;

    internal void StatementSaved()
    {
        StatementEditor = null;
        Refresh();
    }

    internal void Refresh()
    {
        Cards.Clear();
        foreach (var card in _store.LoadCards().Where(c => !c.IsClosed))
        {
            Cards.Add(new CardBoxViewModel(_store, card, this));
        }

        HasNoCards = Cards.Count == 0;

        PersonalDebts.Clear();
        Receivables.Clear();
        foreach (var state in _store.LoadDebtStates().Where(s => !s.IsClosed))
        {
            var box = new PersonalDebtBoxViewModel(state, this, _store.Calendar);
            (state.Debt.Direction == DebtDirection.Debt ? PersonalDebts : Receivables).Add(box);
        }

        HasNoPersonalDebts = PersonalDebts.Count == 0;
        HasNoReceivables = Receivables.Count == 0;
    }

    [RelayCommand]
    private void AddCard() => Editor = CardEditorViewModel.ForNew(_store, this);

    internal void EditCard(CardId card) => Editor = CardEditorViewModel.ForExisting(_store, this, card);

    internal void CloseEditor() => Editor = null;

    /// <summary>After a save, close or delete: close the dialog and redraw.</summary>
    internal void CardsChanged()
    {
        Editor = null;
        Refresh();
    }
}
