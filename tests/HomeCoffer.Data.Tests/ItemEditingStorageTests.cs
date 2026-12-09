using System.Text.Json;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Scheduling;
using HomeCoffer.Domain.Tracking;
using static HomeCoffer.Data.Tests.StoreFixture;

namespace HomeCoffer.Data.Tests;

public sealed class ItemEditingStorageTests : IDisposable
{
    private readonly BudgetDatabase _database = BudgetDatabase.OpenInMemory();
    private readonly BudgetStore _store;
    private readonly Group _bills = new(GroupId.New(), "Bills", ItemKind.Expense, Try, Parent: null);
    private readonly Item _rent = Monthly("Rent", ItemKind.Expense, TL(15000), dueDay: 5);
    private readonly Item _water;

    public ItemEditingStorageTests()
    {
        _store = NewStore(_database);
        _water = Monthly("Water", ItemKind.Expense, TL(500), dueDay: 15, group: _bills.Id);
        _store.AddGroup(_bills);
        _store.AddItem(_rent);
        _store.AddItem(_water);
    }

    public void Dispose()
    {
        ReplayAssert.Matches(_database);
        _database.Dispose();
    }

    [Fact]
    public void Realized_cells_are_reported_per_item()
    {
        _store.AddEntry(_rent.Id, M(2026, 1), TL(15000), D(2026, 1, 5));

        Assert.True(_store.HasRealizedCells(_rent.Id));
        Assert.False(_store.HasRealizedCells(_water.Id));
    }

    [Fact]
    public void Update_stores_every_field_and_logs_the_whole_item()
    {
        var changed = _rent with
        {
            Name = "Flat rent",
            PlannedAmount = TL(17000),
            Schedule = Schedule.MonthBased(Frequency.Quarterly, M(2026, 2), 10, ScheduleEnd.AfterOccurrences(4)),
        };
        var logBefore = Log(_database).Count;

        _store.UpdateItem(changed);

        Assert.Equal(changed, _store.LoadItem(_rent.Id));
        var log = Log(_database);
        Assert.Equal(logBefore + 1, log.Count);
        Assert.Equal("ItemChanged", log[^1].Kind);
        using var payload = JsonDocument.Parse(log[^1].Payload);
        Assert.Equal("Flat rent", payload.RootElement.GetProperty("name").GetString());
        Assert.Equal("17000", payload.RootElement.GetProperty("plannedAmount").GetString());
        Assert.Equal("Quarterly", payload.RootElement.GetProperty("schedule").GetProperty("frequency").GetString());
    }

    [Fact]
    public void Saving_an_unchanged_item_does_not_write_to_the_log()
    {
        var logBefore = Log(_database).Count;

        _store.UpdateItem(_store.LoadItem(_rent.Id));

        Assert.Equal(logBefore, Log(_database).Count);
    }

    [Fact]
    public void A_new_plan_leaves_realized_cells_with_their_frozen_plan()
    {
        _store.AddEntry(_rent.Id, M(2026, 1), TL(15000), D(2026, 1, 5));

        _store.UpdateItem(_rent with { PlannedAmount = TL(17000) });

        Assert.Equal(TL(15000), _store.RecordOf(_rent.Id, M(2026, 1))!.PlannedAtRealization);
    }

    [Fact]
    public void Update_allows_kind_and_currency_changes_before_realization()
    {
        var changed = _rent with { Kind = ItemKind.Income, Currency = Usd, PlannedAmount = Dollars(100) };

        _store.UpdateItem(changed);

        Assert.Equal(changed, _store.LoadItem(_rent.Id));
    }

    [Fact]
    public void Update_refuses_a_currency_change_after_realization()
    {
        _store.AddEntry(_rent.Id, M(2026, 1), TL(15000), D(2026, 1, 5));

        AssertRefused<InvalidOperationException>(() => _store.UpdateItem(_rent with { Currency = Usd, PlannedAmount = Dollars(100) }));
    }

