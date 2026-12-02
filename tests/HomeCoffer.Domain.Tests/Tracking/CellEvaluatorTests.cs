using HomeCoffer.Domain.Scheduling;
using HomeCoffer.Domain.Tracking;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Tracking;

public class CellEvaluatorTests
{
    private static readonly Item Rent = Monthly("Rent", ItemKind.Expense, TL(15000), dueDay: 5);
    private static readonly Item Market = Monthly("Market", ItemKind.Expense, TL(6000));

    [Fact]
    public void Future_occurrence_is_planned_with_the_item_amount()
    {
        var cell = Evaluate(Rent, M(2026, 4), null, today: D(2026, 3, 10));

        Assert.Equal(CellStatus.Planned, cell.Status);
        Assert.Equal(TL(15000), cell.Planned);
        Assert.Null(cell.Actual);
        Assert.Equal(TL(15000), cell.Effective);
    }

    [Fact]
    public void Planned_entry_is_overdue_once_its_due_date_has_passed_even_mid_month()
    {
        Assert.Equal(CellStatus.Overdue, Evaluate(Rent, M(2026, 3), null, today: D(2026, 3, 10)).Status);
        Assert.Equal(CellStatus.Planned, Evaluate(Rent, M(2026, 3), null, today: D(2026, 3, 5)).Status);
    }

    [Fact]
    public void Planned_entry_without_due_date_is_overdue_only_after_its_month()
    {
        Assert.Equal(CellStatus.Planned, Evaluate(Market, M(2026, 12), null, today: D(2026, 12, 31)).Status);
        Assert.Equal(CellStatus.Overdue, Evaluate(Market, M(2026, 11), null, today: D(2026, 12, 1)).Status);
    }

    [Fact]
    public void Month_without_occurrence_or_record_is_empty()
    {
        var gas = new Item(ItemId.New(), "Gas", ItemKind.Expense, Try, TL(1400),
            Schedule.MonthBased(Frequency.EveryTwoMonths, M(2026, 1), null, ScheduleEnd.Never));

        var cell = Evaluate(gas, M(2026, 2), null, today: D(2026, 1, 15));

        Assert.Equal(CellStatus.Empty, cell.Status);
        Assert.True(cell.Effective.IsZero);
    }

    [Fact]
    public void Realizing_with_a_higher_expense_shows_an_adverse_deviation()
    {
        var electricity = Monthly("Electricity", ItemKind.Expense, TL(900));
        var record = CellRecord.Realized(electricity, M(2026, 6), TL(950), D(2026, 6, 12), Calendar);

        var cell = Evaluate(electricity, M(2026, 6), record, today: D(2026, 6, 12));

        Assert.Equal(CellStatus.Realized, cell.Status);
        Assert.Equal(TL(950), cell.Actual);
        Assert.Equal(TL(900), cell.Planned);
        Assert.True(cell.AdverseDeviation);
        Assert.Equal(TL(50), cell.Deviation);
    }

    [Fact]
    public void Spending_less_than_planned_is_not_adverse_and_leaves_potential_spending_until_month_end()
    {
        var record = CellRecord.WithSubEntry(Market, M(2026, 6), new SubEntry(TL(2350), D(2026, 6, 3)), Calendar);

        var midMonth = Evaluate(Market, M(2026, 6), record, today: D(2026, 6, 15));
        Assert.Equal(CellStatus.Realized, midMonth.Status);
        Assert.False(midMonth.AdverseDeviation);
        Assert.Equal(TL(3650), midMonth.Potential);

        var afterMonth = Evaluate(Market, M(2026, 6), record, today: D(2026, 7, 1));
        Assert.True(afterMonth.Potential.IsZero);
    }

    [Fact]
    public void Income_shortfall_is_adverse_only_after_the_month_ends()
    {
        var freelance = Monthly("Freelance", ItemKind.Income, TL(12000));
        var record = CellRecord.Realized(freelance, M(2026, 6), TL(5000), D(2026, 6, 14), Calendar);

        var midMonth = Evaluate(freelance, M(2026, 6), record, today: D(2026, 6, 15));
        Assert.False(midMonth.AdverseDeviation);
        Assert.Equal(TL(7000), midMonth.Potential);

        var afterMonth = Evaluate(freelance, M(2026, 6), record, today: D(2026, 7, 1));
        Assert.True(afterMonth.AdverseDeviation);
        Assert.True(afterMonth.Potential.IsZero);
    }

    [Fact]
    public void Sub_entries_are_summed_and_a_refund_reduces_the_net_amount()
    {
        var clothing = Monthly("Clothing", ItemKind.Expense, TL(3000));
        var record = CellRecord.WithSubEntry(clothing, M(2026, 6), new SubEntry(TL(5000), D(2026, 6, 2)), Calendar);
        record.AddSubEntry(new SubEntry(TL(-2000), D(2026, 6, 9)));

        var cell = Evaluate(clothing, M(2026, 6), record, today: D(2026, 6, 30));

        Assert.Equal(TL(3000), cell.Actual);
        Assert.False(cell.AdverseDeviation);
    }

