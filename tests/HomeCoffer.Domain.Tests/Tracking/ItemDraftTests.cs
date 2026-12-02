using HomeCoffer.Domain.Scheduling;
using HomeCoffer.Domain.Tracking;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Tracking;

public sealed class ItemDraftTests
{
    private static readonly GroupId Bills = GroupId.New();

    private static readonly Schedule[] Schedules =
    [
        Schedule.OneTime(M(2026, 9)),
        Schedule.OneTime(M(2026, 9), D(2026, 9, 14)),
        Schedule.MonthBased(Frequency.Monthly, M(2025, 1), 5, ScheduleEnd.Never),
        Schedule.MonthBased(Frequency.EveryTwoMonths, M(2026, 1), null, ScheduleEnd.Never),
        Schedule.MonthBased(Frequency.Quarterly, M(2026, 2), 31, ScheduleEnd.OnDate(D(2027, 12, 31))),
        Schedule.MonthBased(Frequency.SemiAnnual, M(2026, 3), 1, ScheduleEnd.AfterOccurrences(4)),
        Schedule.MonthBased(Frequency.Yearly, M(2026, 4), 15, ScheduleEnd.Never),
        Schedule.DayBased(Frequency.Weekly, D(2026, 1, 5), ScheduleEnd.Never),
        Schedule.DayBased(Frequency.Biweekly, D(2026, 1, 9), ScheduleEnd.AfterOccurrences(10)),
    ];

    // A plain loop instead of a theory: Schedule is not xunit-serializable, and the analyzer warning would fail the build.
    [Fact]
    public void Every_schedule_shape_survives_a_round_trip_through_a_draft()
    {
        foreach (var schedule in Schedules)
        {
            var item = new Item(ItemId.New(), "Rent", ItemKind.Expense, Try, TL(15000), schedule) { Group = Bills };

            var draft = ItemDraft.FromItem(item, Calendar);

            Assert.Empty(draft.Validate(Calendar));
            Assert.Equal(item, draft.ToItem(item.Id, Calendar));
        }
    }

    [Fact]
    public void A_new_draft_is_monthly_from_the_current_month_with_no_end()
    {
        var draft = ItemDraft.New(ItemKind.Income, Usd, D(2026, 6, 10), Calendar);

        Assert.Equal(ItemKind.Income, draft.Kind);
        Assert.Equal(Usd, draft.Currency);
        Assert.Equal(Frequency.Monthly, draft.Frequency);
        Assert.Equal(M(2026, 6), draft.StartMonth);
        Assert.Equal(D(2026, 6, 10), draft.StartDate);
        Assert.Equal(DueKind.None, draft.Due);
        Assert.Equal(EndKind.Never, draft.End);
    }

    [Fact]
    public void Name_is_required_and_trimmed()
    {
        var draft = Valid() with { Name = "   " };
        Assert.Contains(new DraftError(DraftField.Name, DraftProblem.Required), draft.Validate(Calendar));

        var item = (Valid() with { Name = "  Rent " }).ToItem(ItemId.New(), Calendar);
        Assert.Equal("Rent", item.Name);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void Planned_amount_must_be_positive(int amount)
    {
        var draft = Valid() with { PlannedAmount = amount };

        Assert.Equal([new DraftError(DraftField.PlannedAmount, DraftProblem.MustBePositive)], draft.Validate(Calendar));
    }

    [Fact]
    public void Planned_amount_is_optional()
    {
        var item = (Valid() with { PlannedAmount = null }).ToItem(ItemId.New(), Calendar);

        Assert.Null(item.PlannedAmount);
    }

    [Theory]
    [InlineData(null, DraftProblem.Required)]
    [InlineData(0, DraftProblem.OutOfRange)]
    [InlineData(32, DraftProblem.OutOfRange)]
    public void A_day_of_month_due_needs_a_day_from_1_to_31(int? day, DraftProblem problem)
    {
        var draft = Valid() with { Due = DueKind.DayOfMonth, DueDay = day };

        Assert.Equal([new DraftError(DraftField.Due, problem)], draft.Validate(Calendar));
    }

    [Fact]
    public void A_one_time_due_date_must_fall_in_its_month()
    {
        var draft = Valid() with { Frequency = Frequency.OneTime, StartMonth = M(2026, 9), Due = DueKind.Date, DueDate = D(2026, 10, 1) };

        Assert.Equal([new DraftError(DraftField.Due, DraftProblem.OutsideStartMonth)], draft.Validate(Calendar));
    }

    [Fact]
    public void A_one_time_date_due_is_required_once_chosen()
    {
        var draft = Valid() with { Frequency = Frequency.OneTime, Due = DueKind.Date, DueDate = null };

        Assert.Equal([new DraftError(DraftField.Due, DraftProblem.Required)], draft.Validate(Calendar));
    }

    [Fact]
    public void Due_settings_that_do_not_apply_to_the_frequency_are_ignored()
    {
        var weekly = Valid() with { Frequency = Frequency.Weekly, StartDate = D(2026, 1, 5), Due = DueKind.DayOfMonth, DueDay = 99 };
        var monthlyWithDate = Valid() with { Due = DueKind.Date, DueDate = null };

        Assert.Empty(weekly.Validate(Calendar));
        Assert.Empty(monthlyWithDate.Validate(Calendar));
        Assert.Null(monthlyWithDate.ToItem(ItemId.New(), Calendar).Schedule.DueDayOfMonth);
    }

    [Fact]
    public void An_end_date_is_required_and_not_before_the_start()
    {
        var missing = Valid() with { End = EndKind.OnDate, EndDate = null };
        var early = Valid() with { StartMonth = M(2026, 3), End = EndKind.OnDate, EndDate = D(2026, 2, 28) };
        var weeklyEarly = Valid() with { Frequency = Frequency.Weekly, StartDate = D(2026, 3, 10), End = EndKind.OnDate, EndDate = D(2026, 3, 9) };

        Assert.Equal([new DraftError(DraftField.End, DraftProblem.Required)], missing.Validate(Calendar));
        Assert.Equal([new DraftError(DraftField.End, DraftProblem.BeforeStart)], early.Validate(Calendar));
        Assert.Equal([new DraftError(DraftField.End, DraftProblem.BeforeStart)], weeklyEarly.Validate(Calendar));
    }

    [Theory]
    [InlineData(null, DraftProblem.Required)]
    [InlineData(0, DraftProblem.MustBePositive)]
    public void An_occurrence_count_is_required_and_at_least_one(int? count, DraftProblem problem)
    {
        var draft = Valid() with { End = EndKind.AfterOccurrences, EndCount = count };

        Assert.Equal([new DraftError(DraftField.End, problem)], draft.Validate(Calendar));
    }

    [Fact]
    public void One_time_items_ignore_the_end()
    {
        var draft = Valid() with { Frequency = Frequency.OneTime, End = EndKind.AfterOccurrences, EndCount = null };

        Assert.Empty(draft.Validate(Calendar));
        Assert.Equal(ScheduleEnd.Never, draft.ToItem(ItemId.New(), Calendar).Schedule.End);
    }

    [Fact]
    public void An_invalid_draft_cannot_become_an_item() =>
        Assert.Throws<InvalidOperationException>(() => (Valid() with { Name = "" }).ToItem(ItemId.New(), Calendar));

    private static ItemDraft Valid() =>
        ItemDraft.New(ItemKind.Expense, Try, D(2026, 1, 15), Calendar) with { Name = "Rent", PlannedAmount = 15000 };
}
