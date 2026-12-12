using System.Globalization;

namespace HomeCoffer.Data;

public sealed partial class BudgetStore
{
    /// <summary>The start years the household created for payment tracking, oldest first.</summary>
    public IReadOnlyList<int> LoadYears()
    {
        using var command = _database.Command("SELECT start_year FROM budget_years ORDER BY start_year;");
        using var reader = command.ExecuteReader();
        var years = new List<int>();
        while (reader.Read())
        {
            years.Add(reader.GetInt32(0));
        }

        return years;
    }

    /// <summary>Creates a tracking year (its start year; the start month comes from the period settings). Does nothing when it exists.</summary>
    public void AddYear(int startYear)
    {
        if (LoadYears().Contains(startYear))
        {
            return;
        }

        Write("YearAdded", YearPayload(startYear), transaction =>
        {
            using var command = _database.Command("INSERT INTO budget_years (start_year) VALUES ($year);", transaction);
            Add(command, "$year", startYear);
            command.ExecuteNonQuery();
        });
    }

    /// <summary>Removes a created tracking year. Records and plans are not touched: a year that has any stays listed.</summary>
    public void RemoveYear(int startYear)
    {
        if (!LoadYears().Contains(startYear))
        {
            return;
        }

        Write("YearRemoved", YearPayload(startYear), transaction =>
        {
            using var command = _database.Command("DELETE FROM budget_years WHERE start_year = $year;", transaction);
            Add(command, "$year", startYear);
            command.ExecuteNonQuery();
        });
    }

    private static string YearPayload(int startYear) =>
        Payload.Write(w => w.WriteString("year", startYear.ToString(CultureInfo.InvariantCulture)));
}
