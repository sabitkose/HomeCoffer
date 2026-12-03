using HomeCoffer.Domain.Loans;
using HomeCoffer.Domain.Tracking;
using static HomeCoffer.Domain.Tests.Loans.LoanFixture;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Loans;

public sealed class LoanModelTests
{
    [Fact]
    public void A_loan_id_is_a_line_id()
    {
        var id = LoanId.New();

        LineId line = id;

        Assert.Equal(id.Value, line.Value);
    }

    [Fact]
    public void A_loan_needs_a_name()
    {
        Assert.Throws<ArgumentException>(() => new Loan(LoanId.New(), " ", Try));
    }

    [Fact]
    public void Optional_loan_fields_are_checked()
    {
        var loan = NewLoan();

        Assert.Throws<ArgumentOutOfRangeException>(() => loan with { InterestRate = -1 });
        Assert.Throws<ArgumentException>(() => loan with { OriginalAmount = TL(0) });
        Assert.Throws<ArgumentException>(() => loan with { OriginalAmount = Dollars(1000) });
        Assert.Throws<ArgumentOutOfRangeException>(() => loan with { TotalInstalments = 0 });
        Assert.Equal(120, (loan with { TotalInstalments = 120 }).TotalInstalments);
    }

    [Fact]
    public void A_monthly_segment_needs_a_payment_day_and_the_others_none()
    {
        var loan = NewLoan();

        Assert.Throws<ArgumentException>(() => Segment(loan, D(2026, 1, 10), day: null));
        Assert.Throws<ArgumentException>(() => Segment(loan, D(2026, 1, 10), day: 32));
        Assert.Throws<ArgumentException>(() =>
            new PlanSegment(Guid.NewGuid(), loan.Id, LoanFrequency.Weekly, D(2026, 1, 10), 10, TL(500), 4, SegmentSource.Initial));
        Assert.Null(Segment(loan, D(2026, 1, 10), frequency: LoanFrequency.Weekly).PaymentDay);
    }

    [Fact]
    public void A_segment_has_a_positive_amount_and_count()
    {
        var loan = NewLoan();

        Assert.Throws<ArgumentException>(() => Segment(loan, D(2026, 1, 10), amount: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => Segment(loan, D(2026, 1, 10), count: 0));
    }

    [Fact]
    public void A_principal_can_be_zero_but_not_negative()
    {
        var loan = NewLoan();

        Assert.True(Principal(loan, D(2026, 1, 1), 0).Amount.IsZero);
        Assert.Throws<ArgumentException>(() => Principal(loan, D(2026, 1, 1), -1));
        Assert.True(Principal(loan, D(2026, 1, 1), 1, PrincipalSource.Manual).IsDeletable);
        Assert.True(Principal(loan, D(2026, 1, 1), 1, PrincipalSource.Instalment).IsDeletable);
        Assert.False(Principal(loan, D(2026, 1, 1), 1).IsDeletable);
    }

    [Fact]
    public void A_loan_payment_is_positive()
    {
        var loan = NewLoan();

        Assert.Throws<ArgumentException>(() => new LoanPayment(Guid.NewGuid(), loan.Id, LoanPaymentKind.Payoff, D(2026, 3, 1), TL(0)));
    }
}
