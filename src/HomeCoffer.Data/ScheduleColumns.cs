using HomeCoffer.Domain.Scheduling;

namespace HomeCoffer.Data;

/// <summary>A schedule as the <c>items</c> table stores it, one value per column.</summary>
internal sealed record ScheduleColumns(
    string Frequency,
    string? StartMonth,
    string? StartDate,
    int? DueDay,
    string? DueDate,
    string EndKind,
    string? EndDate,
    int? EndCount)
{
    public static ScheduleColumns From(Schedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        return new ScheduleColumns(
            schedule.Frequency.ToString(),
            schedule.StartMonth is { } month ? Codec.Month(month) : null,
            schedule.StartDate is { } start ? Codec.Date(start) : null,
            schedule.DueDayOfMonth,
            schedule.OneTimeDueDate is { } due ? Codec.Date(due) : null,
            schedule.End switch
            {
                ScheduleEnd.EndsOnDate => "OnDate",
                ScheduleEnd.EndsAfterOccurrences => "AfterOccurrences",
                _ => "Never",
            },
            schedule.End is ScheduleEnd.EndsOnDate onDate ? Codec.Date(onDate.LastDay) : null,
            schedule.End is ScheduleEnd.EndsAfterOccurrences after ? after.Count : null);
    }

    public Schedule ToSchedule()
    {
        var end = EndKind switch
        {
            "Never" => ScheduleEnd.Never,
            "OnDate" => ScheduleEnd.OnDate(Codec.ParseDate(Required(EndDate, "end_date"))),
            "AfterOccurrences" => ScheduleEnd.AfterOccurrences(EndCount ?? throw Missing("end_count")),
            _ => throw new InvalidDataException($"'{EndKind}' is not a known schedule end."),
        };
        var frequency = Codec.ParseEnum<Frequency>(Frequency);
        return frequency switch
        {
            Domain.Scheduling.Frequency.OneTime => Schedule.OneTime(
                Codec.ParseMonth(Required(StartMonth, "start_month")),
                DueDate is null ? null : Codec.ParseDate(DueDate)),
            Domain.Scheduling.Frequency.Weekly or Domain.Scheduling.Frequency.Biweekly => Schedule.DayBased(
                frequency, Codec.ParseDate(Required(StartDate, "start_date")), end),
            _ => Schedule.MonthBased(frequency, Codec.ParseMonth(Required(StartMonth, "start_month")), DueDay, end),
        };
    }

    private static string Required(string? value, string column) => value ?? throw Missing(column);

    private static InvalidDataException Missing(string column) => new($"Stored schedule has no {column}.");
}
