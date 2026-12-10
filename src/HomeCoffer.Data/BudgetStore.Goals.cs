using HomeCoffer.Domain.Goals;
using HomeCoffer.Domain.Snapshots;

namespace HomeCoffer.Data;

public sealed partial class BudgetStore
{
    /// <summary>The household's goals in the order added.</summary>
    public IReadOnlyList<Goal> LoadGoals()
    {
        using var command = _database.Command("SELECT id, metric, target, unit, date FROM goals ORDER BY sort_order;");
        using var reader = command.ExecuteReader();
        var goals = new List<Goal>();
        while (reader.Read())
        {
            goals.Add(new Goal(new GoalId(Guid.Parse(reader.GetString(0))), Codec.ParseEnum<GoalMetric>(reader.GetString(1)),
                Codec.ParseAmount(reader.GetString(2)), ValuationUnit.Parse(reader.GetString(3)), Codec.ParseDate(reader.GetString(4))));
        }

        return goals;
    }

    /// <exception cref="InvalidOperationException">A goal with this id exists.</exception>
    public void AddGoal(Goal goal)
    {
        ArgumentNullException.ThrowIfNull(goal);
        if (LoadGoals().Any(g => g.Id == goal.Id))
        {
            throw new InvalidOperationException("A goal with this id already exists.");
        }

        Write("GoalAdded", GoalPayload(goal), transaction =>
        {
            using var command = _database.Command(
                """
                INSERT INTO goals (id, metric, target, unit, date, sort_order)
                VALUES ($id, $metric, $target, $unit, $date, (SELECT COALESCE(MAX(sort_order), 0) + 1 FROM goals));
                """, transaction);
            Bind(command, goal);
            command.ExecuteNonQuery();
        });
    }

    /// <exception cref="KeyNotFoundException">No goal has this id.</exception>
    public void UpdateGoal(Goal goal)
    {
        ArgumentNullException.ThrowIfNull(goal);
        if (LoadGoals().All(g => g.Id != goal.Id))
        {
            throw new KeyNotFoundException($"No goal with id {goal.Id.Value}.");
        }

        Write("GoalChanged", GoalPayload(goal), transaction =>
        {
            using var command = _database.Command(
                "UPDATE goals SET metric = $metric, target = $target, unit = $unit, date = $date WHERE id = $id;", transaction);
            Bind(command, goal);
            command.ExecuteNonQuery();
        });
    }

    /// <exception cref="KeyNotFoundException">No goal has this id.</exception>
    public void DeleteGoal(GoalId id)
    {
        if (LoadGoals().All(g => g.Id != id))
        {
            throw new KeyNotFoundException($"No goal with id {id.Value}.");
        }

        Write("GoalDeleted", Payload.Write(w => w.WriteString("id", Codec.Id(id.Value))), transaction =>
        {
            using var command = _database.Command("DELETE FROM goals WHERE id = $id;", transaction);
            Add(command, "$id", Codec.Id(id.Value));
            command.ExecuteNonQuery();
        });
    }

    private static void Bind(Microsoft.Data.Sqlite.SqliteCommand command, Goal goal)
    {
        Add(command, "$id", Codec.Id(goal.Id.Value));
        Add(command, "$metric", goal.Metric.ToString());
        Add(command, "$target", Codec.Amount(goal.Target));
        Add(command, "$unit", goal.Unit.Code);
        Add(command, "$date", Codec.Date(goal.Date));
    }

    private static string GoalPayload(Goal goal) => Payload.Write(w =>
    {
        w.WriteString("id", Codec.Id(goal.Id.Value));
        w.WriteString("metric", goal.Metric.ToString());
        w.WriteString("target", Codec.Amount(goal.Target));
        w.WriteString("unit", goal.Unit.Code);
        w.WriteString("date", Codec.Date(goal.Date));
    });
}