    [Fact]
    public void Update_refuses_a_kind_change_after_realization()
    {
        _store.AddEntry(_rent.Id, M(2026, 1), TL(15000), D(2026, 1, 5));

        AssertRefused<InvalidOperationException>(() => _store.UpdateItem(_rent with { Kind = ItemKind.Income }));
    }

    [Fact]
    public void Update_refuses_an_unknown_item() =>
        AssertRefused<KeyNotFoundException>(() => _store.UpdateItem(Monthly("Ghost", ItemKind.Expense, TL(1))));

    [Fact]
    public void Update_refuses_a_group_of_another_currency()
    {
        var dollars = new Group(GroupId.New(), "Subscriptions", ItemKind.Expense, Usd, Parent: null);
        _store.AddGroup(dollars);

        AssertRefused<InvalidOperationException>(() => _store.UpdateItem(_rent with { Group = dollars.Id }));
    }

    [Fact]
    public void An_item_moved_into_a_group_goes_last_there()
    {
        _store.UpdateItem(_rent with { Group = _bills.Id });

        var inBills = _store.LoadItems().Where(i => i.Group == _bills.Id).Select(i => i.Name);
        Assert.Equal(["Water", "Rent"], inBills);
    }

    [Fact]
    public void Delete_removes_the_item_and_logs_its_id()
    {
        _store.DeleteItem(_water.Id);

        Assert.DoesNotContain(_store.LoadItems(), i => i.Id == _water.Id);
        var last = Log(_database)[^1];
        Assert.Equal("ItemDeleted", last.Kind);
        using var payload = JsonDocument.Parse(last.Payload);
        Assert.Equal(_water.Id.Value, payload.RootElement.GetProperty("id").GetGuid());
    }

    [Fact]
    public void Delete_refuses_an_item_with_realized_cells()
    {
        _store.AddEntry(_rent.Id, M(2026, 1), TL(15000), D(2026, 1, 5));

        AssertRefused<InvalidOperationException>(() => _store.DeleteItem(_rent.Id));
    }

    [Fact]
    public void Delete_refuses_an_unknown_item() =>
        AssertRefused<KeyNotFoundException>(() => _store.DeleteItem(ItemId.New()));

    [Fact]
    public void Add_refuses_an_item_in_a_group_of_another_kind()
    {
        var salary = Monthly("Salary", ItemKind.Income, TL(50000), group: _bills.Id);

        AssertRefused<InvalidOperationException>(() => _store.AddItem(salary));
    }

    [Fact]
    public void Add_refuses_an_item_in_an_unknown_group() =>
        AssertRefused<InvalidOperationException>(() => _store.AddItem(Monthly("Gas", ItemKind.Expense, TL(1), group: GroupId.New())));

    [Fact]
    public void A_duplicate_sibling_group_name_is_refused() =>
        AssertRefused<InvalidOperationException>(() => _store.AddGroup(new Group(GroupId.New(), " bills", ItemKind.Expense, Try, Parent: null)));

    [Fact]
    public void A_group_under_a_parent_of_another_currency_is_refused() =>
        AssertRefused<InvalidOperationException>(() => _store.AddGroup(new Group(GroupId.New(), "Streaming", ItemKind.Expense, Usd, Parent: _bills.Id)));

    [Fact]
    public void A_group_under_an_unknown_parent_is_refused() =>
        AssertRefused<InvalidOperationException>(() => _store.AddGroup(new Group(GroupId.New(), "Streaming", ItemKind.Expense, Try, Parent: GroupId.New())));

    /// <summary>The call throws and neither the data nor the log changes.</summary>
    private void AssertRefused<TException>(Action write)
        where TException : Exception
    {
        var items = _store.LoadItems();
        var groups = _store.LoadGroups();
        var log = Log(_database).Count;

        Assert.Throws<TException>(write);

        Assert.Equal(items, _store.LoadItems());
        Assert.Equal(groups, _store.LoadGroups());
        Assert.Equal(log, Log(_database).Count);
    }
}
