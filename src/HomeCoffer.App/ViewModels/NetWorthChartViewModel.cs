using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Snapshots;

namespace HomeCoffer.App.ViewModels;

/// <summary>A unit the chart can be drawn in.</summary>
public sealed record ChartUnitChoice(ValuationUnit Unit, string Title)
{
    public override string ToString() => Title;
}

/// <summary>A time range the chart can show.</summary>
public sealed record ChartRangeChoice(ChartRange Range, string Title)
{
    public override string ToString() => Title;
}

/// <summary>One row of the "show as table" view.</summary>
public sealed record ChartTableRow(string Date, string Gross, string Debt, string Net);

/// <summary>
/// The Dashboard's net worth history chart, single-unit view: gross and net lines and an optional total debt line in the
/// chosen unit over the chosen range, linear or logarithmic, also readable as a table and as a one-sentence summary.
/// </summary>
public sealed partial class NetWorthChartViewModel : ObservableObject
{
    private IReadOnlyList<Snapshot> _snapshots = [];
    private IReadOnlyDictionary<AssetId, Asset> _assets = new Dictionary<AssetId, Asset>();
    private WeightUnit _weight;
    private bool _loading;

    public NetWorthChartViewModel()
    {
        Ranges =
        [
            new(ChartRange.OneYear, Strings.Chart_Range1), new(ChartRange.ThreeYears, Strings.Chart_Range3),
            new(ChartRange.FiveYears, Strings.Chart_Range5), new(ChartRange.All, Strings.Chart_RangeAll),
        ];
        SelectedRange = Ranges[0];
    }

    public IReadOnlyList<ChartRangeChoice> Ranges { get; }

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

    public string ToggleTableText => ShowTable ? Strings.Chart_HideTable : Strings.Chart_ShowTable;

    /// <summary>The unit the chart is drawn in, for formatting amounts; null without a choice.</summary>
    public ValuationUnit? Unit => SelectedUnit?.Unit;

    internal WeightUnit Weight => _weight;

    /// <summary>Loads the snapshots and units; keeps the chosen unit and range when they still exist.</summary>
    internal void Load(IReadOnlyList<Snapshot> snapshots, IReadOnlyList<ValuationUnit> units, ValuationUnit main,
        IReadOnlyDictionary<AssetId, Asset> assets, WeightUnit weight)
    {
        _snapshots = snapshots;
        HasSnapshots = snapshots.Count > 0;
        _assets = assets;
        _weight = weight;
        _loading = true;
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

    partial void OnShowTableChanged(bool value) => OnPropertyChanged(nameof(ToggleTableText));

    private void Rebuild()
    {
        if (_loading)
        {
            return;
        }

        Rows.Clear();
        if (SelectedUnit is not { } choice)
        {
            Points = [];
            HasChart = false;
            SuggestLog = false;
            SummaryText = "";
            return;
        }

        var unit = choice.Unit;
        var points = NetWorthSeries.Of(_snapshots, unit, SelectedRange.Range, _assets);
        Points = points;
        HasChart = points.Count >= 2;
        SuggestLog = !IsLog && NetWorthSeries.SuggestsLogScale(points);
        foreach (var p in points)
        {
            Rows.Add(new ChartTableRow(DisplayText.Date(p.Date), Money(p.Gross), Money(p.Debt), Money(p.Net)));
        }

        SummaryText = Summary(points);
    }

    partial void OnIsLogChanged(bool value) => SuggestLog = !value && NetWorthSeries.SuggestsLogScale(Points);

    /// <summary>The hover text of a point: its date, gross, debt and net.</summary>
    public string HoverText(NetWorthPoint p) =>
        DisplayText.Format(Strings.Chart_Hover, DisplayText.Date(p.Date), Money(p.Gross), Money(p.Debt), Money(p.Net));

    /// <summary>An axis label or table figure in the chart's unit.</summary>
    public string Money(decimal amount) => SelectedUnit is { } c ? SnapshotText.Amount(amount, c.Unit, _weight) : "";

    private string Summary(IReadOnlyList<NetWorthPoint> points)
    {
        if (points.Count == 0)
        {
            return "";
        }

        var first = points[0];
        var last = points[^1];
        if (points.Count == 1 || first.Net == last.Net)
        {
            return DisplayText.Format(Strings.Chart_SummaryFlat, Money(last.Net), DisplayText.Date(first.Date), DisplayText.Date(last.Date));
        }

        var up = last.Net > first.Net;
        var percent = first.Net == 0 ? "—" : Math.Abs(Math.Round((last.Net - first.Net) / Math.Abs(first.Net) * 100m, 0)).ToString("0", CultureInfo.CurrentCulture);
        return DisplayText.Format(up ? Strings.Chart_SummaryUp : Strings.Chart_SummaryDown, Money(first.Net), Money(last.Net),
            DisplayText.Date(first.Date), DisplayText.Date(last.Date), percent);
    }
}
