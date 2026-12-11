using HomeCoffer.Domain.Tracking;
using static HomeCoffer.Data.Tests.StoreFixture;

namespace HomeCoffer.Data.Tests;

public sealed class OrderStorageTests : IDisposable
{
    private readonly BudgetDatabase _database = BudgetDatabase.OpenInMemory();
    private readonly BudgetStore _store;
    private readonly Item _rent = Monthly("Rent", ItemKind.Expense, TL(15000));
    private readonly Item _market = Monthly("Market", ItemKind.Expense, TL(8000));
    private readonly Item _fuel = Monthly("Fuel", ItemKind.Expense, TL(3000));
    private readonly Item _salary = Monthly("Salary", ItemKind.Income, TL(50000));

    public OrderStorageTests()
    {
        _store = NewStore(_database);
        _store.AddItem(_rent);
        _store.AddItem(_salary);
        _store.AddItem(_market);
        _store.AddItem(_fuel);
    }

    public void Dispose()
    {
        ReplayAssert.Matches(_database);
        _database.Dispose();
    }

    private IEnumerable<string> Names() => _store.LoadItems().Select(i => i.Name);

    [Fact]
    public void An_item_moves_before_or_after_another_and_other_sections_stay_put()
    {
        _store.MoveItem(_fuel.Id, _rent.Id, after: false);
        Assert.Equal(["Fuel", "Salary", "Rent", "Market"], Names());

        _store.MoveItem(_fuel.Id, _market.Id, after: true);
        Assert.Equal(["Rent", "Salary", "Market", "Fuel"], Names());
    }

    [Fact]
    public void A_move_that_changes_nothing_is_not_logged()
    {
        var rows = Log(_database).Count;

        _store.MoveItem(_rent.Id, _market.Id, after: false);
        _store.MoveItem(_rent.Id, _rent.Id, after: true);

        Assert.Equal(rows, Log(_database).Count);
    }

    [Fact]
    public void An_item_does_not_move_next_to_one_of_another_section()
    {
        Assert.Throws<InvalidOperationException>(() => _store.MoveItem(_rent.Id, _salary.Id, after: true));
    }

    [Fact]
    public void A_group_moves_among_its_siblings()
    {
        var bills = new Group(GroupId.New(), "Bills", ItemKind.Expense, Try, Parent: null);
        var car = new Group(GroupId.New(), "Car", ItemKind.Expense, Try, Parent: null);
        _store.AddGroup(bills);
        _store.AddGroup(car);

        _store.MoveGroup(car.Id, bills.Id, after: false);

        Assert.Equal(["Car", "Bills"], _store.LoadGroups().Select(g => g.Name));
    }
}
