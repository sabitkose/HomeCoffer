using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Goals;
using HomeCoffer.Domain.Family;
using HomeCoffer.Domain.Snapshots;

namespace HomeCoffer.App.ViewModels;

/// <summary>A unit the chart can be drawn in.</summary>
/// <summary>A goal's target line on the chart.</summary>
public sealed record GoalLine(decimal Target, string Label);

public sealed record ChartUnitChoice(ValuationUnit Unit, string Title)
{
    public override string ToString() => Title;
}

/// <summary>A time range the chart can show.</summary>
public sealed record ChartRangeChoice(ChartRange Range, string Title)
{
    public override string ToString() => Title;
}

/// <summary>One row of the "show as table" view: a date and one cell per column.</summary>
public sealed record ChartTableRow(string Date, IReadOnlyList<string> Cells);

/// <summary>What the chart draws.</summary>
public enum ChartMode
{
    Totals,
    Breakdown,
    Compare,
}

/// <summary>A view the chart can be switched to.</summary>
public sealed record ChartModeChoice(ChartMode Mode, string Title)
{
    public override string ToString() => Title;
}

/// <summary>A snapshot's place on the chart's date axis: what hovering, arrow keys and clicking address.</summary>
public sealed record ChartMark(SnapshotId Snapshot, DateOnly Date);

/// <summary>
/// The Dashboard's net worth history chart over the chosen range: single unit (gross, net, optional debt and liquid net
/// lines, linear or logarithmic), breakdown (stacked subtotals) or comparison (every unit as percent change); optionally
/// narrowed to one owner's accounts. Also readable as a table and as a one-sentence summary.
/// </summary>
public sealed partial class NetWorthChartViewModel : ObservableObject
{
    private IReadOnlyList<Snapshot> _allSnapshots = [];
    private IReadOnlyList<Snapshot> _snapshots = [];
    private IReadOnlyDictionary<AssetId, Asset> _assets = new Dictionary<AssetId, Asset>();
    private WeightUnit _weight;
    private bool _loading;
    private readonly Action<SnapshotId>? _openSnapshot;
    private IReadOnlyList<ValuationUnit> _units = [];
    private IReadOnlyList<ComparisonLine> _compareLines = [];

    public NetWorthChartViewModel(Action<SnapshotId>? openSnapshot = null)
    {
        _openSnapshot = openSnapshot;
        Modes =
        [
            new(ChartMode.Totals, Strings.Chart_ModeSingle), new(ChartMode.Breakdown, Strings.Chart_ModeBreakdown),
            new(ChartMode.Compare, Strings.Chart_ModeCompare),
        ];
        SelectedMode = Modes[0];
        Ranges =
        [
            new(ChartRange.OneYear, Strings.Chart_Range1), new(ChartRange.ThreeYears, Strings.Chart_Range3),
            new(ChartRange.FiveYears, Strings.Chart_Range5), new(ChartRange.All, Strings.Chart_RangeAll),
        ];
        SelectedRange = Ranges[0];
    }

    public IReadOnlyList<ChartRangeChoice> Ranges { get; }

