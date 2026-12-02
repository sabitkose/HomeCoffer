namespace HomeCoffer.Domain.Scheduling;

/// <summary>When a repeating item stops: never, after a date, or after a number of occurrences (installments).</summary>
public abstract record ScheduleEnd
{
    private ScheduleEnd()
    {
    }

    public static readonly ScheduleEnd Never = new NeverEnds();

    public static ScheduleEnd OnDate(DateOnly lastDay) => new EndsOnDate(lastDay);

    public static ScheduleEnd AfterOccurrences(int count)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        return new EndsAfterOccurrences(count);
    }

    public sealed record NeverEnds : ScheduleEnd;

    /// <summary>Occurrences dated after <see cref="LastDay"/> are dropped.</summary>
    public sealed record EndsOnDate(DateOnly LastDay) : ScheduleEnd;

    public sealed record EndsAfterOccurrences(int Count) : ScheduleEnd;
}
