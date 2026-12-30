using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.App.Setup;
using HomeCoffer.Data;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Goals;
using HomeCoffer.Domain.Loans;
using HomeCoffer.Domain.Overview;
using HomeCoffer.Domain.Snapshots;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.App.ViewModels;

/// <summary>
/// The Dashboard, the app's start screen: one net worth card per valuation unit from the newest snapshot, or an
/// invitation to make the first snapshot; below them the summary boxes (this month, upcoming and overdue payments, debts).
/// </summary>
public sealed partial class DashboardViewModel : ObservableObject
{
    private readonly BudgetStore _store;
    private readonly TimeProvider _time;
    private readonly IRateSource _rates;
    private readonly Action _firstSnapshot;
    private readonly Action? _showPaymentTracking;
    private readonly Action? _showDebts;
    private readonly Action? _showAssets;
    private IReadOnlyDictionary<ValuationUnit, RateQuote>? _fetched;
    private DateOnly? _fetchedFor;

    private readonly int _upcomingDays;

    /// <summary>How many upcoming payments the box lists; the rest are counted.</summary>
    public const int UpcomingShown = 5;

    public DashboardViewModel(BudgetStore store, TimeProvider time, IRateSource? rates, Action firstSnapshot,
        Action? showPaymentTracking = null, Action? showDebts = null, Action? showAssets = null, Action<SnapshotId>? openSnapshot = null,
        int upcomingDays = DeviceSettings.DefaultReminderDays)
    {
        _upcomingDays = upcomingDays;
        Chart = new NetWorthChartViewModel(openSnapshot);
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _time = time ?? throw new ArgumentNullException(nameof(time));
        _rates = rates ?? NoRateSource.Instance;
        _firstSnapshot = firstSnapshot ?? throw new ArgumentNullException(nameof(firstSnapshot));
        _showPaymentTracking = showPaymentTracking;
        _showDebts = showDebts;
        _showAssets = showAssets;
        Refresh();
    }

    private DateOnly Today => DateOnly.FromDateTime(_time.GetLocalNow().DateTime);

    public ObservableCollection<NetWorthCardViewModel> Cards { get; } = [];

    private const int MonthsPage = 6;
    private IReadOnlyList<MonthLiquidChange> _months = [];
    private ValuationUnit? _chosenMonthsUnit;
    private WeightUnit _monthsWeight;
    private IReadOnlyList<Snapshot> _monthsSnapshots = [];
    private IReadOnlyDictionary<AssetId, Asset> _monthsAssets = new Dictionary<AssetId, Asset>();
    private int _monthsShown = MonthsPage;

    /// <summary>The units the monthly change card can be counted in.</summary>
    public ObservableCollection<ChartUnitChoice> MonthlyUnits { get; } = [];

    /// <summary>The main unit until another one is picked; the pick lasts while the app is open.</summary>
    [ObservableProperty]
    public partial ChartUnitChoice? SelectedMonthlyUnit { get; set; }

    partial void OnSelectedMonthlyUnitChanged(ChartUnitChoice? value)
    {
        // Refilling the list, or the card's view going away, clears the selection.
        if (value is null)
        {
            return;
        }

        var main = ValuationUnit.Of(UnitSettings.Main(_store));
        // The main unit is not held on to, so the card follows a change of it in the settings.
        _chosenMonthsUnit = value.Unit == main ? null : value.Unit;
        CountMonths();
    }

    /// <summary>The monthly change of the liquid figures in the selected unit, newest month first.</summary>
    public ObservableCollection<MonthlyChangeRowViewModel> MonthlyChanges { get; } = [];

    [ObservableProperty]
    public partial bool HasMonthlyChanges { get; private set; }

    [ObservableProperty]
    public partial bool HasMoreMonths { get; private set; }

    [RelayCommand]
    private void ShowMoreMonths()
    {
        _monthsShown += MonthsPage;
        ShowMonths();
    }

    private void SetMonthlyUnits(IReadOnlyList<ValuationUnit> units, ValuationUnit main)
    {
        var chosen = _chosenMonthsUnit is { } picked && units.Contains(picked) ? picked : main;
        ChartUnitChoice[] choices = [.. units.Select(u => new ChartUnitChoice(u, SnapshotText.Unit(u, _monthsWeight)))];
        if (!MonthlyUnits.SequenceEqual(choices))
        {
            MonthlyUnits.Clear();
            foreach (var choice in choices)
            {
                MonthlyUnits.Add(choice);
            }
        }

        SelectedMonthlyUnit = MonthlyUnits.FirstOrDefault(c => c.Unit == chosen);
        // The selection may not have changed, the snapshots behind it may have.
        CountMonths();
    }

