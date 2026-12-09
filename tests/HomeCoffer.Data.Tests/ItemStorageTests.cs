using System.Text.Json;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Scheduling;
using HomeCoffer.Domain.Tracking;
using Microsoft.Data.Sqlite;
using static HomeCoffer.Data.Tests.StoreFixture;

namespace HomeCoffer.Data.Tests;

public sealed class ItemStorageTests : IDisposable
{
    private static readonly string[] WriteKinds = ["SettingsChanged", "GroupAdded", "ItemAdded"];

    private readonly BudgetDatabase _database = BudgetDatabase.OpenInMemory();
    private readonly BudgetStore _store;

    public ItemStorageTests() => _store = NewStore(_database);

    public void Dispose()
    {
        ReplayAssert.Matches(_database);
        _database.Dispose();
    }

    [Fact]
    public void Items_round_trip_with_every_schedule_shape_and_end_rule()
    {
        Schedule[] schedules =
        [
            Schedule.OneTime(M(2026, 9)),
            Schedule.OneTime(M(2026, 9), D(2026, 9, 14)),
            Schedule.MonthBased(Frequency.Monthly, M(2025, 1), 5, ScheduleEnd.Never),
            Schedule.MonthBased(Frequency.EveryTwoMonths, M(2026, 1), null, ScheduleEnd.Never),
            Schedule.MonthBased(Frequency.Quarterly, M(2026, 2), 31, ScheduleEnd.OnDate(D(2027, 12, 31))),
            Schedule.MonthBased(Frequency.SemiAnnual, M(2026, 3), 1, ScheduleEnd.AfterOccurrences(4)),
            Schedule.MonthBased(Frequency.Yearly, M(2026, 4), 15, ScheduleEnd.Never),
            Schedule.DayBased(Frequency.Weekly, D(2026, 1, 5), ScheduleEnd.Never),
            Schedule.DayBased(Frequency.Biweekly, D(2026, 1, 9), ScheduleEnd.AfterOccurrences(10)),
        ];
        var items = schedules
            .Select((s, i) => new Item(ItemId.New(), $"Item {i}", ItemKind.Expense, Try, TL(100.25m + i), s))
            .ToArray();

        foreach (var item in items)
        {
            _store.AddItem(item);
        }

        Assert.Equal(items, _store.LoadItems());
    }

    [Fact]
    public void Item_without_a_planned_amount_and_in_another_currency_round_trips()
    {
        var repairs = new Item(ItemId.New(), "Repairs", ItemKind.Expense, Usd, null, Schedule.OneTime(M(2026, 5)));

        _store.AddItem(repairs);

        Assert.Equal(repairs, _store.LoadItem(repairs.Id));
    }

    [Fact]
    public void Loading_an_unknown_item_fails() =>
        Assert.Throws<KeyNotFoundException>(() => _store.LoadItem(ItemId.New()));

    [Fact]
    public void Groups_round_trip_with_parents_and_items_keep_their_group_and_order()
    {
        var home = new Group(GroupId.New(), "Home", ItemKind.Expense, Try, Parent: null);
        var bills = new Group(GroupId.New(), "Bills", ItemKind.Expense, Try, Parent: home.Id);
        var water = Monthly("Water", ItemKind.Expense, TL(500), 15, bills.Id);
        var electricity = Monthly("Electricity", ItemKind.Expense, TL(900), 20, bills.Id);

        _store.AddGroup(home);
        _store.AddGroup(bills);
        _store.AddItem(water);
        _store.AddItem(electricity);

        Assert.Equal(new[] { home, bills }, _store.LoadGroups());
        Assert.Equal(new[] { water, electricity }, _store.LoadItems());
    }

    [Fact]
    public void Store_is_empty_until_an_item_is_added()
    {
        Assert.True(_store.IsEmpty);

        _store.AddItem(Monthly("Rent", ItemKind.Expense, TL(15000)));

        Assert.False(_store.IsEmpty);
    }

    [Fact]
    public void A_store_with_only_a_group_is_not_empty()
    {
        _store.AddGroup(new Group(GroupId.New(), "Home", ItemKind.Expense, Try, Parent: null));

        Assert.Empty(_store.LoadItems());
        Assert.False(_store.IsEmpty);
    }

    [Fact]
    public void Period_settings_default_until_saved_and_then_drive_the_calendar()
    {
        Assert.Equal(PeriodSettings.Default, _store.LoadPeriodSettings());

        _store.SavePeriodSettings(new PeriodSettings(25, 4));

        Assert.Equal(new PeriodSettings(25, 4), _store.LoadPeriodSettings());
        Assert.Equal(new PeriodSettings(25, 4), _store.Calendar.Settings);
        Assert.Equal(new PeriodSettings(25, 4), NewStore(_database).Calendar.Settings);
    }

    [Fact]
    public void Every_write_appends_one_change_log_row_from_this_device()
    {
        var bills = new Group(GroupId.New(), "Bills", ItemKind.Expense, Try, Parent: null);
        var water = Monthly("Water", ItemKind.Expense, TL(500), 15, bills.Id);

        _store.SavePeriodSettings(new PeriodSettings(1, 1));
        _store.AddGroup(bills);
        _store.AddItem(water);

        var log = Log(_database);
        Assert.Equal(WriteKinds, log.Select(r => r.Kind));
        Assert.All(log, r => Assert.Equal(_database.DeviceId, r.DeviceId));
        Assert.All(log, r => Assert.Equal(Codec.Timestamp(Now), r.AtUtc));

        Assert.Equal([1L, 2L, 3L], log.Select(r => r.Seq));

        using var payload = JsonDocument.Parse(log[2].Payload);
        Assert.Equal(water.Id.Value.ToString("D"), payload.RootElement.GetProperty("id").GetString());
        Assert.Equal("Water", payload.RootElement.GetProperty("name").GetString());
        Assert.Equal("500", payload.RootElement.GetProperty("plannedAmount").GetString());
        Assert.Equal("Monthly", payload.RootElement.GetProperty("schedule").GetProperty("frequency").GetString());
    }

    [Fact]
    public void Turkish_letters_are_written_as_is_in_the_payload_text()
    {
        _store.AddItem(Monthly("Doğalgaz", ItemKind.Expense, TL(900), 10));

        var payload = Assert.Single(Log(_database)).Payload;

        Assert.Contains("Doğalgaz", payload, StringComparison.Ordinal);
    }

    [Fact]
    public void A_failed_write_changes_neither_the_data_nor_the_log()
    {
        var water = Monthly("Water", ItemKind.Expense, TL(500));
        _store.AddItem(water);

        Assert.Throws<SqliteException>(() => _store.AddItem(water with { Name = "Water again" }));

        Assert.Equal([water], _store.LoadItems());
        Assert.Single(Log(_database));
    }
}