    public IReadOnlyList<ChartModeChoice> Modes { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSingle), nameof(IsBreakdown), nameof(IsCompare), nameof(CanScale), nameof(CanDebt), nameof(PicksUnit))]
    public partial ChartModeChoice SelectedMode { get; set; }

    public bool IsSingle => SelectedMode.Mode == ChartMode.Totals;

    public bool IsBreakdown => SelectedMode.Mode == ChartMode.Breakdown;

    public bool IsCompare => SelectedMode.Mode == ChartMode.Compare;

    /// <summary>The comparison view is already in percent and has no unit to pick.</summary>
    public bool PicksUnit => !IsCompare;

    /// <summary>Log scale only makes sense for the lines of the single view.</summary>
    public bool CanScale => IsSingle;

    /// <summary>Debt and liquid net lines: single view without an owner filter (debts have no owner).</summary>
    public bool CanDebt => IsSingle && !IsFiltered;

    /// <summary>Everyone, each family member, then shared; offered once the household has family members.</summary>
    public ObservableCollection<OwnerFilterOption> OwnerFilters { get; } = [];

    [ObservableProperty]
    public partial bool HasOwnerFilter { get; private set; }

    [ObservableProperty]
    public partial OwnerFilterOption? OwnerFilter { get; set; }

    /// <summary>An owner is chosen: only gross values of their accounts are drawn.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanDebt))]
    public partial bool IsFiltered { get; private set; }

    [ObservableProperty]
    public partial string? FilterBannerText { get; private set; }

    [ObservableProperty]
    public partial bool ShowLiquid { get; set; }

    /// <summary>The comparison lines, one per unit; empty outside the comparison view.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<ComparisonLine> Lines { get; private set; } = [];

    /// <summary>The dates the chart can be pointed at, oldest first.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<ChartMark> Marks { get; private set; } = [];

    /// <summary>The chart's own title for a comparison unit, for legends.</summary>
    public string UnitTitle(ValuationUnit unit) => SnapshotText.Unit(unit, _weight);

    public ObservableCollection<ChartUnitChoice> Units { get; } = [];

    [ObservableProperty]
    public partial ChartUnitChoice? SelectedUnit { get; set; }

    [ObservableProperty]
    public partial ChartRangeChoice SelectedRange { get; set; }

    [ObservableProperty]
    public partial bool ShowDebt { get; set; }

    [ObservableProperty]
    public partial bool IsLog { get; set; }

    [ObservableProperty]
    public partial bool ShowTable { get; set; }

    /// <summary>The points drawn, oldest first; fewer than two draw no chart.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<NetWorthPoint> Points { get; private set; } = [];

    /// <summary>False without any snapshot: the whole box stays hidden.</summary>
    [ObservableProperty]
    public partial bool HasSnapshots { get; private set; }

    /// <summary>Whether the chart (or table) has enough snapshots to show.</summary>
    [ObservableProperty]
    public partial bool HasChart { get; private set; }

    [ObservableProperty]
    public partial bool SuggestLog { get; private set; }

    [ObservableProperty]
    public partial string SummaryText { get; private set; } = "";

    public ObservableCollection<ChartTableRow> Rows { get; } = [];

    /// <summary>The table's column headers after the date; they change with the view.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<string> TableHeaders { get; private set; } = [];

    public string ToggleTableText => ShowTable ? Strings.Chart_HideTable : Strings.Chart_ShowTable;

    /// <summary>The unit the chart is drawn in, for formatting amounts; null without a choice.</summary>
    public ValuationUnit? Unit => SelectedUnit?.Unit;

    internal WeightUnit Weight => _weight;

    private IReadOnlyList<Goal> _goals = [];

    /// <summary>Goals measured in the shown unit, drawn as dashed horizontal lines in the single view (not while an owner filter is on).</summary>
    internal IReadOnlyList<GoalLine> GoalLines { get; private set; } = [];

    /// <summary>Sets the goals the chart can draw and redraws.</summary>
    internal void SetGoals(IReadOnlyList<Goal> goals)
    {
        _goals = goals;
        Rebuild();
    }

    /// <summary>Loads the snapshots and units; keeps the chosen unit and range when they still exist.</summary>
    internal void Load(IReadOnlyList<Snapshot> snapshots, IReadOnlyList<ValuationUnit> units, ValuationUnit main,
        IReadOnlyDictionary<AssetId, Asset> assets, WeightUnit weight, IReadOnlyList<FamilyMember>? members = null)
    {
        _allSnapshots = snapshots;
        HasSnapshots = snapshots.Count > 0;
        _assets = assets;
        _weight = weight;
        _units = units;
        _loading = true;
        RefreshOwnerFilters(members ?? []);
        var previous = SelectedUnit?.Unit;
        Units.Clear();
        foreach (var unit in units)
        {
            Units.Add(new ChartUnitChoice(unit, SnapshotText.Unit(unit, weight)));
        }

        SelectedUnit = Units.FirstOrDefault(u => u.Unit == previous) ?? Units.FirstOrDefault(u => u.Unit == main) ?? Units.FirstOrDefault();
        _loading = false;
        Rebuild();
    }

    partial void OnSelectedUnitChanged(ChartUnitChoice? value) => Rebuild();

    partial void OnSelectedRangeChanged(ChartRangeChoice value) => Rebuild();

    partial void OnSelectedModeChanged(ChartModeChoice value) => Rebuild();

    partial void OnOwnerFilterChanged(OwnerFilterOption? value) => Rebuild();

    partial void OnShowTableChanged(bool value) => OnPropertyChanged(nameof(ToggleTableText));

    partial void OnIsLogChanged(bool value) => SuggestLog = IsSingle && !value && NetWorthSeries.SuggestsLogScale(Points);

    /// <summary>Opens the snapshot at <paramref name="index"/> of <see cref="Marks"/> on the Net worth history screen.</summary>
    public void Open(int index)
    {
        if (index >= 0 && index < Marks.Count)
        {
            _openSnapshot?.Invoke(Marks[index].Snapshot);
        }
    }

    private void RefreshOwnerFilters(IReadOnlyList<FamilyMember> members)
    {
        var kept = OwnerFilter;
        OwnerFilters.Clear();
        OwnerFilters.Add(new OwnerFilterOption(true, null, Strings.Assets_AllOwners));
        foreach (var member in members)
        {
            OwnerFilters.Add(new OwnerFilterOption(false, member.Id, member.Name));
        }

        OwnerFilters.Add(new OwnerFilterOption(false, null, Strings.Owner_Shared));
        HasOwnerFilter = members.Count > 0;
        OwnerFilter = HasOwnerFilter
            ? OwnerFilters.FirstOrDefault(o => o.Everyone == kept?.Everyone && o.Member == kept?.Member) ?? OwnerFilters[0]
            : OwnerFilters[0];
    }

    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private void ClearFilter() => OwnerFilter = OwnerFilters.FirstOrDefault();

    private void Rebuild()
    {
        if (_loading)
        {
            return;
        }

        Rows.Clear();
        var filter = OwnerFilter is { Everyone: false } chosen ? chosen : null;
        IsFiltered = filter is not null;
        FilterBannerText = filter is null ? null : DisplayText.Format(Strings.Chart_FilterBanner, filter.Label);
        _snapshots = filter is null
            ? _allSnapshots
            : [.. _allSnapshots.Select(s => SnapshotTable.AccountsOnly(s, _assets, filter.Keeps)).OfType<Snapshot>()];
        _compareLines = [];
        GoalLines = [];
        Lines = [];
        Points = [];
        Marks = [];
        HasChart = false;
        SuggestLog = false;
        SummaryText = "";
        TableHeaders = [];
        if (IsCompare)
        {
            RebuildCompare();
            return;
        }

        if (SelectedUnit is not { } choice)
        {
            return;
        }

        var points = NetWorthSeries.Of(_snapshots, choice.Unit, SelectedRange.Range, _assets);
        Points = points;
        GoalLines = IsSingle && !IsFiltered
            ? [.. _goals.Where(g => g.Unit == choice.Unit).Select(g => new GoalLine(g.Target,
                DisplayText.Format(Strings.Goals_ChartLine, GoalMetricOption.NameOf(g.Metric), Money(g.Target))))]
            : [];
        // The view redraws when Marks changes, so HasChart has to be current by then.
        HasChart = points.Count >= 2;
        Marks = [.. points.Select(p => new ChartMark(p.Snapshot, p.Date))];
        SuggestLog = IsSingle && !IsLog && !IsFiltered && NetWorthSeries.SuggestsLogScale(points);
        if (IsBreakdown)
        {
            TableHeaders = [Strings.Chart_Money, Strings.Chart_Investments, Strings.Chart_Valuables, Strings.Chart_Receivables];
            foreach (var p in points)
            {
                Rows.Add(new ChartTableRow(DisplayText.Date(p.Date), [Money(p.MoneyAssets), Money(p.Investments), Money(p.Valuables), Money(p.Receivables)]));
            }
        }
        else if (IsFiltered)
        {
            TableHeaders = [Strings.Chart_Gross];
            foreach (var p in points)
            {
                Rows.Add(new ChartTableRow(DisplayText.Date(p.Date), [Money(p.Gross)]));
            }
        }
        else
        {
            TableHeaders = [Strings.Chart_Gross, Strings.Chart_Debt, Strings.Chart_Net, Strings.Chart_LiquidNet];
            foreach (var p in points)
            {
                Rows.Add(new ChartTableRow(DisplayText.Date(p.Date), [Money(p.Gross), Money(p.Debt), Money(p.Net), Money(p.LiquidNet)]));
            }
        }

        SummaryText = Summary(points);
    }

    private void RebuildCompare()
    {
        var lines = NetWorthSeries.Compare(_snapshots, _units, SelectedRange.Range, _assets, gross: IsFiltered);
        _compareLines = lines;
        Lines = lines;
        var marks = lines.SelectMany(l => l.Points).GroupBy(p => p.Date).OrderBy(g => g.Key).Select(g => new ChartMark(g.First().Snapshot, g.Key)).ToArray();
        HasChart = lines.Count > 0 && marks.Length >= 2;
        Marks = marks;
        TableHeaders = [.. lines.Select(l => UnitTitle(l.Unit))];
        foreach (var mark in marks)
        {
            Rows.Add(new ChartTableRow(DisplayText.Date(mark.Date), [.. lines.Select(l => Percent(l.Points.FirstOrDefault(p => p.Date == mark.Date)))]));
        }

        if (HasChart)
        {
            var parts = lines.Select(l => $"{UnitTitle(l.Unit)} {Percent(l.Points[^1])}");
            SummaryText = DisplayText.Format(Strings.Chart_SummaryCompare, DisplayText.Date(marks[0].Date), string.Join(", ", parts));
        }
    }

    /// <summary>"+40%", "−8%" or "—" for a unit without a figure on that date.</summary>
    private static string Percent(ComparisonPoint? p)
    {
        if (p is null)
        {
            return "—";
        }

        var value = Math.Round(p.Percent, 1);
        var text = Math.Abs(value).ToString("0.#", CultureInfo.CurrentCulture) + "%";
        return value > 0 ? "+" + text : value < 0 ? "−" + text : text;
    }

    /// <summary>The hover text of the date at <paramref name="index"/> of <see cref="Marks"/>.</summary>
    public string HoverAt(int index)
    {
        var mark = Marks[index];
        var date = DisplayText.Date(mark.Date);
        if (IsCompare)
        {
            var parts = _compareLines.Select(l => $"{UnitTitle(l.Unit)} {Percent(l.Points.FirstOrDefault(p => p.Date == mark.Date))}");
            return DisplayText.Format(Strings.Chart_HoverCompare, date, string.Join(", ", parts));
        }

        var p = Points[index];
        if (IsBreakdown)
        {
            return DisplayText.Format(Strings.Chart_HoverBreakdown, date, Money(p.MoneyAssets), Money(p.Investments), Money(p.Valuables), Money(p.Receivables));
        }

        if (IsFiltered)
        {
            return DisplayText.Format(Strings.Chart_HoverGross, date, Money(p.Gross));
        }

        return DisplayText.Format(Strings.Chart_Hover, date, Money(p.Gross), Money(p.Debt), Money(p.Net)) +
               (ShowLiquid ? DisplayText.Format(Strings.Chart_HoverLiquid, Money(p.LiquidNet)) : "");
    }

    /// <summary>An axis label or table figure in the chart's unit.</summary>
    public string Money(decimal amount) => SelectedUnit is { } c ? SnapshotText.Amount(amount, c.Unit, _weight) : "";

    /// <summary>Net worth is summarised, or gross when debts are hidden (an owner filter) or the view stacks assets.</summary>
    private string Summary(IReadOnlyList<NetWorthPoint> points)
    {
        if (points.Count == 0)
        {
            return "";
        }

        var gross = IsFiltered || IsBreakdown;
        var first = gross ? points[0].Gross : points[0].Net;
        var last = gross ? points[^1].Gross : points[^1].Net;
        var from = DisplayText.Date(points[0].Date);
        var to = DisplayText.Date(points[^1].Date);
        if (points.Count == 1 || first == last)
        {
            return DisplayText.Format(gross ? Strings.Chart_SummaryGrossFlat : Strings.Chart_SummaryFlat, Money(last), from, to);
        }

        var up = last > first;
        var percent = first == 0 ? "—" : Math.Abs(Math.Round((last - first) / Math.Abs(first) * 100m, 0)).ToString("0", CultureInfo.CurrentCulture);
        var format = gross ? (up ? Strings.Chart_SummaryGrossUp : Strings.Chart_SummaryGrossDown) : (up ? Strings.Chart_SummaryUp : Strings.Chart_SummaryDown);
        return DisplayText.Format(format, Money(first), Money(last), from, to, percent);
    }
}
