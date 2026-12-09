using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Snapshots;

namespace HomeCoffer.Domain.Goals;

/// <summary>How the current pace relates to a goal.</summary>
public enum GoalForecast
{
    /// <summary>The goal is already met.</summary>
    Reached,

    /// <summary>The pace gives a date, <see cref="GoalProgress.ReachDate"/>.</summary>
    OnPace,

    /// <summary>The value is flat or falling: the goal is not reachable at this pace.</summary>
    Unreachable,

    /// <summary>Fewer than two snapshots (or two on one day), or no snapshot counted in the goal's unit: no pace.</summary>
    Unknown,
}

/// <summary>A goal's progress: the latest value, its share of the target, and when the recent pace reaches it.</summary>
public sealed record GoalProgress(Goal Goal, decimal? Current, decimal? Percent, GoalForecast Forecast, DateOnly? ReachDate)
{
    /// <summary>True when the forecast date falls after the goal's date.</summary>
    public bool LateForTarget => ReachDate is { } d && d > Goal.Date;
}

public static class GoalProgressCalculator
{
    /// <summary>The pace looks back this many months from the newest snapshot.</summary>
    public const int PaceMonths = 12;

    public static GoalProgress Of(Goal goal, IReadOnlyList<Snapshot> snapshots, IReadOnlyDictionary<AssetId, Asset> assets)
    {
        ArgumentNullException.ThrowIfNull(goal);
        var points = NetWorthSeries.Of(snapshots, goal.Unit, ChartRange.All, assets);
        if (points.Count == 0)
        {
            return new GoalProgress(goal, null, null, GoalForecast.Unknown, null);
        }

        var last = points[^1];
        var current = ValueOf(goal.Metric, last);
        var percent = Math.Round(current / goal.Target * 100m, 1);
        if (current >= goal.Target)
        {
            return new GoalProgress(goal, current, percent, GoalForecast.Reached, null);
        }

        var from = last.Date.AddMonths(-PaceMonths);
        var window = points.Where(p => p.Date >= from).ToArray();
        var first = window[0];
        var days = last.Date.DayNumber - first.Date.DayNumber;
        if (days <= 0)
        {
            return new GoalProgress(goal, current, percent, GoalForecast.Unknown, null);
        }

        var perDay = (current - ValueOf(goal.Metric, first)) / days;
        if (perDay <= 0)
        {
            return new GoalProgress(goal, current, percent, GoalForecast.Unreachable, null);
        }

        var needed = (double)((goal.Target - current) / perDay);
        if (needed > (DateOnly.MaxValue.DayNumber - last.Date.DayNumber))
        {
            return new GoalProgress(goal, current, percent, GoalForecast.Unreachable, null);
        }

        return new GoalProgress(goal, current, percent, GoalForecast.OnPace, last.Date.AddDays((int)Math.Ceiling(needed)));
    }

    private static decimal ValueOf(GoalMetric metric, NetWorthPoint point) => metric switch
    {
        GoalMetric.NetWorth => point.Net,
        GoalMetric.GrossAssets => point.Gross,
        _ => point.LiquidNet,
    };
}
