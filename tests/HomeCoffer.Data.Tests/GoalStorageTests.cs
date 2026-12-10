using HomeCoffer.Domain.Goals;
using HomeCoffer.Domain.Snapshots;
using static HomeCoffer.Data.Tests.StoreFixture;

namespace HomeCoffer.Data.Tests;

public sealed class GoalStorageTests : IDisposable
{
    private readonly BudgetDatabase _database = BudgetDatabase.OpenInMemory();
    private readonly BudgetStore _store;

    public GoalStorageTests() => _store = NewStore(_database);

    public void Dispose()
    {
        ReplayAssert.Matches(_database);
        _database.Dispose();
    }

    private static Goal NewGoal(decimal target = 250000m) =>
        new(GoalId.New(), GoalMetric.NetWorth, target, ValuationUnit.Usd, new DateOnly(2030, 12, 31));

    [Fact]
    public void Goals_round_trip_in_the_order_added()
    {
        var first = NewGoal();
        var second = NewGoal(1000.5m);

        _store.AddGoal(first);
        _store.AddGoal(second);

        Assert.Equal([first, second], _store.LoadGoals());
    }

    [Fact]
    public void A_goal_can_be_changed_and_deleted()
    {
        var goal = NewGoal();
        _store.AddGoal(goal);
        var changed = new Goal(goal.Id, GoalMetric.LiquidNet, 90000m, ValuationUnit.Parse("EUR"), new DateOnly(2028, 1, 1));

        _store.UpdateGoal(changed);
        Assert.Equal([changed], _store.LoadGoals());

        _store.DeleteGoal(goal.Id);
        Assert.Empty(_store.LoadGoals());
        Assert.Equal("GoalDeleted", Log(_database)[^1].Kind);
    }

    [Fact]
    public void Changing_or_deleting_an_unknown_goal_is_refused()
    {
        Assert.Throws<KeyNotFoundException>(() => _store.UpdateGoal(NewGoal()));
        Assert.Throws<KeyNotFoundException>(() => _store.DeleteGoal(GoalId.New()));
    }
}
