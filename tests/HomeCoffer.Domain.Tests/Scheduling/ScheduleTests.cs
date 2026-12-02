using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Scheduling;

namespace HomeCoffer.Domain.Tests.Scheduling;

public class ScheduleTests
{
    private static readonly PeriodCalendar Calendar = new(PeriodSettings.Default);

    private static BudgetMonth M(int y, int m) => new(y, m);

    private static DateOnly D(int y, int m, int d) => new(y, m, d);

    private static BudgetMonth[] MonthsIn(Schedule schedule, int year, PeriodCalendar? calendar = null) =>
        schedule.OccurrencesIn(calendar ?? Calendar, new BudgetYear(year, 1)).Select(o => o.Month).ToArray();

    [Fact]
    public void Monthly_item_occurs_every_month_from_its_start()
    {
        var rent = Schedule.MonthBased(Frequency.Monthly, M(2026, 3), dueDay: null, ScheduleEnd.Never);

        Assert.Equal(Enumerable.Range(3, 10).Select(m => M(2026, m)), MonthsIn(rent, 2026));
    }

    [Fact]
    public void Every_three_months_counts_forward_from_the_start_month_across_years()
    {
        var fee = Schedule.MonthBased(Frequency.Quarterly, M(2026, 2), dueDay: null, ScheduleEnd.Never);

        Assert.Equal([M(2026, 2), M(2026, 5), M(2026, 8), M(2026, 11)], MonthsIn(fee, 2026));
        Assert.Equal(M(2027, 2), MonthsIn(fee, 2027)[0]);
    }

    [Fact]
    public void Every_six_months_from_January_gives_January_and_July()
    {
        var tax = Schedule.MonthBased(Frequency.SemiAnnual, M(2026, 1), dueDay: null, ScheduleEnd.Never);

        Assert.Equal([M(2026, 1), M(2026, 7)], MonthsIn(tax, 2026));
    }

    [Fact]
    public void Installments_stop_after_the_given_number_of_occurrences()
    {
        var phone = Schedule.MonthBased(Frequency.Monthly, M(2026, 6), dueDay: null, ScheduleEnd.AfterOccurrences(12));

        Assert.Equal(7, MonthsIn(phone, 2026).Length);
        Assert.Equal(Enumerable.Range(1, 5).Select(m => M(2027, m)), MonthsIn(phone, 2027));
        Assert.Empty(MonthsIn(phone, 2028));
    }

    [Fact]
    public void Ending_on_a_date_drops_later_occurrences()
    {
        var subscription = Schedule.MonthBased(Frequency.Monthly, M(2026, 1), dueDay: 10, ScheduleEnd.OnDate(D(2026, 4, 15)));

        Assert.Equal([M(2026, 1), M(2026, 2), M(2026, 3), M(2026, 4)], MonthsIn(subscription, 2026));

        var cancelledBeforeDue = Schedule.MonthBased(Frequency.Monthly, M(2026, 1), dueDay: 20, ScheduleEnd.OnDate(D(2026, 4, 15)));
        Assert.Equal([M(2026, 1), M(2026, 2), M(2026, 3)], MonthsIn(cancelledBeforeDue, 2026));
    }

    [Fact]
    public void Due_day_beyond_the_month_length_falls_on_the_last_day()
    {
        var item = Schedule.MonthBased(Frequency.Monthly, M(2026, 1), dueDay: 31, ScheduleEnd.Never);
        var dues = item.OccurrencesIn(Calendar, new BudgetYear(2026, 1)).Select(o => o.DueDate).ToArray();

        Assert.Equal(D(2026, 1, 31), dues[0]);
        Assert.Equal(D(2026, 2, 28), dues[1]);
        Assert.Equal(D(2026, 4, 30), dues[3]);
    }

    [Fact]
    public void Due_dates_are_not_moved_off_weekends()
    {
        // 5 April 2026 is a Sunday.
        var rent = Schedule.MonthBased(Frequency.Monthly, M(2026, 4), dueDay: 5, ScheduleEnd.Never);

        Assert.Equal(D(2026, 4, 5), rent.OccurrencesIn(Calendar, new BudgetYear(2026, 1)).First().DueDate);
    }

    [Fact]
    public void With_a_custom_month_start_the_due_day_falls_inside_the_budget_month()
    {
        var calendar = new PeriodCalendar(new PeriodSettings(25, 1)); // June = 25 May .. 24 June
        var rentOn5th = Schedule.MonthBased(Frequency.Monthly, M(2026, 6), dueDay: 5, ScheduleEnd.AfterOccurrences(1));
        var billOn28th = Schedule.MonthBased(Frequency.Monthly, M(2026, 6), dueDay: 28, ScheduleEnd.AfterOccurrences(1));

        Assert.Equal(new Occurrence(M(2026, 6), D(2026, 6, 5)), rentOn5th.OccurrencesIn(calendar, new BudgetYear(2026, 1)).Single());
        Assert.Equal(new Occurrence(M(2026, 6), D(2026, 5, 28)), billOn28th.OccurrencesIn(calendar, new BudgetYear(2026, 1)).Single());
    }