    private void CountMonths()
    {
        if (SelectedMonthlyUnit is not { } selected)
        {
            return;
        }

        _months = MonthlyLiquidChanges.Of(selected.Unit, _monthsSnapshots, _monthsAssets, _store.Calendar);
        ShowMonths();
    }

    private void ShowMonths()
    {
        if (SelectedMonthlyUnit is not { Unit: var unit })
        {
            return;
        }

        MonthlyChanges.Clear();
        foreach (var row in _months.Take(_monthsShown).SelectMany(m => MonthlyChangeRowViewModel.Of(m, unit, _monthsWeight)))
        {
            MonthlyChanges.Add(row);
        }

        HasMonthlyChanges = _months.Count > 0;
        HasMoreMonths = _months.Count > _monthsShown;
    }

    /// <summary>The first row: the net worth cards, then the monthly change card when there is one.</summary>
    public ObservableCollection<object> TopCards { get; } = [];

    /// <summary>One card per goal, below the net worth cards.</summary>
    public ObservableCollection<GoalCardViewModel> Goals { get; } = [];

    public bool HasNoGoals => Goals.Count == 0;

    /// <summary>The open add/change form, or null.</summary>
    [ObservableProperty]
    public partial GoalEditorViewModel? GoalEditor { get; private set; }

    [RelayCommand]
    private void AddGoal() => OpenGoalEditor(null);

    private void OpenGoalEditor(Goal? goal)
    {
        var main = ValuationUnit.Of(UnitSettings.Main(_store));
        var units = UnitSettings.Units(_store, main.AsCurrency);
        GoalEditor = new GoalEditorViewModel(goal, units, UnitSettings.Weight(_store, main.AsCurrency), main, Today,
            (saved, isNew) =>
            {
                if (isNew)
                {
                    _store.AddGoal(saved);
                }
                else
                {
                    _store.UpdateGoal(saved);
                }

                GoalEditor = null;
                BuildGoals(_store.LoadSnapshots());
            },
            id =>
            {
                _store.DeleteGoal(id);
                GoalEditor = null;
                BuildGoals(_store.LoadSnapshots());
            },
            () => GoalEditor = null);
    }

    private void BuildGoals(IReadOnlyList<Snapshot> snapshots)
    {
        var main = UnitSettings.Main(_store);
        var weight = UnitSettings.Weight(_store, main);
        var assets = _store.LoadAssetStates().ToDictionary(s => s.Asset.Id, s => s.Asset);
        var stored = _store.LoadGoals();
        Chart.SetGoals(stored);
        Goals.Clear();
        foreach (var goal in stored)
        {
            Goals.Add(new GoalCardViewModel(GoalProgressCalculator.Of(goal, snapshots, assets), weight, OpenGoalEditor));
        }

        OnPropertyChanged(nameof(HasNoGoals));
    }

    /// <summary>The net worth history chart below the cards.</summary>
    public NetWorthChartViewModel Chart { get; }

    [ObservableProperty]
    public partial bool HasNoSnapshots { get; private set; }

    /// <summary>"Last snapshot: 1 June 2026"; empty without snapshots.</summary>
    [ObservableProperty]
    public partial string LastSnapshotText { get; private set; } = "";

    /// <summary>Today's rates are being fetched once per day the screen is shown; completes when they are in.</summary>
    internal Task RatesFetched { get; private set; } = Task.CompletedTask;

    [RelayCommand]
    private void FirstSnapshot() => _firstSnapshot();

    [RelayCommand]
    private void ShowPaymentTracking() => _showPaymentTracking?.Invoke();

    [RelayCommand]
    private void ShowDebts() => _showDebts?.Invoke();

    [RelayCommand]
    private void ShowAssets() => _showAssets?.Invoke();

    /// <summary>"This month (June)".</summary>
    [ObservableProperty]
    public partial string ThisMonthTitle { get; private set; } = "";

    public ObservableCollection<MonthTotalsRowViewModel> ThisMonth { get; } = [];

    public string UpcomingTitle => DisplayText.Format(Strings.Dashboard_Upcoming, _upcomingDays);

    public string NoUpcomingText => DisplayText.Format(Strings.Dashboard_NoUpcoming, _upcomingDays);

