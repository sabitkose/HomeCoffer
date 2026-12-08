using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.Data;
using HomeCoffer.Domain.Snapshots;

namespace HomeCoffer.App.ViewModels;

/// <summary>The main window: a top screen switcher (Payment tracking · Debts · Assets) and the current screen.</summary>
public sealed partial class ShellViewModel : ObservableObject
{
    public ShellViewModel(BudgetStore store, TimeProvider time, IRateSource? rates = null)
    {
        PaymentTracking = new PaymentTrackingViewModel(store, time, () => Show(Debts!), () => Show(Assets!));
        Debts = new DebtsViewModel(store, time);
        Assets = new AssetsViewModel(store, time, rates);
        Current = PaymentTracking;
    }

    public PaymentTrackingViewModel PaymentTracking { get; }

    public DebtsViewModel Debts { get; }

    public AssetsViewModel Assets { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPaymentTrackingSelected), nameof(IsDebtsSelected), nameof(IsAssetsSelected))]
    public partial ObservableObject Current { get; private set; }

    public bool IsPaymentTrackingSelected => Current == PaymentTracking;

    public bool IsDebtsSelected => Current == Debts;

    public bool IsAssetsSelected => Current == Assets;

    private bool IsDialogOpen => PaymentTracking.IsDialogOpen || Debts.IsDialogOpen || Assets.IsDialogOpen;

    [RelayCommand]
    private void ShowPaymentTracking()
    {
        if (IsDialogOpen)
        {
            return;
        }

        PaymentTracking.Rebuild(); // cards, statements or trades may have changed on the other screens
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

    [RelayCommand]
    private void ShowAssets()
    {
        if (IsDialogOpen)
        {
            return;
        }

        Show(Assets);
    }

    private void Show(DebtsViewModel debts)
    {
        debts.Refresh(); // payments may have changed on payment tracking
        Current = debts;
    }

    private void Show(AssetsViewModel assets)
    {
        assets.Refresh();
        Current = assets;
    }
}
