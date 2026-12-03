using HomeCoffer.Domain.Loans;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Tracking;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;
using MoneyValue = HomeCoffer.Domain.Monetary.Money;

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

    /// <summary>The default loan state: one initial segment and one initial principal, plus anything given.</summary>
    public static LoanState State(Loan loan, IEnumerable<PlanSegment>? segments = null, IEnumerable<PrincipalRecord>? principals = null,
        IEnumerable<LoanPayment>? payments = null, IEnumerable<CellRecord>? records = null) =>
        LoanState.Of(loan,
            segments ?? [Segment(loan, D(2026, 1, 10))],
            principals ?? [Principal(loan, D(2026, 1, 1), 280000)],
            payments ?? [],
            records ?? []);

    /// <summary>A realized instalment cell: paid <paramref name="paid"/> against the frozen plan <paramref name="plan"/>.</summary>
    public static CellRecord Paid(Loan loan, BudgetMonth month, MoneyValue paid, MoneyValue? plan = null) =>
        CellRecord.Start(loan.Id, loan.Currency, month, plan ?? paid, new SubEntry(paid, new DateOnly(month.Year, month.Month, 10)));

    public static IReadOnlyList<Instalment> Instalments(LoanState state) => LoanPlan.Instalments(state, Calendar);
}
