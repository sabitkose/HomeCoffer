using HomeCoffer.Domain.Periods;

namespace HomeCoffer.Domain.Tests.Periods;

public class PeriodCalendarTests
{
    private static PeriodCalendar Calendar(int monthStartDay = 1, int yearStartMonth = 1) =>
        new(new PeriodSettings(monthStartDay, yearStartMonth));

    private static DateOnly D(int y, int m, int d) => new(y, m, d);

    [Theory]
    [InlineData(0)]
    [InlineData(32)]
    public void Month_start_day_must_be_between_1_and_31(int day)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new PeriodSettings(day, 1));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(13)]
    public void Year_start_month_must_be_between_1_and_12(int month)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new PeriodSettings(1, month));
    }

    [Fact]
    public void Default_settings_use_calendar_months()
    {
        var calendar = Calendar();

        Assert.Equal(new BudgetMonth(2026, 6), calendar.MonthOf(D(2026, 6, 1)));
        Assert.Equal(new BudgetMonth(2026, 6), calendar.MonthOf(D(2026, 6, 30)));
        Assert.Equal(new DateRange(D(2026, 2, 1), D(2026, 2, 28)), calendar.RangeOf(new BudgetMonth(2026, 2)));
    }

    [Fact]
    public void With_start_day_25_June_runs_from_25_May_to_24_June()
    {
        var calendar = Calendar(monthStartDay: 25);

        Assert.Equal(new DateRange(D(2026, 5, 25), D(2026, 6, 24)), calendar.RangeOf(new BudgetMonth(2026, 6)));
        Assert.Equal(new BudgetMonth(2026, 6), calendar.MonthOf(D(2026, 5, 27)));
        Assert.Equal(new BudgetMonth(2026, 6), calendar.MonthOf(D(2026, 6, 24)));
        Assert.Equal(new BudgetMonth(2026, 7), calendar.MonthOf(D(2026, 6, 25)));
    }

    [Fact]
    public void With_start_day_25_January_starts_in_the_previous_December()
    {
        var calendar = Calendar(monthStartDay: 25);

        Assert.Equal(new DateRange(D(2025, 12, 25), D(2026, 1, 24)), calendar.RangeOf(new BudgetMonth(2026, 1)));
        Assert.Equal(new BudgetMonth(2026, 1), calendar.MonthOf(D(2025, 12, 31)));
    }

    [Fact]
    public void A_start_day_the_month_lacks_falls_back_to_the_last_day_of_that_month()
    {
        var calendar = Calendar(monthStartDay: 30);

        // March starts in February, which has no 30th: 28 Feb (29 in a leap year).
        Assert.Equal(new DateRange(D(2026, 2, 28), D(2026, 3, 29)), calendar.RangeOf(new BudgetMonth(2026, 3)));
        Assert.Equal(new DateRange(D(2028, 2, 29), D(2028, 3, 29)), calendar.RangeOf(new BudgetMonth(2028, 3)));
        Assert.Equal(new DateRange(D(2026, 3, 30), D(2026, 4, 29)), calendar.RangeOf(new BudgetMonth(2026, 4)));
        Assert.Equal(new BudgetMonth(2026, 3), calendar.MonthOf(D(2026, 2, 28)));
        Assert.Equal(new BudgetMonth(2026, 2), calendar.MonthOf(D(2026, 2, 27)));
    }

    [Fact]
    public void Start_day_31_gives_consecutive_periods_without_gaps_or_overlaps()
    {
        var calendar = Calendar(monthStartDay: 31);
        var month = new BudgetMonth(2025, 12);

        for (var i = 0; i < 24; i++)
        {
            var next = month.Next();
            Assert.Equal(calendar.RangeOf(month).End.AddDays(1), calendar.RangeOf(next).Start);
            month = next;
        }
    }

    [Fact]
    public void Every_day_belongs_to_the_period_whose_range_contains_it()
    {
        foreach (var startDay in new[] { 1, 15, 25, 29, 30, 31 })
        {
            var calendar = Calendar(startDay);
            for (var day = D(2027, 12, 1); day <= D(2029, 1, 31); day = day.AddDays(1))
            {
                Assert.True(calendar.RangeOf(calendar.MonthOf(day)).Contains(day), $"start day {startDay}, {day}");
            }
        }
    }

    [Fact]
    public void Default_budget_year_is_January_to_December()
    {
        var calendar = Calendar();
        var year = calendar.YearOf(new BudgetMonth(2026, 6));

        Assert.Equal(new BudgetYear(2026, 1), year);
        Assert.False(year.SpansTwoCalendarYears);
        Assert.Equal(Enumerable.Range(1, 12).Select(m => new BudgetMonth(2026, m)), year.Months);
    }

    [Fact]
    public void Year_starting_in_April_runs_April_to_March_and_spans_two_calendar_years()
    {
        var calendar = Calendar(yearStartMonth: 4);

        Assert.Equal(new BudgetYear(2026, 4), calendar.YearOf(new BudgetMonth(2026, 4)));
        Assert.Equal(new BudgetYear(2026, 4), calendar.YearOf(new BudgetMonth(2027, 3)));
        Assert.Equal(new BudgetYear(2025, 4), calendar.YearOf(new BudgetMonth(2026, 3)));

        var year = new BudgetYear(2026, 4);
        Assert.True(year.SpansTwoCalendarYears);
        Assert.Equal(new BudgetMonth(2026, 4), year.Months[0]);
        Assert.Equal(new BudgetMonth(2027, 3), year.Months[11]);
    }

    [Fact]
    public void Range_of_a_budget_year_covers_its_twelve_periods()
    {
        var calendar = Calendar(monthStartDay: 25, yearStartMonth: 4);

        Assert.Equal(new DateRange(D(2026, 3, 25), D(2027, 3, 24)), calendar.RangeOf(new BudgetYear(2026, 4)));
    }
}
