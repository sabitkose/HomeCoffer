using System.Text.Json;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Scheduling;
using HomeCoffer.Domain.Tracking;
using static HomeCoffer.Data.Tests.StoreFixture;

namespace HomeCoffer.Data.Tests;

public sealed class RecordStorageTests : IDisposable
{
    private readonly BudgetDatabase _database = BudgetDatabase.OpenInMemory();
    private readonly BudgetStore _store;
    private readonly Item _rent = Monthly("Rent", ItemKind.Expense, TL(15000), dueDay: 5);
    private readonly Item _market = Monthly("Groceries", ItemKind.Expense, TL(6000));

    public RecordStorageTests()
    {
        _store = NewStore(_database);
        _store.AddItem(_rent);
        _store.AddItem(_market);
    }

    public void Dispose()
    {
        ReplayAssert.Matches(_database);
        _database.Dispose();
    }

    [Fact]
    public void Records_of_a_month_range_include_both_ends()
    {
        _store.AddEntry(_rent.Id, M(2025, 12), TL(15000), D(2025, 12, 5));
        _store.AddEntry(_rent.Id, M(2026, 12), TL(15000), D(2026, 12, 5));
        _store.AddEntry(_rent.Id, M(2027, 1), TL(15000), D(2027, 1, 5));

        var months = _store.LoadRecords(M(2025, 12), M(2026, 12)).Select(r => r.Month).Order();

        Assert.Equal(new[] { M(2025, 12), M(2026, 12) }, months);
    }

    [Fact]
    public void First_entry_realizes_the_cell_with_the_current_plan_frozen()
    {
        _store.AddEntry(_rent.Id, M(2026, 6), TL(15500), D(2026, 6, 5));

        var record = _store.RecordOf(_rent.Id, M(2026, 6));

        Assert.NotNull(record);
        Assert.Equal(TL(15000), record.PlannedAtRealization);
        Assert.Equal(TL(15500), record.Actual);
        Assert.Equal(D(2026, 6, 5), Assert.Single(record.SubEntries).Date);
    }

    [Fact]
    public void Entry_in_a_month_without_a_plan_is_unplanned()
    {
        var service = new Item(ItemId.New(), "Car service", ItemKind.Expense, Try, TL(8000), Schedule.OneTime(M(2026, 9)));
        _store.AddItem(service);

        _store.AddEntry(service.Id, M(2026, 3), TL(1200), D(2026, 3, 4));

        Assert.Null(_store.RecordOf(service.Id, M(2026, 3))!.PlannedAtRealization);
    }

    [Fact]
    public void Further_entries_join_the_cell_in_the_order_they_were_added()
    {
        _store.AddEntry(_market.Id, M(2026, 6), TL(2350), D(2026, 6, 3));
        _store.AddEntry(_market.Id, M(2026, 6), TL(1800), D(2026, 6, 1));
        _store.AddEntry(_market.Id, M(2026, 6), TL(-150), D(2026, 6, 9));

        var record = _store.RecordOf(_market.Id, M(2026, 6))!;

        Assert.Equal(new[] { TL(2350), TL(1800), TL(-150) }, record.SubEntries.Select(e => e.Amount));
        Assert.Equal(TL(4000), record.Actual);
    }

    [Fact]
    public void Frozen_plan_survives_a_later_change_of_the_items_plan()
    {
        _store.AddEntry(_rent.Id, M(2026, 6), TL(15000), D(2026, 6, 5));

        _store.UpdateItem(_rent with { PlannedAmount = TL(17000) });

        Assert.Equal(TL(15000), _store.RecordOf(_rent.Id, M(2026, 6))!.PlannedAtRealization);
        Assert.Equal(TL(17000), _store.LoadItem(_rent.Id).PlannedAmount);
    }

    [Fact]
    public void Amounts_keep_every_decimal_digit()
    {
        _store.AddEntry(_market.Id, M(2026, 6), TL(1234.5678m), D(2026, 6, 3));

        Assert.Equal(TL(1234.5678m), _store.RecordOf(_market.Id, M(2026, 6))!.Actual);
    }

    [Fact]
    public void Records_of_a_year_are_only_those_in_its_months()
    {
        _store.AddEntry(_rent.Id, M(2025, 12), TL(15000), D(2025, 12, 5));
        _store.AddEntry(_rent.Id, M(2026, 1), TL(15000), D(2026, 1, 5));
        _store.AddEntry(_market.Id, M(2026, 12), TL(900), D(2026, 12, 2));
        _store.AddEntry(_rent.Id, M(2027, 1), TL(15000), D(2027, 1, 5));

        var records = _store.LoadRecords(new BudgetYear(2026, 1));

        Assert.Equal(
            new[] { ((LineId)_rent.Id, M(2026, 1)), ((LineId)_market.Id, M(2026, 12)) }.OrderBy(x => x.Item2),
            records.Select(r => (r.Line, r.Month)).OrderBy(x => x.Month));
    }