    [Fact]
    public void Biweekly_item_can_occur_three_times_in_one_month()
    {
        var pay = Schedule.DayBased(Frequency.Biweekly, D(2026, 1, 1), ScheduleEnd.Never);
        var january = pay.OccurrencesIn(Calendar, new BudgetYear(2026, 1)).Where(o => o.Month == M(2026, 1)).ToArray();

        Assert.Equal([D(2026, 1, 1), D(2026, 1, 15), D(2026, 1, 29)], january.Select(o => o.DueDate));
    }

    [Fact]
    public void Weekly_item_steps_seven_days_and_lands_in_the_budget_month_of_each_date()
    {
        var allowance = Schedule.DayBased(Frequency.Weekly, D(2026, 6, 3), ScheduleEnd.AfterOccurrences(5));
        var occurrences = allowance.OccurrencesIn(Calendar, new BudgetYear(2026, 1)).ToArray();

        Assert.Equal([D(2026, 6, 3), D(2026, 6, 10), D(2026, 6, 17), D(2026, 6, 24), D(2026, 7, 1)], occurrences.Select(o => o.DueDate));
        Assert.Equal(M(2026, 7), occurrences[^1].Month);
    }

    [Fact]
    public void One_time_item_occurs_once_in_its_month()
    {
        var service = Schedule.OneTime(M(2026, 3));

        Assert.Equal([M(2026, 3)], MonthsIn(service, 2026));
        Assert.Empty(MonthsIn(service, 2027));
        Assert.Null(service.OccurrencesIn(Calendar, new BudgetYear(2026, 1)).Single().DueDate);
    }

    [Fact]
    public void One_time_item_due_date_must_fall_in_its_month()
    {
        var service = Schedule.OneTime(M(2026, 12), dueDate: D(2026, 12, 18));

        Assert.Equal(D(2026, 12, 18), service.OccurrencesIn(Calendar, new BudgetYear(2026, 1)).Single().DueDate);
        Assert.Throws<ArgumentException>(() => Schedule.OneTime(M(2026, 12), dueDate: D(2027, 1, 2)).OccurrencesIn(Calendar, new BudgetYear(2026, 1)).ToArray());
    }

    [Fact]
    public void Open_ended_items_keep_appearing_in_later_years()
    {
        var rent = Schedule.MonthBased(Frequency.Monthly, M(2026, 1), dueDay: 5, ScheduleEnd.Never);

        Assert.Equal(12, MonthsIn(rent, 2030).Length);
    }

    [Fact]
    public void Nothing_occurs_before_the_start()
    {
        var rent = Schedule.MonthBased(Frequency.Monthly, M(2026, 1), dueDay: null, ScheduleEnd.Never);

        Assert.Empty(MonthsIn(rent, 2025));
    }

    [Theory]
    [InlineData(Frequency.Weekly)]
    [InlineData(Frequency.Biweekly)]
    [InlineData(Frequency.OneTime)]
    public void Month_based_schedules_reject_day_based_and_one_time_frequencies(Frequency frequency)
    {
        Assert.Throws<ArgumentException>(() => Schedule.MonthBased(frequency, M(2026, 1), null, ScheduleEnd.Never));
    }

    [Fact]
    public void Occurrence_count_must_be_positive_and_due_day_valid()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ScheduleEnd.AfterOccurrences(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => Schedule.MonthBased(Frequency.Monthly, M(2026, 1), dueDay: 32, ScheduleEnd.Never));
    }

    [Fact]
    public void Due_day_of_month_is_exposed_for_month_based_items_only()
    {
        Assert.Equal(5, Schedule.MonthBased(Frequency.Monthly, M(2026, 1), 5, ScheduleEnd.Never).DueDayOfMonth);
        Assert.Null(Schedule.MonthBased(Frequency.Monthly, M(2026, 1), null, ScheduleEnd.Never).DueDayOfMonth);
        Assert.Null(Schedule.DayBased(Frequency.Weekly, D(2026, 1, 1), ScheduleEnd.Never).DueDayOfMonth);
    }

    [Fact]
    public void Schedule_exposes_the_parameters_needed_to_rebuild_it()
    {
        var oneTime = Schedule.OneTime(new BudgetMonth(2026, 9), new DateOnly(2026, 9, 14));
        Assert.Equal(new BudgetMonth(2026, 9), oneTime.StartMonth);
        Assert.Equal(new DateOnly(2026, 9, 14), oneTime.OneTimeDueDate);
        Assert.Null(oneTime.StartDate);

        var quarterly = Schedule.MonthBased(Frequency.Quarterly, new BudgetMonth(2026, 2), 15, ScheduleEnd.Never);
        Assert.Equal(new BudgetMonth(2026, 2), quarterly.StartMonth);
        Assert.Null(quarterly.StartDate);
        Assert.Null(quarterly.OneTimeDueDate);

        var weekly = Schedule.DayBased(Frequency.Weekly, new DateOnly(2026, 1, 5), ScheduleEnd.Never);
        Assert.Equal(new DateOnly(2026, 1, 5), weekly.StartDate);
        Assert.Null(weekly.StartMonth);
        Assert.Null(weekly.OneTimeDueDate);
    }
}
