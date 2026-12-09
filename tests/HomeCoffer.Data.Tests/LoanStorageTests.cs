using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Loans;
using static HomeCoffer.Data.Tests.StoreFixture;

namespace HomeCoffer.Data.Tests;

public sealed class LoanStorageTests : IDisposable
{
    private readonly BudgetDatabase _database = BudgetDatabase.OpenInMemory();
    private readonly BudgetStore _store;

    public LoanStorageTests() => _store = NewStore(_database);

    public void Dispose()
    {
        ReplayAssert.Matches(_database);
        _database.Dispose();
    }

    /// <summary>A TRY loan: 12 monthly instalments of 25,000 on the 10th from 10 January 2026, principal 280,000.</summary>
    internal static (Loan Loan, LoanStart Start) NewLoan(string name = "Home loan")
    {
        var loan = new Loan(LoanId.New(), name, Try)
        {
            InterestRate = 3.2m, InterestPeriod = InterestPeriod.Yearly, OriginalAmount = TL(300000), TotalInstalments = 120, Note = "Fixed rate",
        };
        var start = new LoanStart(
            new PlanSegment(Guid.NewGuid(), loan.Id, LoanFrequency.Monthly, D(2026, 1, 10), 10, TL(25000), 12, SegmentSource.Initial),
            new PrincipalRecord(Guid.NewGuid(), loan.Id, D(2026, 1, 1), TL(280000), PrincipalSource.Initial));
        return (loan, start);
    }

    [Fact]
    public void A_loan_round_trips_with_its_start()
    {
        var (loan, start) = NewLoan();

        _store.AddLoan(loan, start);

        Assert.Equal(loan, Assert.Single(_store.LoadLoans()));
        var state = _store.LoadLoanState(loan.Id);
        Assert.Equal(start.Segment, Assert.Single(state.Segments));
        Assert.Equal(start.Principal, Assert.Single(state.Principals));
        Assert.Empty(state.Payments);
        Assert.Empty(state.Records);
        Assert.Equal("LoanAdded", Assert.Single(Log(_database)).Kind);
    }

    [Fact]
    public void Loans_load_in_the_order_added_with_their_own_rows()
    {
        var (home, homeStart) = NewLoan();
        var (car, carStart) = NewLoan("Car loan");
        _store.AddLoan(home, homeStart);
        _store.AddLoan(car, carStart);

        var states = _store.LoadLoanStates();

        Assert.Equal(["Home loan", "Car loan"], states.Select(s => s.Loan.Name));
        Assert.All(states, s => Assert.Single(s.Segments));
        Assert.Equal(carStart.Segment, states[1].Segments[0]);
    }

    [Fact]
    public void Editing_keeps_the_start_unless_a_new_one_is_given()
    {
        var (loan, start) = NewLoan();
        _store.AddLoan(loan, start);

        _store.UpdateLoan(loan with { Name = "Mortgage" });
        var corrected = new LoanStart(start.Segment with { Id = Guid.NewGuid(), Amount = TL(24000) },
            start.Principal with { Id = Guid.NewGuid(), Amount = TL(275000) });
        _store.UpdateLoan(loan with { Name = "Mortgage" }, corrected);

        var state = _store.LoadLoanState(loan.Id);
        Assert.Equal("Mortgage", state.Loan.Name);
        Assert.Equal(TL(24000), Assert.Single(state.Segments).Amount);
        Assert.Equal(TL(275000), Assert.Single(state.Principals).Amount);
        Assert.Equal(["LoanAdded", "LoanChanged", "LoanChanged"], Log(_database).Select(r => r.Kind));
    }

    [Fact]
    public void A_principal_update_locks_the_start()
    {
        var (loan, start) = NewLoan();
        _store.AddLoan(loan, start);
        _store.SetPrincipal(new PrincipalRecord(Guid.NewGuid(), loan.Id, D(2026, 3, 1), TL(250000), PrincipalSource.Manual));
        var corrected = new LoanStart(start.Segment with { Id = Guid.NewGuid(), Count = 10 },
            start.Principal with { Id = Guid.NewGuid() });

        var refusal = Assert.Throws<LoanRefusedException>(() => _store.UpdateLoan(loan, corrected));

        Assert.Equal(LoanProblem.StartLocked, refusal.Problem);
        var state = _store.LoadLoanState(loan.Id);
        Assert.Equal(TL(250000), state.LatestPrincipal.Amount);
        Assert.Equal(12, Assert.Single(state.Segments).Count);
    }

    [Fact]
    public void An_unchanged_loan_writes_nothing()
    {
        var (loan, start) = NewLoan();
        _store.AddLoan(loan, start);

        _store.UpdateLoan(loan);

        Assert.Single(Log(_database));
    }

    [Fact]
    public void A_currency_change_needs_a_new_start_in_that_currency()
    {
        var (loan, start) = NewLoan();
        _store.AddLoan(loan, start);
        var dollars = loan with { Currency = Usd, OriginalAmount = null };

        Assert.Throws<ArgumentException>(() => _store.UpdateLoan(dollars));
        _store.UpdateLoan(dollars, new LoanStart(start.Segment with { Amount = Dollars(500) }, start.Principal with { Amount = Dollars(5000) }));

        Assert.Equal(Dollars(5000), _store.LoadLoanState(loan.Id).LatestPrincipal.Amount);
    }

    [Fact]
    public void A_start_of_another_loan_or_in_another_currency_is_refused()
    {
        var (loan, start) = NewLoan();
        var (_, otherStart) = NewLoan();

        Assert.Throws<ArgumentException>(() => _store.AddLoan(loan, otherStart));
        Assert.Throws<ArgumentException>(() => _store.AddLoan(loan, start with { Principal = start.Principal with { Amount = Dollars(1) } }));
        Assert.Empty(_store.LoadLoans());
    }

    [Fact]
    public void Deleting_a_loan_removes_its_rows()
    {
        var (loan, start) = NewLoan();
        _store.AddLoan(loan, start);

        _store.DeleteLoan(loan.Id);

        Assert.Empty(_store.LoadLoans());
        Assert.Equal(0L, _database.Scalar("SELECT COUNT(*) FROM loan_segments;"));
        Assert.Equal(0L, _database.Scalar("SELECT COUNT(*) FROM loan_principals;"));
        Assert.Equal("LoanDeleted", Log(_database)[^1].Kind);
    }

    [Fact]
    public void A_store_with_only_a_loan_is_not_empty()
    {
        Assert.True(_store.IsEmpty);
        var (loan, start) = NewLoan();

        _store.AddLoan(loan, start);

        Assert.False(_store.IsEmpty);
    }
}
