using HomeCoffer.Domain.Debts;
using static HomeCoffer.Domain.Tests.Debts.DebtFixture;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Debts;

public sealed class DebtDraftTests
{
    private static readonly DebtDraft Valid = DebtDraft.New(DebtDirection.Debt, Try) with { Counterparty = "  Brother ", Total = 20000 };

    private static IEnumerable<DebtDraftError> ErrorsOf(DebtDraft draft) => draft.Validate();

    [Fact]
    public void A_person_and_a_total_are_enough()
    {
        Assert.Empty(Valid.Validate());
        var debt = Valid.ToDebt(PersonalDebtId.New(), M(2026, 6));
        Assert.Equal("Brother", debt.Counterparty);
        Assert.Equal(TL(20000), debt.StartRemaining); // blank start remaining = the total
        Assert.Equal(M(2026, 6), debt.StartMonth);
    }

    [Fact]
    public void Missing_or_non_positive_values_are_refused()
    {
        var blank = DebtDraft.New(DebtDirection.Debt, Try);

        Assert.Contains(new DebtDraftError(DebtField.Counterparty, DebtProblem.Required), ErrorsOf(blank));
        Assert.Contains(new DebtDraftError(DebtField.Total, DebtProblem.Required), ErrorsOf(blank));
        Assert.Contains(new DebtDraftError(DebtField.Total, DebtProblem.MustBePositive), ErrorsOf(Valid with { Total = 0 }));
        Assert.Contains(new DebtDraftError(DebtField.StartRemaining, DebtProblem.MustBePositive), ErrorsOf(Valid with { StartRemaining = 0 }));
        Assert.Contains(new DebtDraftError(DebtField.StartRemaining, DebtProblem.AboveTotal), ErrorsOf(Valid with { StartRemaining = 20001 }));
        Assert.Contains(new DebtDraftError(DebtField.InterestRate, DebtProblem.Negative), ErrorsOf(Valid with { InterestRate = -1 }));
    }

    [Fact]
    public void A_monthly_amount_and_a_payment_day_come_together()
    {
        Assert.Contains(new DebtDraftError(DebtField.PaymentDay, DebtProblem.Required), ErrorsOf(Valid with { MonthlyAmount = 5000 }));
        Assert.Contains(new DebtDraftError(DebtField.MonthlyAmount, DebtProblem.Required), ErrorsOf(Valid with { PaymentDay = 15 }));
        Assert.Contains(new DebtDraftError(DebtField.PaymentDay, DebtProblem.OutOfRange), ErrorsOf(Valid with { MonthlyAmount = 5000, PaymentDay = 32 }));
        Assert.Contains(new DebtDraftError(DebtField.MonthlyAmount, DebtProblem.MustBePositive), ErrorsOf(Valid with { MonthlyAmount = 0, PaymentDay = 15 }));
        Assert.Empty(ErrorsOf(Valid with { MonthlyAmount = 5000, PaymentDay = 15 }));
    }

    [Fact]
    public void A_draft_with_errors_cannot_become_a_debt()
    {
        Assert.Throws<InvalidOperationException>(() => (Valid with { Total = null }).ToDebt(PersonalDebtId.New(), M(2026, 6)));
    }

    [Fact]
    public void A_draft_from_a_debt_round_trips_and_knows_when_the_plan_changes()
    {
        var debt = NewDebt(monthly: 5000, day: 15) with { InterestRate = 2m, Note = "For the car" };
        var draft = DebtDraft.FromDebt(debt);

        Assert.Equal(debt, draft.ToDebt(debt.Id, debt.StartMonth));
        Assert.False(draft.ChangesPlanOf(debt));
        Assert.True((draft with { MonthlyAmount = 4000 }).ChangesPlanOf(debt));
        Assert.True((draft with { PaymentDay = 20 }).ChangesPlanOf(debt));
    }

    [Fact]
    public void A_blank_note_is_no_note()
    {
        Assert.Null((Valid with { Note = "  " }).ToDebt(PersonalDebtId.New(), M(2026, 6)).Note);
    }
}
