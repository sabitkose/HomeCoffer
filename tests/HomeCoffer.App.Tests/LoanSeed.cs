using HomeCoffer.Data;
using HomeCoffer.Domain.Loans;
using HomeCoffer.Domain.Monetary;

namespace HomeCoffer.App.Tests;

/// <summary>Adds a loan: by default "Home loan", TRY, 12 monthly instalments of 25,000 on the 10th from 10 January 2026, principal 280,000.</summary>
internal static class LoanSeed
{
    public static Loan AddLoan(BudgetStore store, string name = "Home loan", string currency = "TRY", DateOnly? next = null, int count = 12,
        decimal amount = 25000, decimal principal = 280000, int? total = 120)
    {
        var code = Currency.Parse(currency);
        var start = next ?? new DateOnly(2026, 1, 10);
        var loan = new Loan(LoanId.New(), name, code) { TotalInstalments = total };
        store.AddLoan(loan, new LoanStart(
            new PlanSegment(Guid.NewGuid(), loan.Id, LoanFrequency.Monthly, start, start.Day, new Money(amount, code), count, SegmentSource.Initial),
            new PrincipalRecord(Guid.NewGuid(), loan.Id, new DateOnly(2026, 1, 1), new Money(principal, code), PrincipalSource.Initial)));
        return loan;
    }
}