    public ObservableCollection<UpcomingRowViewModel> Upcoming { get; } = [];

    /// <summary>The upcoming payments added up per currency; empty without any.</summary>
    [ObservableProperty]
    public partial string UpcomingTotalText { get; private set; } = "";

    /// <summary>"+3 more"; null when every upcoming payment is listed.</summary>
    [ObservableProperty]
    public partial string? MoreUpcomingText { get; private set; }

    /// <summary>"Payments: 3"; null when nothing is overdue.</summary>
    [ObservableProperty]
    public partial string? OverdueCountText { get; private set; }

    [ObservableProperty]
    public partial string OverdueTotalText { get; private set; } = "";

    public ObservableCollection<DebtTotalsViewModel> Debts { get; } = [];

    /// <summary>The "My assets" box: gain or loss per cost currency.</summary>
    public ObservableCollection<GainRowViewModel> Gains { get; } = [];

    /// <summary>Recounts the cards from the stored snapshots; fetches today's rates the first time each day.</summary>
    internal void Refresh()
    {
        var snapshots = _store.LoadSnapshots();
        HasNoSnapshots = snapshots.Count == 0;
        LastSnapshotText = HasNoSnapshots
            ? ""
            : DisplayText.Format(Strings.Dashboard_LastSnapshot, DisplayText.LongDate(snapshots.Max(s => s.Date)));
        Build(snapshots);
        BuildGoals(snapshots);
        BuildBoxes();
        if (!HasNoSnapshots && _fetchedFor != Today)
        {
            Fetch(Today);
        }
    }

    private void Fetch(DateOnly day)
    {
        _fetchedFor = day;
        RatesFetched = Run();

        async Task Run()
        {
            var quotes = await _rates.FetchAsync(day, CancellationToken.None).ConfigureAwait(true);
            if (quotes.Count > 0)
            {
                _fetched = quotes;
                Build(_store.LoadSnapshots());
            }
        }
    }

    private void BuildBoxes()
    {
        var calendar = _store.Calendar;
        var today = Today;
        var month = calendar.MonthOf(today);
        var year = calendar.YearOf(month);
        ThisMonthTitle = DisplayText.Format(Strings.Dashboard_ThisMonth, DisplayText.MonthLong(month));
        var instalments = LoanRows.Build(year, _store.LoadLoanStates(), today, calendar, showAll: false).InstalmentLines;
        var grid = PaymentGrid.Build(year, _store.LoadItems(), _store.LoadGroups(), _store.LoadRecords(year), today, calendar,
            extraExpenseLines: instalments);
        var totals = grid.MonthTotals[year.Months.ToList().IndexOf(month)];
        ThisMonth.Clear();
        foreach (var currency in totals.Currencies)
        {
            ThisMonth.Add(new MonthTotalsRowViewModel(totals.For(currency)));
        }

        var sources = SnapshotData.Sources(_store);
        var horizon = today.AddDays(_upcomingDays);
        var payables = Payables.Through(calendar.MonthOf(horizon), sources, today, calendar);
        var upcoming = payables
            .Where(p => p.Status == CellStatus.Planned && p.DueDate is { } due && due >= today && due <= horizon)
            .OrderBy(p => p.DueDate)
            .ThenBy(p => p.Name, StringComparer.CurrentCulture)
            .ToArray();
        Upcoming.Clear();
        foreach (var payable in upcoming.Take(UpcomingShown))
        {
            Upcoming.Add(new UpcomingRowViewModel(payable));
        }

        UpcomingTotalText = CurrencyAmounts.Text(upcoming.Select(p => p.Amount));
        MoreUpcomingText = upcoming.Length > UpcomingShown ? DisplayText.Format(Strings.Dashboard_MoreUpcoming, upcoming.Length - UpcomingShown) : null;

        var overdue = payables.Where(p => p.Status == CellStatus.Overdue).ToArray();
        OverdueCountText = overdue.Length == 0 ? null : DisplayText.Format(Strings.Dashboard_OverdueCount, overdue.Length);
        OverdueTotalText = CurrencyAmounts.Text(overdue.Select(p => p.Amount));

        Debts.Clear();
        foreach (var debt in DebtSummary.Of(sources, today, calendar).Where(d => !d.Total.IsZero || !d.ThisMonth.IsZero))
        {
            Debts.Add(new DebtTotalsViewModel(debt));
        }

        Gains.Clear();
        foreach (var gain in AssetGains.Summarize(_store.LoadAssetStates(), today))
        {
            Gains.Add(new GainRowViewModel(gain));
        }
    }

