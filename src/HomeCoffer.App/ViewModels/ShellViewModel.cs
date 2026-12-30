using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.App.Setup;
using HomeCoffer.Data;
using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Debts;
using HomeCoffer.Domain.Family;
using HomeCoffer.Domain.Loans;
using HomeCoffer.Domain.Overview;
using HomeCoffer.Domain.Reminders;
using HomeCoffer.Domain.Snapshots;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.App.ViewModels;

/// <summary>The main window: a top screen switcher (Dashboard · Payment tracking · Debts · Assets) and the current screen.</summary>
public sealed partial class ShellViewModel : ObservableObject, IDisposable
{
    private static readonly TimeSpan NoticeDuration = TimeSpan.FromSeconds(8);

    private readonly BudgetStore _store;
    private readonly TimeProvider _time;
    private readonly FamilyMemberId? _member;
    private readonly Action<bool>? _saveHideAmounts;
    private ITimer? _noticeTimer;
    private int _received; // changes from other devices that the screen does not show yet

    public ShellViewModel(BudgetStore store, TimeProvider time, IRateSource? rates = null, SyncViewModel? sync = null,
        FamilyMemberId? member = null, SettingsViewModel? settings = null, StartScreen start = StartScreen.Dashboard,
        int reminderDays = DeviceSettings.DefaultReminderDays, Action<bool>? saveHideAmounts = null)
    {
        _saveHideAmounts = saveHideAmounts;
        Settings = settings;
        _store = store;
        _time = time;
        _member = member;
        Sync = sync;
        PaymentTracking = new PaymentTrackingViewModel(store, time, () => Show(Debts!), () => Show(Assets!));
        Debts = new DebtsViewModel(store, time);
        Assets = new AssetsViewModel(store, time, rates, member);
        Dashboard = new DashboardViewModel(store, time, rates, FirstSnapshot, () => ShowPaymentTracking(), () => Show(Debts), () => Show(Assets), OpenSnapshot, reminderDays);
        Current = start switch
        {
            StartScreen.PaymentTracking => PaymentTracking,
            StartScreen.Debts => Debts,
            StartScreen.Assets => Assets,
            _ => Dashboard,
        };
        PaymentTracking.PropertyChanged += OnScreenChanged;
        Debts.PropertyChanged += OnScreenChanged;
        Assets.PropertyChanged += OnScreenChanged;
        if (sync is not null)
        {
            sync.Received += OnReceived;
        }

        RefreshMember();
    }

    /// <summary>"This device: Mom"; null when no family member was picked for this device.</summary>
    [ObservableProperty]
    public partial string? MemberText { get; private set; }

    /// <summary>"2 changes arrived from another device", shown for a short while; null otherwise.</summary>
    [ObservableProperty]
    public partial string? SyncNotice { get; private set; }

    public DashboardViewModel Dashboard { get; }

    /// <summary>The Settings screen; null where it is not offered (tests).</summary>
    public SettingsViewModel? Settings { get; }

    public bool HasSettings => Settings is not null;

    public bool IsSettingsSelected => Settings is not null && Current == Settings;

    /// <summary>The Sync screen; null where sync is not offered (tests).</summary>
    public SyncViewModel? Sync { get; }

    public bool HasSync => Sync is not null;

    public PaymentTrackingViewModel PaymentTracking { get; }

    public DebtsViewModel Debts { get; }

    public AssetsViewModel Assets { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDashboardSelected), nameof(IsPaymentTrackingSelected), nameof(IsDebtsSelected), nameof(IsAssetsSelected), nameof(IsSyncSelected), nameof(IsSettingsSelected))]
    public partial ObservableObject Current { get; private set; }

    public bool IsDashboardSelected => Current == Dashboard;

    public bool IsPaymentTrackingSelected => Current == PaymentTracking;

    public bool IsDebtsSelected => Current == Debts;

    public bool IsAssetsSelected => Current == Assets;

    public bool IsSyncSelected => Sync is not null && Current == Sync;

    /// <summary>False while a dialog is open: the screen buttons are disabled.</summary>
    public bool CanSwitchScreens => !IsDialogOpen;

    /// <summary>The eye button: amounts are shown as dots.</summary>
#pragma warning disable CA1822 // bound from the view
    public bool AmountsHidden => DisplayText.HideAmounts;
