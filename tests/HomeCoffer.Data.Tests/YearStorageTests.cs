using static HomeCoffer.Data.Tests.StoreFixture;

namespace HomeCoffer.Data.Tests;

public sealed class YearStorageTests : IDisposable
{
    private readonly BudgetDatabase _database = BudgetDatabase.OpenInMemory();
    private readonly BudgetDatabase _other = BudgetDatabase.OpenInMemory();
    private readonly BudgetStore _store;
    private readonly BudgetStore _otherStore;

    public YearStorageTests()
    {
        _store = NewStore(_database);
        _otherStore = NewStore(_other);
    }

    public void Dispose()
    {
        _database.Dispose();
        _other.Dispose();
    }

    [Fact]
    public void No_year_exists_until_one_is_added()
    {
        Assert.Empty(_store.LoadYears());
    }

    [Fact]
    public void Years_are_listed_oldest_first_and_adding_twice_keeps_one()
    {
        _store.AddYear(2028);
        _store.AddYear(2024);
        _store.AddYear(2028);

        Assert.Equal([2024, 2028], _store.LoadYears());
    }

    [Fact]
    public void A_removed_year_is_gone()
    {
        _store.AddYear(2027);
        _store.AddYear(2028);

        _store.RemoveYear(2027);

        Assert.Equal([2028], _store.LoadYears());
    }

    [Fact]
    public void Years_reach_another_device_through_the_change_log()
    {
        _store.AddYear(2027);
        _store.AddYear(2028);
        _store.RemoveYear(2027);

        var source = new ChangeLog(_database);
        var target = new ChangeLog(_other);
        foreach (var row in source.Read(source.DeviceId, 0))
        {
            target.Apply(row);
        }

        Assert.Equal([2028], _otherStore.LoadYears());
    }
}
