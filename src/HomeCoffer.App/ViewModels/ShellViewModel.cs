using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.Data;
using HomeCoffer.Domain.Snapshots;

namespace HomeCoffer.App.ViewModels;

/// <summary>The main window: a top screen switcher (Dashboard · Payment tracking · Debts · Assets) and the current screen.</summary>
public sealed partial class ShellViewModel : ObservableObject
{
    public ShellViewModel(BudgetStore store, TimeProvider time, IRateSource? rates = null, SyncViewModel? sync = null)
    {
        Sync = sync;
        PaymentTracking = new PaymentTrackingViewModel(store, time, () => Show(Debts!), () => Show(Assets!));
        Debts = new DebtsViewModel(store, time);
        Assets = new AssetsViewModel(store, time, rates);
        Dashboard = new DashboardViewModel(store, time, rates, FirstSnapshot, () => ShowPaymentTracking(), () => Show(Debts), () => Show(Assets), OpenSnapshot);
        Current = Dashboard;
    }

    public DashboardViewModel Dashboard { get; }

    /// <summary>The Sync screen; null where sync is not offered (tests).</summary>
    public SyncViewModel? Sync { get; }

    public bool HasSync => Sync is not null;

    public PaymentTrackingViewModel PaymentTracking { get; }

    public DebtsViewModel Debts { get; }

    public AssetsViewModel Assets { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDashboardSelected), nameof(IsPaymentTrackingSelected), nameof(IsDebtsSelected), nameof(IsAssetsSelected), nameof(IsSyncSelected))]
    public partial ObservableObject Current { get; private set; }

    public bool IsDashboardSelected => Current == Dashboard;

    public bool IsPaymentTrackingSelected => Current == PaymentTracking;

    public bool IsDebtsSelected => Current == Debts;

    public bool IsAssetsSelected => Current == Assets;

    public bool IsSyncSelected => Sync is not null && Current == Sync;

    private bool IsDialogOpen => PaymentTracking.IsDialogOpen || Debts.IsDialogOpen || Assets.IsDialogOpen;

    [RelayCommand]
    private void ShowDashboard()
    {
        if (IsDialogOpen)
        {
            return;
        }

        Sync?.Poke(); // data written on the other screens goes out soon
        Dashboard.Refresh(); // snapshots, units or rates may have changed on the assets screen
        Current = Dashboard;
    }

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

    [RelayCommand]
    private void ShowSync()
    {
        if (IsDialogOpen || Sync is null)
        {
            return;
        }

        Current = Sync;
    }

    /// <summary>The dashboard's "Make the first snapshot": the assets screen with a new snapshot open.</summary>
    private void FirstSnapshot()
    {
        Show(Assets);
        Assets.NewSnapshotCommand.Execute(null);
    }

    /// <summary>A click on the chart's point: the assets screen with that snapshot's details open.</summary>
    private void OpenSnapshot(SnapshotId id)
    {
        Show(Assets);
        Assets.OpenSnapshot(id);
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