#pragma warning restore CA1822

    private bool IsDialogOpen => PaymentTracking.IsDialogOpen || Debts.IsDialogOpen || Assets.IsDialogOpen;

    /// <summary>Ctrl+Shift+H. Off while a dialog is open: its texts are not rebuilt.</summary>
    [RelayCommand]
    private void ToggleHideAmounts()
    {
        if (!IsDialogOpen)
        {
            DisplayText.HideAmounts = !DisplayText.HideAmounts;
            _saveHideAmounts?.Invoke(DisplayText.HideAmounts);
            RedrawCurrent();
        }

        OnPropertyChanged(nameof(AmountsHidden));
    }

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

    /// <summary>Ctrl+F: the search belongs to the payment tracking screen.</summary>
    [RelayCommand]
    private void Search()
    {
        if (Current == PaymentTracking && !IsDialogOpen)
        {
            PaymentTracking.OpenSearch();
        }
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

    [RelayCommand]
    private void ShowSettings()
    {
        if (IsDialogOpen || Settings is null)
        {
            return;
        }

        Settings.Refresh(); // family or periods may have arrived from another device
        Current = Settings;
    }

    public void Dispose()
    {
        if (Sync is not null)
        {
            Sync.Received -= OnReceived;
        }

        _noticeTimer?.Dispose();
    }

    partial void OnCurrentChanged(ObservableObject value) => RefreshMember();

    internal void OnReceived(int changes)
    {
        _received += changes;
        ShowReceived();
    }

    private void OnScreenChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PaymentTrackingViewModel.IsDialogOpen))
        {
            OnPropertyChanged(nameof(CanSwitchScreens));
        }

        if (e.PropertyName == nameof(PaymentTrackingViewModel.IsDialogOpen) && !IsDialogOpen)
        {
            RefreshMember(); // members are edited in a dialog
            ShowReceived();
        }
    }

    /// <summary>Redraws the current screen with the received changes; waits while a dialog is open.</summary>
    private void ShowReceived()
    {
        if (_received == 0 || IsDialogOpen)
        {
            return;
        }

        var changes = _received;
        _received = 0;
        _store.Reload();
        RedrawCurrent();

        RefreshMember();
        SyncNotice = DisplayText.Format(Strings.Sync_Received, changes);
        _noticeTimer?.Dispose();
        _noticeTimer = _time.CreateTimer(_ => Sync?.Post(() => SyncNotice = null), null, NoticeDuration, Timeout.InfiniteTimeSpan);
    }

    private void RedrawCurrent()
    {
        if (Current == Dashboard)
        {
            Dashboard.Refresh();
        }
        else if (Current == PaymentTracking)
        {
            PaymentTracking.Rebuild();
        }
        else if (Current == Debts)
        {
            Debts.Refresh();
        }
        else if (Current == Assets)
        {
            Assets.Refresh();
        }
        else if (Settings is not null && Current == Settings)
        {
            Settings.Refresh();
        }
    }

    /// <summary>The window came back from the tray: the day may have changed meanwhile.</summary>
    internal void Resume()
    {
        if (!IsDialogOpen)
        {
            RedrawCurrent();
        }
    }

    /// <summary>
    /// A clicked notification: the payment's cell, the assets screen for a snapshot, else the dashboard. An open dialog
    /// is left as it is.
    /// </summary>
    internal void Open(Reminder? reminder)
    {
        if (IsDialogOpen)
        {
            return;
        }

        if (reminder is { Kind: ReminderKind.Snapshot })
        {
            ShowAssets();
        }
        else if (reminder?.Payable is { } payable)
        {
            ShowPaymentTracking();
            var year = _store.Calendar.YearOf(payable.Month);
            if (!PaymentTracking.SelectYear(year))
            {
                return;
            }

            switch (payable.Source)
            {
                case PayableSource.Item:
                    PaymentTracking.OpenDetails(new ItemId(payable.SourceId), payable.Month);
                    break;
                case PayableSource.Card:
                    PaymentTracking.OpenCardDetails(new CardId(payable.SourceId), payable.Month);
                    break;
                case PayableSource.Loan:
                    PaymentTracking.OpenLoanDetails(new LoanId(payable.SourceId), payable.Month);
                    break;
                default:
                    PaymentTracking.OpenDebtDetails(new PersonalDebtId(payable.SourceId), payable.Month);
                    break;
            }
        }
        else
        {
            ShowDashboard();
        }
    }

    private void RefreshMember() =>
        MemberText = _store.LoadFamilyMembers().FirstOrDefault(m => m.Id == _member) is { } member
            ? DisplayText.Format(Strings.Shell_ThisDevice, member.Name)
            : null;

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
