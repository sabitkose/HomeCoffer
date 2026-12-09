using HomeCoffer.Domain.Loans;
using static HomeCoffer.Data.Tests.StoreFixture;

namespace HomeCoffer.Data.Tests;

/// <summary>The store's clock says 10 June 2026 (9 to 11 June in local time), so every date used here is clear of it.</summary>
public sealed class LoanPaymentStorageTests : IDisposable
{
    private readonly BudgetDatabase _database = BudgetDatabase.OpenInMemory();
    private readonly BudgetStore _store;
    private readonly Loan _loan;
    private readonly LoanStart _start;

    public LoanPaymentStorageTests()
    {
        _store = NewStore(_database);
        (_loan, _start) = LoanStorageTests.NewLoan();
        _store.AddLoan(_loan, _start);
    }

    public void Dispose()
    {
        ReplayAssert.Matches(_database);
        _database.Dispose();
    }

    private LoanState State => _store.LoadLoanState(_loan.Id);

    private string[] Kinds => Log(_database).Select(r => r.Kind).ToArray();

    [Fact]
    public void Principal_updates_are_kept_and_only_manual_and_instalment_ones_can_be_deleted()
    {
        var manual = new PrincipalRecord(Guid.NewGuid(), _loan.Id, D(2026, 3, 1), TL(230000), PrincipalSource.Manual);

        _store.SetPrincipal(manual);
        Assert.Equal(TL(230000), State.LatestPrincipal.Amount);
        Assert.Throws<InvalidOperationException>(() => _store.DeletePrincipal(_start.Principal.Id));
        Assert.Throws<ArgumentException>(() => _store.SetPrincipal(manual with { Id = Guid.NewGuid(), Source = PrincipalSource.Prepayment }));
        _store.DeletePrincipal(manual.Id);

        Assert.Equal(TL(280000), State.LatestPrincipal.Amount);
        Assert.Equal(["LoanAdded", "LoanPrincipalSet", "LoanPrincipalDeleted"], Kinds);
    }

    [Fact]
    public void A_plan_change_starts_at_a_future_instalment_and_only_the_latest_can_be_deleted()
    {
        var change = new PlanSegment(Guid.NewGuid(), _loan.Id, LoanFrequency.Monthly, D(2026, 8, 10), 10, TL(20000), 5, SegmentSource.Change);
        var later = change with { Id = Guid.NewGuid(), Start = D(2026, 10, 10), Amount = TL(18000), Count = 3 };

        _store.ChangeInstalment(change);
        _store.ChangeInstalment(later);
        Assert.Throws<InvalidOperationException>(() => _store.DeletePlanChange(change.Id));
        Assert.Equal(LoanProblem.NotChangeable,
            Assert.Throws<LoanRefusedException>(() => _store.ChangeInstalment(change with { Id = Guid.NewGuid(), Start = D(2026, 3, 10) })).Problem);
        _store.DeletePlanChange(later.Id);

        Assert.Equal(change, State.Segments[^1]);
        Assert.Throws<InvalidOperationException>(() => _store.DeletePlanChange(_start.Segment.Id));
        Assert.Equal(["LoanAdded", "LoanPlanChanged", "LoanPlanChanged", "LoanPlanChangeDeleted"], Kinds);
    }

    [Fact]
    public void A_prepayment_stores_its_payment_principal_and_segment_and_undo_removes_them()
    {
        var prepayment = (PrepaymentDraft.For(State, D(2026, 3, 15), _store.Calendar) with { Amount = 50000, Count = 7, Principal = 230000 })
            .ToPrepayment(State, D(2026, 6, 10), _store.Calendar);

        _store.Prepay(prepayment);
        var after = State;
        _store.UndoLoanPayment(prepayment.Payment.Id);

        Assert.Equal(prepayment.Payment, Assert.Single(after.Payments));
        Assert.Equal(prepayment.Principal, after.LatestPrincipal);
        Assert.Equal(prepayment.Segment, after.Segments[^1]);
        Assert.Empty(State.Payments);
        Assert.Single(State.Segments);
        Assert.Single(State.Principals);
        Assert.Equal(["LoanAdded", "LoanPaymentAdded", "LoanPaymentUndone"], Kinds);
    }

    [Fact]
    public void A_prepayment_with_a_later_plan_segment_cannot_be_undone_until_that_segment_goes()
    {
        var prepayment = (PrepaymentDraft.For(State, D(2026, 3, 15), _store.Calendar) with { Amount = 50000, Count = 7, Principal = 230000 })
            .ToPrepayment(State, D(2026, 6, 10), _store.Calendar);
        _store.Prepay(prepayment);
        var change = new PlanSegment(Guid.NewGuid(), _loan.Id, LoanFrequency.Monthly, D(2026, 8, 10), 10, TL(20000), 3, SegmentSource.Change);
        _store.ChangeInstalment(change);

        var refusal = Assert.Throws<LoanRefusedException>(() => _store.UndoLoanPayment(prepayment.Payment.Id));
        Assert.Equal(LoanProblem.UndoLater, refusal.Problem);
        Assert.Single(State.Payments);
        _store.DeletePlanChange(change.Id);
        _store.UndoLoanPayment(prepayment.Payment.Id);

        Assert.Empty(State.Payments);
        Assert.Single(State.Segments);
        Assert.Equal(["LoanAdded", "LoanPaymentAdded", "LoanPlanChanged", "LoanPlanChangeDeleted", "LoanPaymentUndone"], Kinds);
    }

