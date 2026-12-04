using HomeCoffer.Domain.Loans;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Tracking;
using static HomeCoffer.Domain.Tests.Loans.LoanFixture;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Loans;

public sealed class LoanRowsTests
{
    private static readonly BudgetYear Year = new(2026, 1);
    private static readonly DateOnly Today = D(2026, 6, 10);

    [Fact]
    public void Loans_are_grouped_under_one_heading_per_currency_in_order()
    {
        var home = NewLoan();
        var car = NewLoan("Car loan");
        var usd = new Loan(LoanId.New(), "Dollar loan", Usd);
        var usdState = LoanState.Of(usd,
            [new PlanSegment(Guid.NewGuid(), usd.Id, LoanFrequency.Monthly, D(2026, 1, 5), 5, Dollars(300), 12, SegmentSource.Initial)],
            [new PrincipalRecord(Guid.NewGuid(), usd.Id, D(2026, 1, 1), Dollars(3000), PrincipalSource.Initial)], [], []);

        var sections = LoanRows.Build(Year, [State(home), usdState, State(car)], Today, Calendar);

        Assert.Equal([Try, Usd], sections.Headings.Select(h => h.Currency));
        Assert.Equal(["Home loan", "Car loan"], sections.Headings[0].Rows.Select(r => r.Loan.Name));
        Assert.Equal(TL(50000), sections.Headings[0].Cells[6].Total);
        Assert.Equal(CellStatus.Planned, sections.Headings[0].Cells[6].Status);
        Assert.Equal(CellStatus.Overdue, sections.Headings[0].Cells[0].Status);
        Assert.Equal(TL(600000), sections.Headings[0].AnnualTotal);
        Assert.Equal(3, sections.InstalmentLines.Count);
    }

    [Fact]
    public void A_loan_with_nothing_in_the_year_is_hidden_unless_show_all()
    {
        var loan = NewLoan();
        var later = State(loan, [Segment(loan, D(2028, 1, 10))]);

        Assert.Empty(LoanRows.Build(Year, [later], Today, Calendar).Headings);
        Assert.Single(LoanRows.Build(Year, [later], Today, Calendar, showAll: true).Headings);
    }

    [Fact]
    public void Only_loans_with_payments_in_the_year_have_a_movements_row()
    {
        var loan = NewLoan();
        var paid = State(loan, payments: [new LoanPayment(Guid.NewGuid(), loan.Id, LoanPaymentKind.Prepayment, D(2026, 3, 5), TL(10000))]);

        var sections = LoanRows.Build(Year, [paid, State(NewLoan("Car loan"))], Today, Calendar);

        var row = Assert.Single(sections.Movements);
        Assert.Same(loan, row.Loan);
        Assert.Equal(TL(10000), row.AnnualTotal);
        Assert.Equal(CellStatus.Realized, row.Cells[2].Status);
    }

    [Fact]
    public void Instalments_count_in_the_grid_totals_as_expenses_and_movements_do_not()
    {
        var loan = NewLoan();
        var state = State(loan, payments: [new LoanPayment(Guid.NewGuid(), loan.Id, LoanPaymentKind.Prepayment, D(2026, 7, 5), TL(10000))]);
        var sections = LoanRows.Build(Year, [state], Today, Calendar);

        var grid = PaymentGrid.Build(Year, [], [], [], Today, Calendar, showAll: false, sections.InstalmentLines);

        Assert.Equal(TL(25000), grid.MonthTotals[6].For(Try).Expense);
        Assert.Equal(TL(300000), grid.AnnualTotals.For(Try).Expense);
        Assert.Equal(TL(-25000), grid.MonthTotals[6].For(Try).Difference);
    }
}