    [Fact]
    public void Undo_removes_the_record_and_its_entries()
    {
        _store.AddEntry(_market.Id, M(2026, 6), TL(2350), D(2026, 6, 3));
        _store.AddEntry(_market.Id, M(2026, 6), TL(1800), D(2026, 6, 8));

        _store.UndoRealization(_market.Id, M(2026, 6));

        Assert.Null(_store.RecordOf(_market.Id, M(2026, 6)));
        Assert.Equal(0L, _database.Scalar("SELECT COUNT(*) FROM sub_entries;"));
        Assert.Equal("RealizationUndone", Log(_database)[^1].Kind);
    }

    [Fact]
    public void Undoing_a_cell_that_is_not_realized_does_nothing()
    {
        var before = Log(_database).Count;

        _store.UndoRealization(_rent.Id, M(2026, 6));

        Assert.Equal(before, Log(_database).Count);
    }

    [Fact]
    public void Entry_in_another_currency_is_refused_and_nothing_is_written()
    {
        var before = Log(_database).Count;

        Assert.Throws<ArgumentException>(() => _store.AddEntry(_rent.Id, M(2026, 6), Dollars(500), D(2026, 6, 5)));

        Assert.Null(_store.RecordOf(_rent.Id, M(2026, 6)));
        Assert.Equal(before, Log(_database).Count);
    }

    [Fact]
    public void Each_entry_is_logged_with_its_id_and_whether_it_realized_the_cell()
    {
        _store.AddEntry(_market.Id, M(2026, 6), TL(2350), D(2026, 6, 3));
        _store.AddEntry(_market.Id, M(2026, 6), TL(1800), D(2026, 6, 8));

        var entries = Log(_database).Where(r => r.Kind == "SubEntryAdded").ToArray();
        Assert.Equal(2, entries.Length);
        using var first = JsonDocument.Parse(entries[0].Payload);
        using var second = JsonDocument.Parse(entries[1].Payload);
        Assert.True(first.RootElement.GetProperty("realizes").GetBoolean());
        Assert.Equal("6000", first.RootElement.GetProperty("plannedAtRealization").GetString());
        Assert.Equal("2026-06", first.RootElement.GetProperty("month").GetString());
        Assert.Equal("2350", first.RootElement.GetProperty("amount").GetString());
        Assert.False(second.RootElement.GetProperty("realizes").GetBoolean());
        Assert.False(second.RootElement.TryGetProperty("plannedAtRealization", out _));
        Assert.NotEqual(
            first.RootElement.GetProperty("entryId").GetString(),
            second.RootElement.GetProperty("entryId").GetString());
    }

    [Fact]
    public void Grid_built_from_stored_data_matches_the_grid_built_in_memory()
    {
        var bills = new Group(GroupId.New(), "Bills", ItemKind.Expense, Try, Parent: null);
        var water = Monthly("Water", ItemKind.Expense, TL(500), 15, bills.Id);
        var salary = Monthly("Salary", ItemKind.Income, TL(50000), 1);
        _store.AddGroup(bills);
        _store.AddItem(water);
        _store.AddItem(salary);
        _store.AddEntry(_rent.Id, M(2026, 1), TL(15000), D(2026, 1, 5));
        _store.AddEntry(water.Id, M(2026, 1), TL(540), D(2026, 1, 15));
        _store.AddEntry(_market.Id, M(2026, 2), TL(2000), D(2026, 2, 3));
        _store.AddEntry(_market.Id, M(2026, 2), TL(2500), D(2026, 2, 13));
        _store.AddEntry(salary.Id, M(2026, 2), TL(50000), D(2026, 2, 1));

        var year = new BudgetYear(2026, 1);
        var today = D(2026, 2, 20);
        var calendar = _store.Calendar;
        var expectedRecords = new[]
        {
            CellRecord.Realized(_rent, M(2026, 1), TL(15000), D(2026, 1, 5), calendar),
            CellRecord.Realized(water, M(2026, 1), TL(540), D(2026, 1, 15), calendar),
            CellRecord.Realized(salary, M(2026, 2), TL(50000), D(2026, 2, 1), calendar),
            CellRecord.WithSubEntry(_market, M(2026, 2), new SubEntry(TL(2000), D(2026, 2, 3)), calendar),
        };
        expectedRecords[3].AddSubEntry(new SubEntry(TL(2500), D(2026, 2, 13)));

        var expected = PaymentGrid.Build(year, [_rent, _market, water, salary], [bills], expectedRecords, today, calendar);
        var stored = PaymentGrid.Build(year, _store.LoadItems(), _store.LoadGroups(), _store.LoadRecords(year), today, calendar);

        Assert.Equal(Snapshot(expected), Snapshot(stored));
    }

    private static string[] Snapshot(PaymentGrid grid) =>
        grid.IncomeRows.Concat(grid.ExpenseRows).SelectMany(Lines)
            .Concat(grid.MonthTotals.Select((t, i) => $"total {i}: {t.For(Try).Income} {t.For(Try).Expense}"))
            .ToArray();

    private static IEnumerable<string> Lines(GridRow row) => row switch
    {
        ItemRow item => [$"{item.Item.Name}: {string.Join(" | ", item.Cells.Select(c => $"{c.Status} {c.Planned} {c.Actual} {c.Effective}"))}"],
        GroupRow group => new[] { $"{group.Group.Name}: {group.AnnualTotal}" }.Concat(group.Children.SelectMany(Lines)),
        _ => throw new InvalidOperationException(),
    };
}
