using HomeCoffer.Domain.Tracking;
using static HomeCoffer.Data.Tests.StoreFixture;

namespace HomeCoffer.Data.Tests;

public sealed class GroupStorageTests : IDisposable
{
    private readonly BudgetDatabase _database = BudgetDatabase.OpenInMemory();
    private readonly BudgetStore _store;

    public GroupStorageTests() => _store = NewStore(_database);

    public void Dispose()
    {
        ReplayAssert.Matches(_database);
        _database.Dispose();
    }

    private Group Add(string name, GroupId? parent = null)
    {
        var group = new Group(GroupId.New(), name, ItemKind.Expense, Try, parent);
        _store.AddGroup(group);
        return group;
    }

    [Fact]
    public void Renaming_keeps_the_group_and_refuses_a_taken_name()
    {
        var bills = Add("Bills");
        Add("Home");

        _store.RenameGroup(bills.Id, " Utilities ");

        Assert.Equal("Utilities", _store.LoadGroups().Single(g => g.Id == bills.Id).Name);
        Assert.Throws<InvalidOperationException>(() => _store.RenameGroup(bills.Id, "home"));
    }

    [Fact]
    public void Deleting_moves_items_and_groups_up_one_level()
    {
        var home = Add("Home");
        var bills = Add("Bills", home.Id);
        var online = Add("Online", bills.Id);
        _store.AddItem(Monthly("Water", ItemKind.Expense, TL(100), group: bills.Id));

        _store.DeleteGroup(bills.Id);

        Assert.Equal(home.Id, Assert.Single(_store.LoadItems()).Group);
        Assert.Equal(home.Id, _store.LoadGroups().Single(g => g.Id == online.Id).Parent);
        Assert.DoesNotContain(_store.LoadGroups(), g => g.Id == bills.Id);
    }
}