    private void Build(IReadOnlyList<Snapshot> snapshots)
    {
        var main = ValuationUnit.Of(UnitSettings.Main(_store));
        var units = UnitSettings.Units(_store, main.AsCurrency);
        var assets = _store.LoadAssetStates().ToDictionary(s => s.Asset.Id, s => s.Asset);
        var yearStart = _store.Calendar.RangeOf(_store.Calendar.YearOf(Today)).Start;
        var today = _fetched is null ? null : NetWorthCards.TodaysRates(snapshots, _fetched);
        Chart.Load(snapshots, units, main, assets, UnitSettings.Weight(_store, main.AsCurrency), _store.LoadFamilyMembers());
        _monthsSnapshots = snapshots;
        _monthsAssets = assets;
        _monthsWeight = UnitSettings.Weight(_store, main.AsCurrency);
        SetMonthlyUnits(units, main);
        Cards.Clear();
        foreach (var card in NetWorthCards.Of([.. units.Where(u => u == main), .. units.Where(u => u != main)], snapshots, assets, yearStart, today))
        {
            Cards.Add(new NetWorthCardViewModel(card, UnitSettings.Weight(_store, main.AsCurrency)));
        }

        TopCards.Clear();
        foreach (var card in Cards)
        {
            TopCards.Add(card);
        }

        if (HasMonthlyChanges)
        {
            TopCards.Add(new MonthlyChangeCardViewModel(this));
        }
    }
}

/// <summary>A net worth card's texts; a figure that cannot be counted reads "—".</summary>
public sealed class NetWorthCardViewModel(NetWorthCard card, WeightUnit weight = WeightUnit.Gram)
{
    private const string Missing = "—";

    public string Title { get; } = SnapshotText.Unit(card.Unit, weight);

    public string GrossText { get; } = card.Latest is { } t ? SnapshotText.Amount(t.TotalAssets, card.Unit, weight) : Missing;

    public string NetText { get; } = card.Latest is { } t ? SnapshotText.Amount(t.NetWorth, card.Unit, weight) : Missing;

    /// <summary>Liquid accounts and receivables.</summary>
    public string LiquidGrossText { get; } = card.Latest is { } l ? SnapshotText.Amount(l.LiquidAssets, card.Unit, weight) : Missing;

    /// <summary>The liquid figure minus the short-term debts (loans' remaining principal is not subtracted).</summary>
    public string LiquidNetText { get; } = card.Latest is { } l ? SnapshotText.Amount(l.LiquidNet, card.Unit, weight) : Missing;

    /// <summary>"Net at today's rates: 97,800 USD"; null until today's rates are fetched.</summary>
    public string? TodayText { get; } = card.NetAtTodaysRates is { } net
        ? DisplayText.Format(Strings.Dashboard_NetToday, SnapshotText.Amount(net, card.Unit, weight))
        : null;

    /// <summary>"Since previous snapshot: ▲ 2,400 USD (2.5%)"; null without a change to show.</summary>
    public string? SincePreviousText { get; } = Change(Strings.Dashboard_SincePrevious, card.SincePrevious, card.Unit, weight);

    public bool SincePreviousIsDown { get; } = card.SincePrevious?.Amount < 0;

    public string? SinceYearStartText { get; } = Change(Strings.Dashboard_SinceYearStart, card.SinceYearStart, card.Unit, weight);

    public bool SinceYearStartIsDown { get; } = card.SinceYearStart?.Amount < 0;

    /// <summary>"▲ 2,400 USD (2.5%)", "▼ 45 g gold (3.3%)", or "0 USD" without an arrow.</summary>
    internal static string? Change(string label, NetWorthChange? change, ValuationUnit unit, WeightUnit weight = WeightUnit.Gram)
    {
        if (change is null)
        {
            return null;
        }

        var arrow = change.Amount > 0 ? "▲ " : change.Amount < 0 ? "▼ " : "";
        var text = arrow + SnapshotText.Amount(Math.Abs(change.Amount), unit, weight);
        if (change.Percent is { } percent && change.Amount != 0)
        {
            text = DisplayText.Format(Strings.Dashboard_ChangePercent, text, Math.Abs(Math.Round(percent, 1)).ToString("0.#", CultureInfo.CurrentCulture));
        }

        return DisplayText.Format(label, text);
    }
}
