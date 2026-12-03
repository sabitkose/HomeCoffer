using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.Data;

namespace HomeCoffer.App.ViewModels;

/// <summary>The main window: a top screen switcher (Payment tracking · Debts) and the current screen.</summary>
public sealed partial class ShellViewModel : ObservableObject
{
    public ShellViewModel(BudgetStore store, TimeProvider time)
    {
        PaymentTracking = new PaymentTrackingViewModel(store, time, () => Show(Debts!));
        Debts = new DebtsViewModel(store, time);
        Current = PaymentTracking;
    }

    public PaymentTrackingViewModel PaymentTracking { get; }

    public DebtsViewModel Debts { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPaymentTrackingSelected), nameof(IsDebtsSelected))]
    public partial ObservableObject Current { get; private set; }

    public bool IsPaymentTrackingSelected => Current == PaymentTracking;

    public bool IsDebtsSelected => Current == Debts;

    private bool IsDialogOpen => PaymentTracking.IsDialogOpen || Debts.IsDialogOpen;

    [RelayCommand]
    private void ShowPaymentTracking()
    {
        if (IsDialogOpen)
        {
            return;
        }

        PaymentTracking.Rebuild(); // cards or statements may have changed on Debts
        Current = PaymentTracking;
    }

    [RelayCommand]
    private void ShowDebts()
    {
        if (IsDialogOpen)
        {
            return;
        }

        Show(Debts);
    }

    private void Show(DebtsViewModel debts)
    {
        debts.Refresh(); // payments may have changed on payment tracking
        Current = debts;
    }
}
