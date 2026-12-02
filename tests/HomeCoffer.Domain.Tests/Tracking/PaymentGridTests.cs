using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Scheduling;
using HomeCoffer.Domain.Tracking;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Tracking;

public class PaymentGridTests
{
    private static readonly BudgetYear Year2026 = new(2026, 1);

    private static PaymentGrid Build(IReadOnlyList<Item> items, IReadOnlyList<Group>? groups = null,
        IReadOnlyList<CellRecord>? records = null, DateOnly? today = null, bool showAll = false) =>
        PaymentGrid.Build(Year2026, items, groups ?? [], records ?? [], today ?? D(2026, 3, 10), Calendar, showAll);

    [Fact]
    public void Items_go_to_the_income_or_expense_section_with_twelve_cells_and_an_annual_total()
    {
        var salary = Monthly("Salary", ItemKind.Income, TL(50000));
        var rent = Monthly("Rent", ItemKind.Expense, TL(15000));

        var grid = Build([salary, rent]);

        var salaryRow = Assert.IsType<ItemRow>(Assert.Single(grid.IncomeRows));
        Assert.Equal(12, salaryRow.Cells.Count);
        Assert.Equal(TL(600000), salaryRow.AnnualTotal);
        Assert.Equal("Rent", Assert.IsType<ItemRow>(Assert.Single(grid.ExpenseRows)).Item.Name);
    }

    [Fact]
    public void Group_shows_the_sum_of_its_items_and_nested_groups()
    {
        var home = new Group(GroupId.New(), "Home", ItemKind.Expense, Try, Parent: null);
        var bills = new Group(GroupId.New(), "Bills", ItemKind.Expense, Try, Parent: home.Id);
        var electricity = Monthly("Electricity", ItemKind.Expense, TL(900)) with { Group = bills.Id };
        var water = Monthly("Water", ItemKind.Expense, TL(500)) with { Group = bills.Id };
        var cleaning = Monthly("Cleaning", ItemKind.Expense, TL(1000)) with { Group = home.Id };

        var grid = Build([electricity, water, cleaning], [home, bills]);

        var homeRow = Assert.IsType<GroupRow>(Assert.Single(grid.ExpenseRows));
        Assert.Equal(TL(2400), homeRow.Cells[0].Total);
        Assert.Equal(TL(28800), homeRow.AnnualTotal);
        var billsRow = Assert.IsType<GroupRow>(homeRow.Children[0]);
        Assert.Equal(TL(1400), billsRow.Cells[0].Total);
        Assert.Equal(1, billsRow.Depth);
        Assert.Equal(2, billsRow.Children[0].Depth);
    }

    [Fact]
    public void Group_cell_is_overdue_if_any_item_is_then_planned_if_any_is_then_realized()
    {
        var bills = new Group(GroupId.New(), "Bills", ItemKind.Expense, Try, Parent: null);
        var electricity = Monthly("Electricity", ItemKind.Expense, TL(900), dueDay: 5) with { Group = bills.Id };
        var water = Monthly("Water", ItemKind.Expense, TL(500), dueDay: 20) with { Group = bills.Id };
        var records = new[]
        {
            CellRecord.Realized(electricity, M(2026, 1), TL(900), D(2026, 1, 5), Calendar),
            CellRecord.Realized(water, M(2026, 1), TL(500), D(2026, 1, 20), Calendar),
            CellRecord.Realized(water, M(2026, 3), TL(500), D(2026, 3, 1), Calendar),
        };

        var cells = Assert.IsType<GroupRow>(Build([electricity, water], [bills], records).ExpenseRows.Single()).Cells;

        Assert.Equal(CellStatus.Realized, cells[0].Status); // January: both paid
        Assert.Equal(CellStatus.Overdue, cells[1].Status);  // February: both overdue
        Assert.Equal(CellStatus.Overdue, cells[2].Status);  // March: electricity due on the 5th is overdue
        Assert.Equal(CellStatus.Planned, cells[3].Status);  // April: both planned
    }

