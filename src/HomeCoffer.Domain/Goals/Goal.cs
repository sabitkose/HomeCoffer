using HomeCoffer.Domain.Snapshots;

namespace HomeCoffer.Domain.Goals;

public readonly record struct GoalId(Guid Value)
{
    public static GoalId New() => new(Guid.NewGuid());
}

/// <summary>Which of a snapshot's totals a goal measures.</summary>
public enum GoalMetric
{
    NetWorth,
    GrossAssets,
    LiquidNet,
}

/// <summary>
/// A target for the whole household: reach <see cref="Target"/> of <see cref="Metric"/> by <see cref="Date"/>, measured in
/// <see cref="Unit"/> (so rate swings in other units do not move it).
/// </summary>
public sealed record Goal
{
    public Goal(GoalId Id, GoalMetric Metric, decimal Target, ValuationUnit Unit, DateOnly Date)
    {
        if (Target <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(Target), "A goal's target must be positive.");
        }

        this.Id = Id;
        this.Metric = Metric;
        this.Target = Target;
        this.Unit = Unit;
        this.Date = Date;
    }

    public GoalId Id { get; }

    public GoalMetric Metric { get; }

    public decimal Target { get; }

    public ValuationUnit Unit { get; }

    public DateOnly Date { get; }
}
