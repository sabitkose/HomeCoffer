using HomeCoffer.Domain.Loans;
using static HomeCoffer.Domain.Tests.Loans.LoanFixture;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Loans;

public sealed class LoanDraftTests
{
    private static LoanDraft Valid() => LoanDraft.New(Try) with
    {
        Name = " Home loan ", Principal = 280000, Amount = 25000, Count = 12, Frequency = LoanFrequency.Monthly, NextDate = D(2026, 7, 10),
    };

    [Fact]
    public void A_valid_draft_makes_a_loan_and_its_start()
    {
        var id = LoanId.New();
        var draft = Valid() with { InterestRate = 3.5m, OriginalAmount = 300000, TotalInstalments = 120, Note = " " };

        Assert.Empty(draft.Validate(Calendar));
        var loan = draft.ToLoan(id);
        var start = draft.ToStart(id, D(2026, 6, 10));

        Assert.Equal("Home loan", loan.Name);
        Assert.Equal(TL(300000), loan.OriginalAmount);
        Assert.Null(loan.Note);
        Assert.Equal((D(2026, 7, 10), 10, TL(25000), 12, SegmentSource.Initial),
            (start.Segment.Start, start.Segment.PaymentDay, start.Segment.Amount, start.Segment.Count, start.Segment.Source));
        Assert.Equal((D(2026, 6, 10), TL(280000), PrincipalSource.Initial), (start.Principal.Date, start.Principal.Amount, start.Principal.Source));
    }

    [Fact]
    public void Required_and_positive_fields_are_reported()
    {
        var errors = (LoanDraft.New(Try) with { Amount = 0, Count = 0, InterestRate = -1, OriginalAmount = 0, TotalInstalments = 0 })
            .Validate(Calendar);

        Assert.Contains(new LoanDraftError(LoanField.Name, LoanProblem.Required), errors);
        Assert.Contains(new LoanDraftError(LoanField.Principal, LoanProblem.Required), errors);
        Assert.Contains(new LoanDraftError(LoanField.Amount, LoanProblem.MustBePositive), errors);
        Assert.Contains(new LoanDraftError(LoanField.Count, LoanProblem.MustBePositive), errors);
        Assert.Contains(new LoanDraftError(LoanField.Date, LoanProblem.Required), errors);
        Assert.Contains(new LoanDraftError(LoanField.InterestRate, LoanProblem.Negative), errors);
        Assert.Contains(new LoanDraftError(LoanField.OriginalAmount, LoanProblem.MustBePositive), errors);
        Assert.Contains(new LoanDraftError(LoanField.TotalInstalments, LoanProblem.MustBePositive), errors);
    }

    [Fact]
    public void A_new_loan_starts_with_an_instalment_today_or_later()
    {
        var draft = Valid() with { NextDate = D(2026, 6, 10), EarliestNextDate = D(2026, 6, 10) };

        Assert.Empty(draft.Validate(Calendar));
        Assert.Contains(new LoanDraftError(LoanField.Date, LoanProblem.InPast), (draft with { NextDate = D(2026, 5, 10) }).Validate(Calendar));
        Assert.Empty((draft with { NextDate = D(2026, 5, 10), EarliestNextDate = null }).Validate(Calendar));
    }

    [Fact]
    public void A_monthly_next_date_must_fall_on_the_payment_day()
    {
        Assert.Contains(new LoanDraftError(LoanField.Date, LoanProblem.NotOnPaymentDay),
            (Valid() with { PaymentDay = 15 }).Validate(Calendar));
        Assert.Contains(new LoanDraftError(LoanField.PaymentDay, LoanProblem.OutOfRange),
            (Valid() with { PaymentDay = 32 }).Validate(Calendar));
        var lastDay = Valid() with { NextDate = D(2026, 2, 28), PaymentDay = 31 };
        Assert.Empty(lastDay.Validate(Calendar));
        Assert.Equal(31, lastDay.ToStart(LoanId.New(), D(2026, 2, 1)).Segment.PaymentDay);
    }

    [Fact]
    public void Weekly_loans_ignore_the_payment_day()
    {
        var draft = Valid() with { Frequency = LoanFrequency.Weekly, PaymentDay = 99 };

        Assert.Empty(draft.Validate(Calendar));
        Assert.Null(draft.ToStart(LoanId.New(), D(2026, 6, 10)).Segment.PaymentDay);
    }

    [Fact]
    public void Without_the_start_only_the_loan_fields_are_checked()
    {
        Assert.Empty((LoanDraft.New(Try) with { Name = "Home loan", IncludesStart = false }).Validate(Calendar));
    }

    [Fact]
    public void A_draft_from_a_state_round_trips_and_detects_start_changes()
    {
        var loan = NewLoan() with { TotalInstalments = 120 };
        var state = State(loan);

        var draft = LoanDraft.FromState(state);

        Assert.Equal(("Home loan", 280000m, 25000m, 12, D(2026, 1, 10), 10), (draft.Name, draft.Principal, draft.Amount, draft.Count, draft.NextDate, draft.PaymentDay));
        Assert.False(draft.StartDiffersFrom(state));
        Assert.True((draft with { Amount = 24000 }).StartDiffersFrom(state));
        Assert.True((draft with { Principal = 1 }).StartDiffersFrom(state));
    }

    [Fact]
    public void A_principal_update_locks_the_start()
    {
        var loan = NewLoan();
        var state = State(loan, principals: [Principal(loan, D(2026, 1, 1), 280000), Principal(loan, D(2026, 2, 1), 260000, PrincipalSource.Manual)]);

        Assert.False(LoanDraft.FromState(state).IncludesStart);
        Assert.True(LoanDraft.FromState(State(loan)).IncludesStart);
    }
}
