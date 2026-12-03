using HomeCoffer.Domain.Loans;
using HomeCoffer.Domain.Tracking;
using static HomeCoffer.Domain.Tests.Loans.LoanFixture;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Loans;

public sealed class LoanCellTests
{
    private static CellView Cell(LoanState state, int month, DateOnly today) =>
        LoanEvaluator.Evaluate(state, Instalments(state), M(2026, month), today, Calendar);

    [Fact]
    public void A_future_instalment_is_planned_and_a_past_one_overdue()
    {
        var state = State(NewLoan());

        Assert.Equal(CellStatus.Planned, Cell(state, 6, D(2026, 6, 10)).Status); // due today
        Assert.Equal(CellStatus.Overdue, Cell(state, 6, D(2026, 6, 11)).Status);
        Assert.Equal(CellStatus.Overdue, Cell(state, 5, D(2026, 6, 1)).Status);
        var cell = Cell(state, 7, D(2026, 6, 10));
        Assert.Equal(ItemKind.Expense, cell.Kind);
        Assert.Equal(TL(25000), cell.Planned);
        Assert.Equal(TL(25000), cell.Effective);
    }

    [Fact]
    public void A_month_without_an_instalment_is_empty()
    {
        var state = State(NewLoan()); // 12 instalments, January–December 2026

        var after = LoanEvaluator.Evaluate(state, Instalments(state), M(2027, 1), D(2026, 6, 10), Calendar);

        Assert.Equal(CellStatus.Empty, after.Status);
        Assert.True(after.Effective.IsZero);
        Assert.Null(after.Planned);
    }

    [Fact]
    public void Paying_less_than_planned_is_adverse_and_leaves_a_potential_while_the_month_runs()
    {
        var loan = NewLoan();
        var state = State(loan, records: [Paid(loan, M(2026, 6), TL(20000), TL(25000))]);

        var running = Cell(state, 6, D(2026, 6, 20));
        var ended = Cell(state, 6, D(2026, 7, 1));

        Assert.Equal(CellStatus.Realized, running.Status);
        Assert.True(running.AdverseDeviation);
        Assert.Equal(TL(-5000), running.Deviation);
        Assert.Equal(TL(5000), running.Potential);
        Assert.True(ended.Potential.IsZero);
    }

    [Fact]
    public void Paying_more_than_planned_is_not_adverse()
    {
        var loan = NewLoan();
        var state = State(loan, records: [Paid(loan, M(2026, 6), TL(26000), TL(25000))]);

        Assert.False(Cell(state, 6, D(2026, 6, 20)).AdverseDeviation);
    }

    [Fact]
    public void The_overdue_amount_adds_up_the_overdue_months()
    {
        var loan = NewLoan();
        var state = State(loan, records: [Paid(loan, M(2026, 1), TL(25000)), Paid(loan, M(2026, 2), TL(25000))]);

        Assert.Equal(TL(75000), LoanEvaluator.OverdueAmount(state, Instalments(state), D(2026, 6, 1), Calendar)); // March–May
    }

    [Fact]
    public void A_movement_cell_adds_up_the_months_payments()
    {
        var loan = NewLoan();
        var first = new LoanPayment(Guid.NewGuid(), loan.Id, LoanPaymentKind.Prepayment, D(2026, 3, 5), TL(10000));
        var second = new LoanPayment(Guid.NewGuid(), loan.Id, LoanPaymentKind.Prepayment, D(2026, 3, 25), TL(5000));
        var state = State(loan, payments: [second, first]);

        var march = LoanEvaluator.Movement(state, M(2026, 3), Calendar);
        var april = LoanEvaluator.Movement(state, M(2026, 4), Calendar);

        Assert.Equal(CellStatus.Realized, march.Status);
        Assert.Equal(TL(15000), march.Total);
        Assert.Equal([first, second], march.Payments);
        Assert.Equal(CellStatus.Empty, april.Status);
        Assert.True(april.Total.IsZero);
    }
}
