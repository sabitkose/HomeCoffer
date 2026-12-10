using System.Globalization;
using HomeCoffer.Domain.Goals;
using HomeCoffer.Domain.Overview;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Snapshots;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.Domain.Reminders;

/// <summary>How often the app asks for an asset snapshot.</summary>
public enum SnapshotReminder
{
    Monthly,
    Quarterly,
    Off,
}

public enum ReminderKind
{
    Upcoming,
    Overdue,
    Snapshot,
    GoalReached,
}

/// <summary>
/// Something worth one notification. <see cref="Key"/> identifies the occasion: a key that was shown is never shown
/// again.
/// </summary>
public sealed record Reminder(ReminderKind Kind, string Key, Payable? Payable = null, Goal? Goal = null);

/// <summary>The reminders that apply today; which of them were already shown is the caller's business.</summary>
public static class ReminderPlanner
{
    /// <summary>
    /// A payment that fell overdue while the app was not running is still announced this many days later; older ones
    /// are only red in the table.
    /// </summary>
    public const int MissedDays = 7;

    public static IReadOnlyList<Reminder> Today(SnapshotSources sources, IReadOnlyList<Snapshot> snapshots,
        IEnumerable<GoalProgress> goals, DateOnly today, PeriodCalendar calendar, int leadDays, SnapshotReminder snapshotReminder)
    {
        ArgumentNullException.ThrowIfNull(snapshots);
        ArgumentNullException.ThrowIfNull(goals);
        ArgumentNullException.ThrowIfNull(calendar);
        var horizon = today.AddDays(leadDays);
        var reminders = new List<Reminder>();

        // Only payments with a due date are announced.
        foreach (var payable in Payables.Through(calendar.MonthOf(horizon), sources, today, calendar)
            .OrderBy(p => p.DueDate).ThenBy(p => p.Name, StringComparer.CurrentCulture))
        {
            if (payable.DueDate is not { } due)
            {
                continue;
            }

            if (payable.Status == CellStatus.Planned && due >= today && due <= horizon)
            {
                reminders.Add(new Reminder(ReminderKind.Upcoming, Key("due", payable, due), payable));
            }
            else if (payable.Status == CellStatus.Overdue && due < today && due >= today.AddDays(-MissedDays))
            {
                reminders.Add(new Reminder(ReminderKind.Overdue, Key("late", payable, due), payable));
            }
        }

        if (snapshotReminder != SnapshotReminder.Off)
        {
            var month = calendar.MonthOf(today);
            if (snapshotReminder == SnapshotReminder.Quarterly)
            {
                // Quarters are counted from the start of the budget year.
                var months = calendar.YearOf(month).Months.ToList();
                month = months[months.IndexOf(month) / 3 * 3];
            }

            var start = calendar.RangeOf(month).Start;
            if (!snapshots.Any(s => s.Date >= start))
            {
                reminders.Add(new Reminder(ReminderKind.Snapshot, string.Create(CultureInfo.InvariantCulture, $"snapshot|{start:yyyy-MM-dd}")));
            }
        }

        reminders.AddRange(goals.Where(g => g.Forecast == GoalForecast.Reached).Select(g => new Reminder(ReminderKind.GoalReached,
            string.Create(CultureInfo.InvariantCulture, $"goal|{g.Goal.Id.Value:N}|{g.Goal.Metric}|{g.Goal.Unit}|{g.Goal.Target}"),
            Goal: g.Goal)));
        return reminders;
    }

    private static string Key(string kind, Payable payable, DateOnly due) =>
        string.Create(CultureInfo.InvariantCulture, $"{kind}|{payable.SourceId:N}|{due:yyyy-MM-dd}");
}
