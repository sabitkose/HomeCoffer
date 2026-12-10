using System.Text.Json;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.App.Setup;
using HomeCoffer.App.ViewModels;
using HomeCoffer.Data;
using HomeCoffer.Domain.Goals;
using HomeCoffer.Domain.Reminders;
using HomeCoffer.Platform.Notifications;

namespace HomeCoffer.App.Reminders;

/// <summary>
/// Sends today's reminders as OS notifications, each once per device: the shown keys are kept in a small file next to
/// the device settings. A notification that could not be sent is tried again at the next check.
/// </summary>
internal sealed class ReminderService(TimeProvider time, INotifier notifier, string sentPath, string devicePath)
{
    /// <summary>More payments of one kind than this arrive as one summary notification.</summary>
    internal const int SummaryAbove = 3;

    private bool _running;

    /// <summary><paramref name="open"/> runs when a notification is clicked; null stands for a summary.</summary>
    public async Task CheckAsync(BudgetStore store, Action<Reminder?> open)
    {
        if (_running)
        {
            return;
        }

        _running = true;
        try
        {
            var today = DateOnly.FromDateTime(time.GetLocalNow().DateTime);
            var snapshots = store.LoadSnapshots();
            var assets = store.LoadAssetStates().ToDictionary(s => s.Asset.Id, s => s.Asset);
            var goals = store.LoadGoals().Select(g => GoalProgressCalculator.Of(g, snapshots, assets));
            var sent = LoadSent();
            var due = ReminderPlanner.Today(SnapshotData.Sources(store), snapshots, goals, today, store.Calendar,
                    DeviceSettings.LoadReminderDays(devicePath), DeviceSettings.LoadSnapshotReminder(devicePath))
                .Where(r => !sent.Contains(r.Key))
                .ToArray();

            foreach (var group in due.GroupBy(r => r.Kind))
            {
                var payments = group.Key is ReminderKind.Upcoming or ReminderKind.Overdue;
                if (payments && group.Count() > SummaryAbove)
                {
                    var title = group.Key == ReminderKind.Upcoming ? Strings.Reminder_Upcoming : Strings.Reminder_Overdue;
                    var body = DisplayText.Format(Strings.Reminder_Several, group.Count(),
                        string.Join(", ", group.Select(r => r.Payable!.Name).Distinct().Take(SummaryAbove)));
                    await SendAsync(title, body, () => open(null), group.Select(r => r.Key), sent).ConfigureAwait(true);
                    continue;
                }

                foreach (var reminder in group)
                {
                    var (title, body) = Text(reminder, store);
                    await SendAsync(title, body, () => open(reminder), [reminder.Key], sent).ConfigureAwait(true);
                }
            }
        }
        finally
        {
            _running = false;
        }
    }

    private static (string Title, string Body) Text(Reminder reminder, BudgetStore store)
    {
        switch (reminder.Kind)
        {
            case ReminderKind.Snapshot:
                return (Strings.Reminder_Snapshot, Strings.Reminder_SnapshotBody);
            case ReminderKind.GoalReached:
                var goal = reminder.Goal!;
                var weight = UnitSettings.Weight(store, UnitSettings.Main(store));
                var metric = goal.Metric switch
                {
                    GoalMetric.NetWorth => Strings.Goals_MetricNet,
                    GoalMetric.GrossAssets => Strings.Goals_MetricGross,
                    _ => Strings.Goals_MetricLiquid,
                };
                return (Strings.Reminder_Goal, $"{metric} · {SnapshotText.Amount(goal.Target, goal.Unit, weight)}");
            default:
                var payable = reminder.Payable!;
                var title = reminder.Kind == ReminderKind.Upcoming ? Strings.Reminder_Upcoming : Strings.Reminder_Overdue;
                return (title, string.Join(" · ", payable.Name, DisplayText.AmountWithCurrency(payable.Amount),
                    DisplayText.Format(Strings.Debts_Due, DisplayText.Date(payable.DueDate!.Value))));
        }
    }

    private async Task SendAsync(string title, string body, Action clicked, IEnumerable<string> keys, HashSet<string> sent)
    {
        try
        {
            await notifier.ShowAsync(title, body, clicked).ConfigureAwait(true);
        }
#pragma warning disable CA1031 // any failure of the OS service leaves the reminder for the next check
        catch (Exception error)
#pragma warning restore CA1031
        {
            System.Diagnostics.Trace.TraceWarning("Notification not sent: " + error.Message);
            return;
        }

        sent.UnionWith(keys);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(sentPath))!);
        await File.WriteAllTextAsync(sentPath, JsonSerializer.Serialize(sent)).ConfigureAwait(true);
    }

    private HashSet<string> LoadSent()
    {
        try
        {
            return JsonSerializer.Deserialize<HashSet<string>>(File.ReadAllText(sentPath)) ?? [];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return [];
        }
    }
}
