using HomeCoffer.Domain.Periods;

namespace HomeCoffer.Domain.Tests.Periods;

public sealed class YearListTests
{
    private static readonly PeriodCalendar January = new(PeriodSettings.Default);

    [Fact]
    public void Nothing_created_and_no_data_lists_no_year()
    {
        Assert.Empty(YearList.Build([], [], January));
    }

    [Fact]
    public void Created_years_are_listed_even_without_data()
    {
        var years = YearList.Build([2028, 2026], [], January);

        Assert.Equal([2026, 2028], years.Select(y => y.StartYear));
    }

    [Fact]
    public void A_year_with_data_is_listed_once_even_when_created()
    {
        var years = YearList.Build([2026], [new BudgetMonth(2025, 11), new BudgetMonth(2026, 3), new BudgetMonth(2026, 4)], January);

        Assert.Equal([2025, 2026], years.Select(y => y.StartYear));
    }

    [Fact]
    public void Data_months_map_to_the_budget_year_that_starts_in_april()
    {
        var april = new PeriodCalendar(new PeriodSettings(1, 4));

        var years = YearList.Build([], [new BudgetMonth(2027, 2)], april);

        Assert.Equal(new BudgetYear(2026, 4), Assert.Single(years));
    }
}