    [Fact]
    public void A_prepayment_that_pays_off_or_comes_before_a_later_change_is_refused()
    {
        var payment = new LoanPayment(Guid.NewGuid(), _loan.Id, LoanPaymentKind.Prepayment, D(2026, 3, 15), TL(280000));
        var principal = new PrincipalRecord(Guid.NewGuid(), _loan.Id, D(2026, 3, 15), TL(0), PrincipalSource.Prepayment) { Payment = payment.Id };
        _store.ChangeInstalment(new PlanSegment(Guid.NewGuid(), _loan.Id, LoanFrequency.Monthly, D(2026, 8, 10), 10, TL(20000), 5, SegmentSource.Change));
        var early = new PlanSegment(Guid.NewGuid(), _loan.Id, LoanFrequency.Monthly, D(2026, 4, 10), 10, TL(25000), 7, SegmentSource.Prepayment) { Payment = payment.Id };

        Assert.Equal(LoanProblem.PaysOff, Assert.Throws<LoanRefusedException>(() => _store.Prepay(new Prepayment(payment, principal, null))).Problem);
        Assert.Equal(LoanProblem.ChangeLater,
            Assert.Throws<LoanRefusedException>(() => _store.Prepay(new Prepayment(payment with { Amount = TL(1000) }, principal, early))).Problem);
        Assert.Empty(State.Payments);
    }

    [Fact]
    public void Principal_prepayment_and_payoff_dates_run_from_the_loan_start_to_today()
    {
        var future = D(2026, 6, 11);
        var early = D(2025, 12, 31);
        var payment = new LoanPayment(Guid.NewGuid(), _loan.Id, LoanPaymentKind.Prepayment, future, TL(1000));
        var principal = new PrincipalRecord(Guid.NewGuid(), _loan.Id, future, TL(279000), PrincipalSource.Prepayment) { Payment = payment.Id };

        LoanProblem Refused(Action write) => Assert.Throws<LoanRefusedException>(write).Problem;

        Assert.Equal(LoanProblem.InFuture,
            Refused(() => _store.SetPrincipal(new PrincipalRecord(Guid.NewGuid(), _loan.Id, future, TL(250000), PrincipalSource.Manual))));
        Assert.Equal(LoanProblem.BeforeStart,
            Refused(() => _store.SetPrincipal(new PrincipalRecord(Guid.NewGuid(), _loan.Id, early, TL(250000), PrincipalSource.Instalment))));
        Assert.Equal(LoanProblem.InFuture, Refused(() => _store.Prepay(new Prepayment(payment, principal, null))));
        Assert.Equal(LoanProblem.BeforeStart,
            Refused(() => _store.Prepay(new Prepayment(payment with { Date = early }, principal with { Date = early }, null))));
        Assert.Equal(LoanProblem.InFuture,
            Refused(() => _store.PayOff(new LoanPayment(Guid.NewGuid(), _loan.Id, LoanPaymentKind.Payoff, future, TL(280000)))));
        Assert.Equal(LoanProblem.BeforeStart,
            Refused(() => _store.PayOff(new LoanPayment(Guid.NewGuid(), _loan.Id, LoanPaymentKind.Payoff, early, TL(280000)))));
        Assert.Equal(["LoanAdded"], Kinds);
    }

    [Fact]
    public void Paying_off_closes_the_loan_and_undo_reopens_it()
    {
        var payoff = new LoanPayment(Guid.NewGuid(), _loan.Id, LoanPaymentKind.Payoff, D(2026, 3, 20), TL(230000));

        _store.PayOff(payoff);
        var closed = State;
        Assert.Equal(LoanProblem.Closed, Assert.Throws<LoanRefusedException>(() => _store.PayOff(payoff with { Id = Guid.NewGuid() })).Problem);
        _store.UndoLoanPayment(payoff.Id);

        Assert.True(LoanPlan.IsClosed(closed, LoanPlan.Instalments(closed, _store.Calendar)));
        Assert.True(closed.LatestPrincipal.Amount.IsZero);
        Assert.False(LoanPlan.IsClosed(State, LoanPlan.Instalments(State, _store.Calendar)));
        Assert.Equal(TL(280000), State.LatestPrincipal.Amount);
    }

    [Fact]
    public void Instalments_are_entries_on_the_loan_line_with_the_loan_plan_frozen()
    {
        _store.AddEntry(_loan.Id, M(2026, 1), TL(24000), D(2026, 1, 10));
        var record = _store.RecordOf(_loan.Id, M(2026, 1))!;
        var entryPayload = Log(_database)[^1].Payload;
        _store.UndoRealization(_loan.Id, M(2026, 1));

        Assert.Equal(TL(25000), record.PlannedAtRealization);
        Assert.Equal(TL(24000), record.Actual);
        Assert.Contains("\"loanId\"", entryPayload);
        Assert.Contains("\"loanId\"", Log(_database)[^1].Payload);
        Assert.Empty(State.Records);
    }

    [Fact]
    public void History_locks_the_start_and_blocks_deleting_the_loan()
    {
        _store.AddEntry(_loan.Id, M(2026, 1), TL(25000), D(2026, 1, 10));

        Assert.Throws<LoanRefusedException>(() => _store.UpdateLoan(_loan, _start));
        Assert.Throws<InvalidOperationException>(() => _store.DeleteLoan(_loan.Id));
        Assert.Single(State.Records);
    }
}
