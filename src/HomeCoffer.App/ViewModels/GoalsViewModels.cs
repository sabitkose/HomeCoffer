using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Goals;
using HomeCoffer.Domain.Snapshots;

namespace HomeCoffer.App.ViewModels;

/// <summary>The three totals a goal can measure, with their display names.</summary>
public sealed record GoalMetricOption(GoalMetric Metric, string Name)
{
    public static IReadOnlyList<GoalMetricOption> All { get; } =
    [
        new(GoalMetric.NetWorth, Strings.Goals_MetricNet),
        new(GoalMetric.GrossAssets, Strings.Goals_MetricGross),
        new(GoalMetric.LiquidNet, Strings.Goals_MetricLiquid),
    ];

    public static string NameOf(GoalMetric metric) => All.First(o => o.Metric == metric).Name;

    public override string ToString() => Name;
}

/// <summary>A goal's dashboard card: progress bar, share and the forecast sentence.</summary>
public sealed partial class GoalCardViewModel
{
    private readonly Action<Goal> _edit;

    internal GoalCardViewModel(GoalProgress progress, WeightUnit weight, Action<Goal> edit)
    {
        _edit = edit;
        Goal = progress.Goal;
        Title = DisplayText.Format(Strings.Goals_CardTitle, GoalMetricOption.NameOf(Goal.Metric),
            SnapshotText.Amount(Goal.Target, Goal.Unit, weight), DisplayText.LongDate(Goal.Date));
        Bar = (double)Math.Clamp(progress.Percent ?? 0m, 0m, 100m);
        PercentText = progress.Percent is { } p ? DisplayText.Format(Strings.Goals_Percent, p.ToString("0.#", System.Globalization.CultureInfo.CurrentCulture)) : "—";
        CurrentText = progress.Current is { } c ? SnapshotText.Amount(c, Goal.Unit, weight) : Strings.Goals_NoSnapshot;
        ForecastText = progress.Forecast switch
        {
            GoalForecast.Reached => Strings.Goals_Reached,
            GoalForecast.OnPace => DisplayText.Format(Strings.Goals_OnPace, DisplayText.LongDate(progress.ReachDate!.Value)),
            GoalForecast.Unreachable => Strings.Goals_Unreachable,
            _ => Strings.Goals_NoPace,
        };
        IsLate = progress.LateForTarget || progress.Forecast == GoalForecast.Unreachable;
        IsReached = progress.Forecast == GoalForecast.Reached;
    }

    public Goal Goal { get; }

    public string Title { get; }

    /// <summary>The progress bar's fill, 0–100.</summary>
    public double Bar { get; }

    public string PercentText { get; }

    public string CurrentText { get; }

    public string ForecastText { get; }

    /// <summary>The forecast falls after the goal's date, or there is none: shown in the warning colour.</summary>
    public bool IsLate { get; }

    public bool IsReached { get; }

    [RelayCommand]
    private void Edit() => _edit(Goal);
}

/// <summary>The inline form that adds, changes or deletes a goal; nothing is stored until Save.</summary>
public sealed partial class GoalEditorViewModel : ObservableObject
{
    private readonly Goal? _existing;
    private readonly Action<Goal, bool> _save;
    private readonly Action<GoalId> _delete;
    private readonly Action _close;

    internal GoalEditorViewModel(Goal? existing, IReadOnlyList<ValuationUnit> units, WeightUnit weight, ValuationUnit main, DateOnly today,
        Action<Goal, bool> save, Action<GoalId> delete, Action close)
    {
        _existing = existing;
        _save = save;
        _delete = delete;
        _close = close;
        Units = units.Select(u => new GoalUnitOption(u, SnapshotText.Unit(u, weight))).ToArray();
        SelectedMetric = GoalMetricOption.All.First(o => o.Metric == (existing?.Metric ?? GoalMetric.NetWorth));
        SelectedUnit = Units.FirstOrDefault(o => o.Unit == (existing?.Unit ?? main)) ?? Units[0];
        TargetText = existing is null ? "" : existing.Target.ToString("0.##", System.Globalization.CultureInfo.CurrentCulture);
        Date = (existing?.Date ?? today.AddYears(5)).ToDateTime(TimeOnly.MinValue);
    }

    public bool IsNew => _existing is null;

    public IReadOnlyList<GoalMetricOption> Metrics { get; } = GoalMetricOption.All;

    public IReadOnlyList<GoalUnitOption> Units { get; }

    [ObservableProperty]
    public partial GoalMetricOption SelectedMetric { get; set; }

    [ObservableProperty]
    public partial GoalUnitOption SelectedUnit { get; set; }

    [ObservableProperty]
    public partial string TargetText { get; set; }

    [ObservableProperty]
    public partial DateTime? Date { get; set; }

    [ObservableProperty]
    public partial string? Error { get; private set; }

    [RelayCommand]
    private void Save()
    {
        var target = InputNumber.ParseDecimal(TargetText, out var bad);
        if (bad || target is null or <= 0)
        {
            Error = Strings.Goals_TargetInvalid;
            return;
        }

        if (Date is not { } date)
        {
            Error = Strings.Goals_DateRequired;
            return;
        }

        var goal = new Goal(_existing?.Id ?? GoalId.New(), SelectedMetric.Metric, target.Value, SelectedUnit.Unit, DateOnly.FromDateTime(date));
        try
        {
            _save(goal, IsNew);
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or KeyNotFoundException)
        {
            Error = Strings.Editor_SaveFailed;
        }
    }

    [RelayCommand]
    private void Delete()
    {
        if (_existing is not null)
        {
            _delete(_existing.Id);
        }
    }

    [RelayCommand]
    private void Cancel() => _close();
}

/// <summary>A valuation unit in the goal form's list.</summary>
public sealed record GoalUnitOption(ValuationUnit Unit, string Name)
{
    public override string ToString() => Name;
}