    [Fact]
    public void Group_rejects_items_of_another_kind_or_currency()
    {
        var bills = new Group(GroupId.New(), "Bills", ItemKind.Expense, Try, Parent: null);
        var salary = Monthly("Salary", ItemKind.Income, TL(50000)) with { Group = bills.Id };
        var netflix = Monthly("Netflix", ItemKind.Expense, Dollars(15)) with { Group = bills.Id };

        Assert.Throws<InvalidOperationException>(() => Build([salary], [bills]));
        Assert.Throws<InvalidOperationException>(() => Build([netflix], [bills]));
    }

    [Fact]
    public void Nested_group_must_match_its_parent_and_groups_cannot_form_a_cycle()
    {
        var a = new Group(GroupId.New(), "A", ItemKind.Expense, Try, Parent: null);
        var b = new Group(GroupId.New(), "B", ItemKind.Income, Try, Parent: a.Id);
        Assert.Throws<InvalidOperationException>(() => Build([], [a, b]));

        var x = new Group(GroupId.New(), "X", ItemKind.Expense, Try, Parent: null);
        var y = new Group(GroupId.New(), "Y", ItemKind.Expense, Try, Parent: x.Id);
        Assert.Throws<InvalidOperationException>(() => Build([], [x with { Parent = y.Id }, y]));
    }

    [Fact]
    public void Item_without_entries_in_the_year_is_hidden_unless_show_all_is_on()
    {
        var phone = new Item(ItemId.New(), "Phone installment", ItemKind.Expense, Try, TL(2500),
            Schedule.MonthBased(Frequency.Monthly, M(2025, 1), null, ScheduleEnd.AfterOccurrences(12)));

        Assert.Empty(Build([phone]).ExpenseRows);
        Assert.Single(Build([phone], showAll: true).ExpenseRows);
    }

    [Fact]
    public void An_unplanned_entry_makes_an_ended_item_visible_again()
    {
        var phone = new Item(ItemId.New(), "Phone installment", ItemKind.Expense, Try, TL(2500),
            Schedule.MonthBased(Frequency.Monthly, M(2025, 1), null, ScheduleEnd.AfterOccurrences(12)));
        var extra = CellRecord.Realized(phone, M(2026, 2), TL(300), D(2026, 2, 3), Calendar);

        Assert.Single(Build([phone], records: [extra]).ExpenseRows);
    }

    [Fact]
    public void Group_whose_items_are_all_hidden_is_hidden_too()
    {
        var old = new Group(GroupId.New(), "Old", ItemKind.Expense, Try, Parent: null);
        var phone = new Item(ItemId.New(), "Phone installment", ItemKind.Expense, Try, TL(2500),
            Schedule.MonthBased(Frequency.Monthly, M(2025, 1), null, ScheduleEnd.AfterOccurrences(12))) with { Group = old.Id };

        Assert.Empty(Build([phone], [old]).ExpenseRows);
    }

    [Fact]
    public void Rows_keep_the_given_order()
    {
        var a = Monthly("A", ItemKind.Expense, TL(1));
        var b = Monthly("B", ItemKind.Expense, TL(1));

        Assert.Equal(["B", "A"], Build([b, a]).ExpenseRows.Cast<ItemRow>().Select(r => r.Item.Name));
    }

    [Fact]
    public void Totals_cover_every_month_and_the_year_per_currency()
    {
        var salary = Monthly("Salary", ItemKind.Income, TL(50000));
        var rent = Monthly("Rent", ItemKind.Expense, TL(15000));
        var netflix = Monthly("Netflix", ItemKind.Expense, Dollars(15));

        var grid = Build([salary, rent, netflix]);

        Assert.Equal(12, grid.MonthTotals.Count);
        Assert.Equal(TL(35000), grid.MonthTotals[5].For(Try).Difference);
        Assert.Equal(TL(420000), grid.AnnualTotals.For(Try).Difference);
        Assert.Equal(Dollars(-180), grid.AnnualTotals.For(Usd).Difference);
        Assert.Equal([Try, Usd], grid.AnnualTotals.Currencies);
    }
}
