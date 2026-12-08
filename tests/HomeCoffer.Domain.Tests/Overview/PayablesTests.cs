using HomeCoffer.Domain.Overview;
using HomeCoffer.Domain.Snapshots;
using HomeCoffer.Domain.Tracking;
using static HomeCoffer.Domain.Tests.Overview.OverviewFixture;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Overview;

public sealed class PayablesTests
{
    [Fact]
    public void Every_open_payment_is_listed_and_income_is_not()
    {
        var payables = Payables.Through(M(2026, 6), Sources(), Today, Calendar);

        var rows = payables.Select(p => (p.Source, p.Name, p.Month, p.DueDate, p.Status, p.Amount)).ToArray();
        Assert.Equal(
        [
            (PayableSource.Item, "Rent", M(2026, 6), (DateOnly?)D(2026, 6, 5), CellStatus.Overdue, TL(17000)),
            (PayableSource.Item, "Internet", M(2026, 6), D(2026, 6, 20), CellStatus.Planned, TL(450)),
            (PayableSource.Item, "Market", M(2026, 6), null, CellStatus.Realized, TL(3650)),
            (PayableSource.Item, "Electricity", M(2026, 5), D(2026, 5, 5), CellStatus.Overdue, TL(900)),
            (PayableSource.Item, "Electricity", M(2026, 6), D(2026, 6, 5), CellStatus.Overdue, TL(900)),
            (PayableSource.Item, "Streaming", M(2026, 6), D(2026, 6, 20), CellStatus.Planned, Dollars(15)),
            (PayableSource.Card, "Card", M(2026, 6), D(2026, 6, 15), CellStatus.Planned, TL(9000)),
            (PayableSource.Loan, "Home loan", M(2026, 6), D(2026, 6, 10), CellStatus.Overdue, TL(25000)),
            (PayableSource.PersonalDebt, "Brother", M(2026, 6), D(2026, 6, 15), CellStatus.Planned, TL(5000)),
        ], rows);
        Assert.True(payables.Single(p => p.Name == "Market").IsPotential);
    }

    [Fact]
    public void Later_months_are_listed_up_to_the_given_month()
    {
        var july = Payables.Through(M(2026, 7), Sources(), Today, Calendar).Where(p => p.Month == M(2026, 7)).ToArray();

        Assert.Contains(july, p => p is { Name: "Rent", Status: CellStatus.Planned } && p.DueDate == D(2026, 7, 5));
        Assert.Contains(july, p => p is { Source: PayableSource.Loan, Status: CellStatus.Planned });
    }

    [Fact]
    public void An_overdue_cell_of_an_earlier_budget_year_stays_open()
    {
        var internet = Monthly("Internet", ItemKind.Expense, TL(450), dueDay: 10, start: M(2025, 11));
        var sources = SnapshotSources.None with
        {
            Items = [internet],
            Records = [CellRecord.Realized(internet, M(2025, 11), TL(450), D(2025, 11, 10), Calendar)],
        };

        var payables = Payables.Through(M(2026, 1), sources, D(2026, 1, 8), Calendar);

        Assert.Equal([(M(2025, 12), CellStatus.Overdue), (M(2026, 1), CellStatus.Planned)],
            payables.Select(p => (p.Month, p.Status)).ToArray());
    }
}
