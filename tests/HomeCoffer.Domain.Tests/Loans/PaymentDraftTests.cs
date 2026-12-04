using HomeCoffer.Domain.Loans;
using static HomeCoffer.Domain.Tests.Loans.LoanFixture;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Loans;

public sealed class PaymentDraftTests
{
    [Fact]
    public void A_prepayment_draft_suggests_the_current_count_and_amount()
    {
        var state = State(NewLoan());

        var draft = PrepaymentDraft.For(state, D(2026, 3, 15), Calendar);

        Assert.Equal((PrepaymentMode.ShortenTerm, 9, 25000m), (draft.Mode, draft.Count, draft.NewAmount)); // April–December
    }

    [Fact]
    public void Shortening_the_term_adds_a_segment_from_the_next_instalment()
    {
        var loan = NewLoan();
        var state = State(loan);
        var draft = PrepaymentDraft.For(state, D(2026, 3, 15), Calendar) with { Amount = 50000, Count = 7, Principal = 230000 };

        Assert.Empty(draft.Validate(state, D(2026, 6, 10), Calendar));
        var prepayment = draft.ToPrepayment(state, D(2026, 6, 10), Calendar);

        Assert.Equal((LoanPaymentKind.Prepayment, D(2026, 3, 15), TL(50000)), (prepayment.Payment.Kind, prepayment.Payment.Date, prepayment.Payment.Amount));
        Assert.Equal((PrincipalSource.Prepayment, TL(230000), prepayment.Payment.Id),
            (prepayment.Principal.Source, prepayment.Principal.Amount, prepayment.Principal.Payment!.Value));
        var segment = prepayment.Segment!;
        Assert.Equal((D(2026, 4, 10), 10, TL(25000), 7, SegmentSource.Prepayment, prepayment.Payment.Id),
            (segment.Start, segment.PaymentDay, segment.Amount, segment.Count, segment.Source, segment.Payment!.Value));
    }

    [Fact]
    public void A_prepayment_segment_starts_after_an_instalment_already_paid()
    {
        var loan = NewLoan();
        var state = State(loan, records: [Paid(loan, M(2026, 3), TL(25000))]); // the 10 March instalment was paid early
        var draft = PrepaymentDraft.For(state, D(2026, 3, 5), Calendar);

        Assert.Equal(9, draft.Count); // April–December
        var segment = (draft with { Amount = 50000, Principal = 205000 }).ToPrepayment(state, D(2026, 6, 10), Calendar).Segment!;

        Assert.Equal((D(2026, 4, 10), 9), (segment.Start, segment.Count));
    }

    [Fact]
    public void Lowering_the_instalment_keeps_the_count()
    {
        var state = State(NewLoan());
        var draft = PrepaymentDraft.For(state, D(2026, 3, 15), Calendar) with
        {
            Amount = 50000, Mode = PrepaymentMode.LowerInstalment, NewAmount = 20000, Principal = 230000,
        };

        var segment = draft.ToPrepayment(state, D(2026, 6, 10), Calendar).Segment!;

        Assert.Equal((TL(20000), 9), (segment.Amount, segment.Count));
    }

    [Fact]
    public void A_prepayment_at_or_above_the_principal_must_be_a_payoff()
    {
        var state = State(NewLoan());

        Assert.Contains(new LoanDraftError(LoanField.Amount, LoanProblem.PaysOff),
            (PrepaymentDraft.For(state, D(2026, 3, 15), Calendar) with { Amount = 280000, Principal = 0 }).Validate(state, D(2026, 6, 10), Calendar));
    }

    [Fact]
    public void A_prepayment_before_a_later_plan_change_is_refused()
    {
        var loan = NewLoan();
        var state = State(loan, [Segment(loan, D(2026, 1, 10)), Segment(loan, D(2026, 8, 10), amount: 20000, count: 5, source: SegmentSource.Change)]);

        var errors = (PrepaymentDraft.For(state, D(2026, 3, 15), Calendar) with { Amount = 1000, Principal = 200000 }).Validate(state, D(2026, 6, 10), Calendar);

        Assert.Contains(new LoanDraftError(LoanField.Date, LoanProblem.ChangeLater), errors);
    }