    [Fact]
    public void Realized_entries_keep_the_planned_amount_valid_when_they_were_realized()
    {
        var rent = Monthly("Rent", ItemKind.Expense, TL(15000), dueDay: 5);
        var january = CellRecord.Realized(rent, M(2026, 1), TL(15000), D(2026, 1, 5), Calendar);

        var raised = rent with { PlannedAmount = TL(17000) };

        var januaryCell = Evaluate(raised, M(2026, 1), january, today: D(2026, 4, 1));
        Assert.Equal(TL(15000), januaryCell.Planned);
        Assert.False(januaryCell.AdverseDeviation);
        Assert.Equal(TL(17000), Evaluate(raised, M(2026, 4), null, today: D(2026, 4, 1)).Planned);
    }

    [Fact]
    public void Unplanned_entry_has_no_plan_no_warning_and_no_potential()
    {
        var gas = new Item(ItemId.New(), "Gas", ItemKind.Expense, Try, TL(1400),
            Schedule.MonthBased(Frequency.EveryTwoMonths, M(2026, 1), null, ScheduleEnd.Never));
        var extra = CellRecord.Realized(gas, M(2026, 2), TL(700), D(2026, 2, 20), Calendar);

        var cell = Evaluate(gas, M(2026, 2), extra, today: D(2026, 2, 21));

        Assert.Equal(CellStatus.Realized, cell.Status);
        Assert.Null(cell.Planned);
        Assert.False(cell.AdverseDeviation);
        Assert.True(cell.Potential.IsZero);
    }

    [Fact]
    public void Item_without_a_planned_amount_produces_no_planned_entries()
    {
        var repairs = new Item(ItemId.New(), "Repairs", ItemKind.Expense, Try, PlannedAmount: null, Schedule.OneTime(M(2026, 3)));

        Assert.Equal(CellStatus.Empty, Evaluate(repairs, M(2026, 3), null, today: D(2026, 3, 1)).Status);
    }

    [Fact]
    public void Biweekly_item_plans_the_sum_of_its_occurrences_in_the_month()
    {
        var pay = new Item(ItemId.New(), "Installment", ItemKind.Expense, Try, TL(2000),
            Schedule.DayBased(Frequency.Biweekly, D(2026, 1, 1), ScheduleEnd.Never));

        Assert.Equal(TL(6000), Evaluate(pay, M(2026, 1), null, today: D(2025, 12, 1)).Planned);
    }

    [Fact]
    public void Biweekly_item_is_overdue_when_any_unpaid_occurrence_date_has_passed()
    {
        var pay = new Item(ItemId.New(), "Installment", ItemKind.Expense, Try, TL(2000),
            Schedule.DayBased(Frequency.Biweekly, D(2026, 1, 1), ScheduleEnd.Never));

        Assert.Equal(CellStatus.Overdue, Evaluate(pay, M(2026, 1), null, today: D(2026, 1, 2)).Status);
    }

    [Fact]
    public void Undoing_a_realization_by_removing_the_record_returns_the_entry_to_planned()
    {
        var realized = Evaluate(Rent, M(2026, 4), CellRecord.Realized(Rent, M(2026, 4), TL(15000), D(2026, 4, 5), Calendar), today: D(2026, 4, 3));
        Assert.Equal(CellStatus.Realized, realized.Status);

        var undone = Evaluate(Rent, M(2026, 4), record: null, today: D(2026, 4, 3));

        Assert.Equal(CellStatus.Planned, undone.Status);
        Assert.Equal(TL(15000), undone.Planned);
        Assert.Null(undone.Actual);
    }

    [Fact]
    public void Undoing_an_unplanned_entry_leaves_the_cell_empty()
    {
        var gas = new Item(ItemId.New(), "Gas", ItemKind.Expense, Try, TL(1400),
            Schedule.MonthBased(Frequency.EveryTwoMonths, M(2026, 1), null, ScheduleEnd.Never));

        Assert.Equal(CellStatus.Empty, Evaluate(gas, M(2026, 2), record: null, today: D(2026, 2, 21)).Status);
    }

    [Fact]
    public void A_late_payment_stays_in_its_own_cell_with_the_real_payment_date()
    {
        var november = CellRecord.Realized(Rent, M(2026, 11), TL(15000), D(2026, 12, 2), Calendar);

        var cell = Evaluate(Rent, M(2026, 11), november, today: D(2026, 12, 3));

        Assert.Equal(CellStatus.Realized, cell.Status);
        Assert.Equal(M(2026, 11), november.Month);
        Assert.Equal(D(2026, 12, 2), november.SubEntries.Single().Date);
    }

    [Fact]
    public void Entries_must_be_in_the_item_currency()
    {
        Assert.Throws<ArgumentException>(() => CellRecord.Realized(Rent, M(2026, 4), Dollars(500), D(2026, 4, 5), Calendar));
    }
}
