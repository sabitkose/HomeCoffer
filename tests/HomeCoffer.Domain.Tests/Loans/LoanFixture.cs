using HomeCoffer.Domain.Loans;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Loans;

/// <summary>A TRY "Home loan": by default 12 monthly instalments of 25,000 on the 10th from 10 January 2026, principal 280,000.</summary>
internal static class LoanFixture
{
    public static Loan NewLoan(string name = "Home loan") => new(LoanId.New(), name, Try);

    public static PlanSegment Segment(Loan loan, DateOnly start, decimal amount = 25000, int count = 12,
        LoanFrequency frequency = LoanFrequency.Monthly, int? day = 10, SegmentSource source = SegmentSource.Initial) =>
        new(Guid.NewGuid(), loan.Id, frequency, start, frequency == LoanFrequency.Monthly ? day : null, TL(amount), count, source);

    public static PrincipalRecord Principal(Loan loan, DateOnly date, decimal amount, PrincipalSource source = PrincipalSource.Initial) =>
        new(Guid.NewGuid(), loan.Id, date, TL(amount), source);
}
