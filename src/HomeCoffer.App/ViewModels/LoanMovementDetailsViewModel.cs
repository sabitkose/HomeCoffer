using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Data;
using HomeCoffer.Domain.Loans;
using HomeCoffer.Domain.Periods;

namespace HomeCoffer.App.ViewModels;

/// <summary>One prepayment or payoff in the movements dialog, with its undo button.</summary>
public sealed record LoanPaymentRowViewModel(string Text, IRelayCommand UndoCommand, string UndoLabel);

/// <summary>
/// The dialog of one movements cell: that month's prepayments and payoff, each with undo. A prepayment with a later plan
/// change or prepayment cannot be undone; <see cref="UndoError"/> says why.
/// </summary>
public sealed partial class LoanMovementDetailsViewModel : ObservableObject
{
    private readonly BudgetStore _store;
    private readonly LoanId _loan;
    private readonly BudgetMonth _month;
    private readonly PaymentTrackingViewModel _screen;

    public LoanMovementDetailsViewModel(BudgetStore store, LoanId loan, BudgetMonth month, PaymentTrackingViewModel screen)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _screen = screen ?? throw new ArgumentNullException(nameof(screen));
        _loan = loan;
        _month = month;
        Title = $"{store.LoadLoan(loan).Name} · {DisplayText.MonthLong(month)}";
        Refresh();
    }

    public string Title { get; }

    public ObservableCollection<LoanPaymentRowViewModel> Payments { get; } = [];

    [ObservableProperty] public partial string TotalText { get; private set; } = "";
    [ObservableProperty] public partial bool HasNoPayments { get; private set; }
    [ObservableProperty] public partial string? UndoError { get; private set; }

    private void Refresh()
    {
        var state = _store.LoadLoanState(_loan);
        var cell = LoanEvaluator.Movement(state, _month, _store.Calendar);
        Payments.Clear();
        var blocked = false;
        foreach (var payment in cell.Payments)
        {
            var prepayment = payment.Kind == LoanPaymentKind.Prepayment;
            var kind = prepayment ? Strings.Loan_PaymentPrepayment : Strings.Loan_PaymentPayoff;
            var amount = DisplayText.AmountWithCurrency(payment.Amount);
            var undoLabel = DisplayText.Format(prepayment ? Strings.Loan_UndoPrepaymentLabel : Strings.Loan_UndoPayoffLabel, amount);
            var undoable = LoanPlan.IsUndoable(state, payment.Id);
            blocked |= !undoable;
            Payments.Add(new LoanPaymentRowViewModel($"{DisplayText.Date(payment.Date)}   {kind}   {amount}",
                new RelayCommand(() => Undo(payment.Id), () => undoable), undoLabel));
        }

        TotalText = DisplayText.AmountWithCurrency(cell.Total);
        HasNoPayments = Payments.Count == 0;
        UndoError = blocked ? Strings.Loan_UndoLater : null;
    }

    private void Undo(Guid payment)
    {
        try
        {
            _store.UndoLoanPayment(payment);
        }
        catch (LoanRefusedException refusal)
        {
            Refresh();
            UndoError = LoanMessages.For(refusal);
            return;
        }

        Refresh();
        _screen.Rebuild();
    }

    [RelayCommand]
    private void OpenDebts() => _screen.ShowDebts();
}
