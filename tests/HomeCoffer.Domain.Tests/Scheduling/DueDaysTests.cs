using HomeCoffer.Domain.Scheduling;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Scheduling;

public sealed class DueDaysTests
{
    [Fact]
    public void A_due_day_falls_on_that_day_or_the_last_day_of_a_shorter_month()
    {
        Assert.Equal(D(2026, 3, 15), DueDays.In(15, M(2026, 3), Calendar));
        Assert.Equal(D(2026, 2, 28), DueDays.In(31, M(2026, 2), Calendar));
    }

    [Fact]
    public void The_first_month_is_this_month_until_its_due_day_has_passed()
    {
        Assert.Equal(M(2026, 6), DueDays.FirstMonthOnOrAfter(15, D(2026, 6, 15), Calendar));
        Assert.Equal(M(2026, 7), DueDays.FirstMonthOnOrAfter(15, D(2026, 6, 16), Calendar));
    }
}
