using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Data;
using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Debts;
using HomeCoffer.Domain.Loans;
using HomeCoffer.Domain.Overview;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.App.ViewModels;

/// <summary>The Debts screen: SUMMARY, OVERDUE, THIS MONTH'S DEBTS, LOANS, CREDIT CARDS, PERSONAL DEBTS and RECEIVABLES, one box per open record.</summary>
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

    /// <summary>The summary per currency: total debt, due this month, overdue from earlier months, total receivable.</summary>
    public ObservableCollection<DebtTotalsViewModel> Summary { get; } = [];

    [ObservableProperty]
    public partial bool HasSummary { get; private set; }

    /// <summary>Unpaid payments of earlier months, oldest first, each with its month.</summary>
    public ObservableCollection<PayableRowViewModel> Overdue { get; } = [];

    /// <summary>This month's unpaid payments and potential spending, by due date; rows without one come last.</summary>
    public ObservableCollection<PayableRowViewModel> ThisMonth { get; } = [];

    [ObservableProperty]
    public partial bool HasOverdue { get; private set; }

    [ObservableProperty]
    public partial bool HasNothingThisMonth { get; private set; }

    public string ThisMonthTitle => DisplayText.Format(Strings.Debts_ThisMonthSection, DisplayText.MonthLong(CurrentMonth));

    [ObservableProperty]
    public partial bool HasNoCards { get; private set; }

    [ObservableProperty]
    public partial CardEditorViewModel? Editor { get; set; }

    [ObservableProperty]
    public partial StatementEditorViewModel? StatementEditor { get; set; }

    public bool IsDialogOpen =>
        Editor is not null || StatementEditor is not null || DebtEditor is not null || PaymentEditor is not null || IncreaseEditor is not null
        || LoanDialog is not null;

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

    public ObservableCollection<LoanBoxViewModel> Loans { get; } = [];

    public ObservableCollection<ClosedLoanRowViewModel> ClosedLoans { get; } = [];

    [ObservableProperty]
    public partial bool HasNoLoans { get; private set; }

    [ObservableProperty]
    public partial bool HasClosedLoans { get; private set; }

    [ObservableProperty]
    public partial string ClosedLoansText { get; private set; } = "";

    /// <summary>The "Closed loans (n)" list is expanded.</summary>
    [ObservableProperty]
    public partial bool ShowsClosedLoans { get; set; }

    /// <summary>The open loan dialog: add / edit, update principal, prepay, change instalment or pay off.</summary>
    [ObservableProperty]
    public partial ObservableObject? LoanDialog { get; set; }

    partial void OnLoanDialogChanged(ObservableObject? value) => OnPropertyChanged(nameof(IsDialogOpen));

    [RelayCommand]
    private void AddLoan() => LoanDialog = LoanEditorViewModel.ForNew(_store, this);

    [RelayCommand]
    private void ToggleClosedLoans() => ShowsClosedLoans = !ShowsClosedLoans;

    internal void EditLoan(LoanId loan) => LoanDialog = LoanEditorViewModel.ForExisting(_store, this, loan);

    internal void UpdatePrincipal(LoanId loan) => LoanDialog = new PrincipalEditorViewModel(_store, this, loan);

    internal void Prepay(LoanId loan) => LoanDialog = new PrepaymentEditorViewModel(_store, this, loan);

    internal void ChangeInstalment(LoanId loan) => LoanDialog = new PlanChangeEditorViewModel(_store, this, loan);

    internal void PayOff(LoanId loan) => LoanDialog = new PayoffEditorViewModel(_store, this, loan);

    internal void CloseLoanDialog() => LoanDialog = null;

    /// <summary>After a save, payment or delete: close the dialog and redraw.</summary>
    internal void LoansChanged()
    {
        LoanDialog = null;
        Refresh();
    }

    internal void Refresh()
    {
        var sources = SnapshotData.Sources(_store);
        Summary.Clear();
        foreach (var totals in DebtSummary.Of(sources, Today, _store.Calendar))
        {
            Summary.Add(new DebtTotalsViewModel(totals));
        }

        HasSummary = Summary.Count > 0;

        var month = CurrentMonth;
        var payables = Payables.Through(month, sources, Today, _store.Calendar);
        Overdue.Clear();
        foreach (var payable in payables.Where(p => p.Month < month && p.Status == CellStatus.Overdue)
                     .OrderBy(p => p.Month).ThenBy(p => p.DueDate ?? DateOnly.MaxValue).ThenBy(p => p.Name, StringComparer.CurrentCulture))
        {
            Overdue.Add(new PayableRowViewModel(payable, showsMonth: true));
        }

        ThisMonth.Clear();
        foreach (var payable in payables.Where(p => p.Month == month)
                     .OrderBy(p => p.DueDate ?? DateOnly.MaxValue).ThenBy(p => p.Name, StringComparer.CurrentCulture))
        {
            ThisMonth.Add(new PayableRowViewModel(payable, showsMonth: false));
        }

        HasOverdue = Overdue.Count > 0;
        HasNothingThisMonth = ThisMonth.Count == 0;
        OnPropertyChanged(nameof(ThisMonthTitle));

        Loans.Clear();
        ClosedLoans.Clear();
        foreach (var state in _store.LoadLoanStates())
        {
            var instalments = LoanPlan.Instalments(state, _store.Calendar);
            if (LoanPlan.IsClosed(state, instalments))
            {
                ClosedLoans.Add(new ClosedLoanRowViewModel(state, instalments, this));
            }
            else
            {
                Loans.Add(new LoanBoxViewModel(state, instalments, this, _store.Calendar));
            }
        }

        HasNoLoans = Loans.Count == 0;
        HasClosedLoans = ClosedLoans.Count > 0;
        ClosedLoansText = DisplayText.Format(Strings.Debts_ClosedLoans, ClosedLoans.Count);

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