    [Fact]
    public void A_prepayment_is_dated_from_the_loan_start_to_today()
    {
        var state = State(NewLoan()); // the initial principal is dated 1 January 2026
        PrepaymentDraft On(DateOnly date) => PrepaymentDraft.For(state, date, Calendar) with { Amount = 1000, Principal = 279000 };

        Assert.Contains(new LoanDraftError(LoanField.Date, LoanProblem.InFuture), On(D(2026, 6, 11)).Validate(state, D(2026, 6, 10), Calendar));
        Assert.Contains(new LoanDraftError(LoanField.Date, LoanProblem.BeforeStart), On(D(2025, 12, 31)).Validate(state, D(2026, 6, 10), Calendar));
        Assert.Empty(On(D(2026, 1, 1)).Validate(state, D(2026, 6, 10), Calendar));
        Assert.Empty(On(D(2026, 6, 10)).Validate(state, D(2026, 6, 10), Calendar));
    }

    [Fact]
    public void Prepayment_fields_are_checked()
    {
        var state = State(NewLoan());
        var draft = PrepaymentDraft.For(state, D(2026, 3, 15), Calendar);

        var errors = (draft with { Amount = 0, Count = 0, Principal = -1 }).Validate(state, D(2026, 6, 10), Calendar);
        var lower = (draft with { Amount = 1, Principal = 1, Mode = PrepaymentMode.LowerInstalment, NewAmount = null }).Validate(state, D(2026, 6, 10), Calendar);

        Assert.Contains(new LoanDraftError(LoanField.Amount, LoanProblem.MustBePositive), errors);
        Assert.Contains(new LoanDraftError(LoanField.Count, LoanProblem.MustBePositive), errors);
        Assert.Contains(new LoanDraftError(LoanField.Principal, LoanProblem.Negative), errors);
        Assert.Contains(new LoanDraftError(LoanField.NewAmount, LoanProblem.Required), lower);
    }

    [Fact]
    public void Closed_loans_take_no_prepayment_or_plan_change()
    {
        var loan = NewLoan();
        var state = State(loan, payments: [new LoanPayment(Guid.NewGuid(), loan.Id, LoanPaymentKind.Payoff, D(2026, 2, 1), TL(280000))]);

        Assert.Contains(new LoanDraftError(LoanField.Loan, LoanProblem.Closed),
            (PrepaymentDraft.For(state, D(2026, 3, 1), Calendar) with { Amount = 1, Principal = 1 }).Validate(state, D(2026, 6, 10), Calendar));
        Assert.Contains(new LoanDraftError(LoanField.Loan, LoanProblem.Closed),
            new PlanChangeDraft { From = D(2026, 7, 10), Amount = 1 }.Validate(state, D(2026, 6, 10), Calendar));
    }

    [Fact]
    public void A_plan_change_starts_at_a_changeable_instalment_and_keeps_the_remaining_count()
    {
        var state = State(NewLoan());
        var draft = new PlanChangeDraft { From = D(2026, 8, 10), Amount = 20000 };

        Assert.Empty(draft.Validate(state, D(2026, 6, 10), Calendar));
        var segment = draft.ToSegment(state, Calendar);

        Assert.Equal((D(2026, 8, 10), 10, TL(20000), 5, SegmentSource.Change), (segment.Start, segment.PaymentDay, segment.Amount, segment.Count, segment.Source));
        Assert.Equal(3, (draft with { Count = 3 }).ToSegment(state, Calendar).Count);
    }

    [Fact]
    public void A_plan_change_from_a_past_instalment_is_refused()
    {
        var state = State(NewLoan());

        var errors = new PlanChangeDraft { From = D(2026, 5, 10), Amount = 20000, Count = 0 }.Validate(state, D(2026, 6, 10), Calendar);

        Assert.Contains(new LoanDraftError(LoanField.Date, LoanProblem.NotChangeable), errors);
        Assert.Contains(new LoanDraftError(LoanField.Count, LoanProblem.MustBePositive), errors);
    }
}
