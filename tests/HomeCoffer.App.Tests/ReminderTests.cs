using HomeCoffer.App.Reminders;
using HomeCoffer.App.Resources;
using HomeCoffer.App.Setup;
using HomeCoffer.App.ViewModels;
using HomeCoffer.Domain.Goals;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Reminders;
using HomeCoffer.Domain.Scheduling;
using HomeCoffer.Domain.Snapshots;
using HomeCoffer.Domain.Tracking;
using HomeCoffer.Platform.Notifications;

namespace HomeCoffer.App.Tests;

/// <summary>Notifications on 10 June 2026. The fixture's items have no due days, so they are never announced.</summary>
public sealed class ReminderTests : EditorFixture
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"hc-reminders-{Guid.NewGuid():N}");
    private readonly FakeNotifier _notifier = new();
    private Reminder? _opened;

    private string DevicePath => Path.Combine(_folder, "device.json");

    private Task Check() => new ReminderService(Time, _notifier, Path.Combine(_folder, "sent.json"), DevicePath)
        .CheckAsync(Store, r => _opened = r);

    private Item AddDue(string name, int dueDay)
    {
        var item = new Item(ItemId.New(), name, ItemKind.Expense, Try, new Money(100, Try),
            Schedule.MonthBased(Frequency.Monthly, new BudgetMonth(2026, 6), dueDay, ScheduleEnd.Never));
        Store.AddItem(item);
        return item;
    }

    private void SnapshotsOff() => DeviceSettings.SaveSnapshotReminder(DevicePath, SnapshotReminder.Off);

    [Fact]
    public async Task Payments_due_within_the_lead_days_and_just_overdue_ones_are_announced_once()
    {
        SnapshotsOff();
        AddDue("Phone", 12);
        AddDue("Water", 9);
        AddDue("Gym", 25); // beyond seven days

        await Check();
        await Check();

        Assert.Equal([Strings.Reminder_Upcoming, Strings.Reminder_Overdue], _notifier.Sent.Select(n => n.Title).Order(StringComparer.Ordinal)
            .OrderBy(t => t == Strings.Reminder_Overdue));
        Assert.Contains(_notifier.Sent, n => n.Body.StartsWith("Phone · ", StringComparison.Ordinal));
        Assert.Contains(_notifier.Sent, n => n.Body.StartsWith("Water · ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_lead_days_setting_limits_what_is_upcoming()
    {
        SnapshotsOff();
        DeviceSettings.SaveReminderDays(DevicePath, 1);
        AddDue("Phone", 12);

        await Check();

        Assert.Empty(_notifier.Sent);
    }

    [Fact]
    public async Task Many_payments_of_one_kind_arrive_as_one_summary()
    {
        SnapshotsOff();
        foreach (var name in new[] { "A", "B", "C", "D" })
        {
            AddDue(name, 12);
        }

        await Check();
        await Check();

        var summary = Assert.Single(_notifier.Sent);
        Assert.Contains("4", summary.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_failed_notification_is_tried_again()
    {
        SnapshotsOff();
        AddDue("Phone", 12);
        _notifier.Fail = true;
        await Check();

        _notifier.Fail = false;
        await Check();

        Assert.Single(_notifier.Sent);
    }

    [Fact]
    public async Task A_click_hands_back_the_reminder_which_opens_the_cell()
    {
        SnapshotsOff();
        AddDue("Phone", 12);
        await Check();

        _notifier.Sent[0].Clicked!();
        using var shell = new ShellViewModel(Store, Time);
        shell.Open(_opened);

        Assert.True(shell.IsPaymentTrackingSelected);
        Assert.IsType<CellDetailsViewModel>(shell.PaymentTracking.Details);
    }

    [Theory]
    [InlineData(SnapshotReminder.Monthly, "snapshot|2026-06-01")]
    [InlineData(SnapshotReminder.Quarterly, "snapshot|2026-04-01")]
    [InlineData(SnapshotReminder.Off, null)]
    public void A_snapshot_is_asked_for_once_per_period(SnapshotReminder frequency, string? key)
    {
        var reminders = ReminderPlanner.Today(SnapshotData.Sources(Store), [], [], new DateOnly(2026, 6, 10), Store.Calendar, 7, frequency);

        Assert.Equal(key, reminders.SingleOrDefault(r => r.Kind == ReminderKind.Snapshot)?.Key);
    }

    [Fact]
    public void Only_a_reached_goal_is_announced()
    {
        var goal = new Goal(GoalId.New(), GoalMetric.NetWorth, 1000, ValuationUnit.Of(Try), new DateOnly(2030, 1, 1));
        GoalProgress[] goals =
        [
            new(goal, 1200, 120, GoalForecast.Reached, null),
            new(goal, 500, 50, GoalForecast.Unknown, null),
        ];

        var reminders = ReminderPlanner.Today(SnapshotData.Sources(Store), [], goals, new DateOnly(2026, 6, 10), Store.Calendar, 7,
            SnapshotReminder.Off);

        Assert.Equal(ReminderKind.GoalReached, Assert.Single(reminders).Kind);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }

        base.Dispose(disposing);
    }

    private sealed class FakeNotifier : INotifier
    {
        public List<(string Title, string Body, Action? Clicked)> Sent { get; } = [];

        public bool Fail { get; set; }

        public Task ShowAsync(string title, string body, Action? clicked)
        {
            if (Fail)
            {
                throw new InvalidOperationException("no service");
            }

            Sent.Add((title, body, clicked));
            return Task.CompletedTask;
        }
    }
}
