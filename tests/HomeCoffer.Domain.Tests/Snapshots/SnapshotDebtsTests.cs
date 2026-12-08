using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Debts;
using HomeCoffer.Domain.Loans;
using HomeCoffer.Domain.Snapshots;
using HomeCoffer.Domain.Tracking;
using static HomeCoffer.Domain.Tests.Snapshots.SnapshotFixture;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Snapshots;

public sealed class SnapshotDebtsTests
{
    private static IReadOnlyList<SnapshotDebtLine> Compute(SnapshotSources sources, DateOnly date) =>
        SnapshotDebts.Compute(sources, date, Calendar);

    [Fact]
    public void A_loan_counts_its_latest_principal_up_to_the_date()
    {
        var loan = Loans.LoanFixture.NewLoan();
        var state = Loans.LoanFixture.State(loan, principals:
        [
            Loans.LoanFixture.Principal(loan, D(2026, 1, 1), 280000),
            Loans.LoanFixture.Principal(loan, D(2026, 5, 10), 250000, PrincipalSource.Manual),
        ]);
        var sources = SnapshotSources.None with { Loans = [state] };

        var line = Assert.Single(Compute(sources, D(2026, 6, 10)));
        Assert.Equal((DebtSide.Debt, DebtSource.Loan, loan.Id.Value, "Home loan", TL(250000), false),
            (line.Side, line.Source, line.SourceId, line.Name, line.Amount, line.Corrected));
        Assert.Equal(TL(280000), Assert.Single(Compute(sources, D(2026, 4, 1))).Amount);
        Assert.Empty(Compute(sources, D(2025, 12, 31)));
    }

    [Fact]
    public void A_paid_off_loan_is_left_out()
    {
        var loan = Loans.LoanFixture.NewLoan();
        var state = Loans.LoanFixture.State(loan,
            payments: [new LoanPayment(Guid.NewGuid(), loan.Id, LoanPaymentKind.Payoff, D(2026, 3, 1), TL(270000))]);

        Assert.Empty(Compute(SnapshotSources.None with { Loans = [state] }, D(2026, 6, 10)));
    }

    [Fact]
    public void A_card_counts_what_is_left_of_its_latest_statement()
    {
        var card = Cards.CardFixture.NewCard();
        var sources = SnapshotSources.None with
        {
            Cards = [card],
            Statements =
            [
                new Statement(card.Id, M(2026, 1), TL(11800)), new Statement(card.Id, M(2026, 5), TL(12000)),
                new Statement(card.Id, M(2026, 6), TL(9000)), new Statement(card.Id, M(2026, 7), TL(5000)),
            ],
            Records = [Cards.CardFixture.Paid(card, M(2026, 5), TL(12000), TL(12000))], // paid on 1 May
        };

        var june = Assert.Single(Compute(sources, D(2026, 6, 10)));
        Assert.Equal((DebtSource.Card, card.Id.Value, "Card", TL(9000)), (june.Source, june.SourceId, june.Name, june.Amount));
        Assert.Empty(Compute(sources, D(2026, 5, 20)));
        Assert.Equal(TL(11800), Assert.Single(Compute(sources, D(2026, 4, 30))).Amount);
    }

    [Fact]
    public void A_personal_debt_counts_increases_and_payments_up_to_the_date()
    {
        var debt = Debts.DebtFixture.NewDebt(total: 12000);
        var receivable = Debts.DebtFixture.NewDebt(total: 4000, start: M(2026, 7), direction: DebtDirection.Receivable);
        var lent = Debts.DebtFixture.NewDebt(total: 2500, direction: DebtDirection.Receivable);
        var state = DebtState.Of(debt, [new DebtIncrease(Guid.NewGuid(), debt.Id, D(2026, 3, 1), TL(3000))],
            [Debts.DebtFixture.Paid(debt, M(2026, 2), TL(5000)), Debts.DebtFixture.Paid(debt, M(2026, 6), TL(2000))]);
        var sources = SnapshotSources.None with { Debts = [state, DebtState.Of(receivable, [], []), DebtState.Of(lent, [], [])] };

        var lines = Compute(sources, D(2026, 6, 10));

        Assert.Equal(2, lines.Count);
        Assert.Equal((DebtSide.Debt, DebtSource.PersonalDebt, "Brother", TL(8000)), (lines[0].Side, lines[0].Source, lines[0].Name, lines[0].Amount));
        Assert.Equal((DebtSide.Receivable, TL(2500)), (lines[1].Side, lines[1].Amount));
        Assert.Equal(TL(7000), Compute(sources, D(2026, 2, 15))[0].Amount);
    }

    [Fact]
    public void Overdue_expenses_make_one_line_per_currency()
    {
        var electricity = Monthly("Electricity", ItemKind.Expense, TL(900), dueDay: 5);
        var streaming = Monthly("Streaming", ItemKind.Expense, Dollars(15), dueDay: 20);
        var salary = Monthly("Salary", ItemKind.Income, TL(50000), dueDay: 1);
        var records = Enumerable.Range(1, 4)
            .Select(m => CellRecord.Realized(electricity, M(2026, m), TL(900), D(2026, m, 5), Calendar))
            .Concat(Enumerable.Range(1, 5).Select(m => CellRecord.Realized(streaming, M(2026, m), Dollars(15), D(2026, m, 20), Calendar)))
            .Append(CellRecord.Realized(electricity, M(2026, 6), TL(900), D(2026, 6, 12), Calendar)) // paid after the snapshot
            .ToArray();
        var sources = SnapshotSources.None with { Items = [electricity, streaming, salary], Records = records };

        var line = Assert.Single(Compute(sources, D(2026, 6, 10)));

        Assert.Equal((DebtSide.Debt, DebtSource.Overdue, (Guid?)null, (string?)null, TL(1800)),
            (line.Side, line.Source, line.SourceId, line.Name, line.Amount)); // May and June electricity
        Assert.Equal(Dollars(15), Compute(sources, D(2026, 6, 21)).Single(l => l.Amount.Currency == Usd).Amount);
    }

    [Fact]
    public void An_overdue_expense_of_an_earlier_budget_year_still_counts()
    {
        var internet = Monthly("Internet", ItemKind.Expense, TL(450), dueDay: 10, start: M(2025, 11));
        var sources = SnapshotSources.None with
        {
            Items = [internet],
            Records = [CellRecord.Realized(internet, M(2025, 11), TL(450), D(2025, 11, 10), Calendar)],
        };

        Assert.Equal(TL(450), Assert.Single(Compute(sources, D(2026, 1, 8))).Amount); // December 2025
    }

    [Fact]
    public void Merging_keeps_corrected_lines_and_takes_the_rest_from_the_new_date()
    {
        var loanId = Guid.NewGuid();
        var cardId = Guid.NewGuid();
        var corrected = Debt("Home loan", 240000, DebtSource.Loan, loanId, corrected: true);
        var old = Debt("Card", 9000, DebtSource.Card, cardId);
        var newLoan = Debt("Home loan", 250000, DebtSource.Loan, loanId);
        var newCard = Debt("Card", 4000, DebtSource.Card, cardId);

        var merged = SnapshotDebts.Merge([corrected, old], [newLoan, newCard]);

        Assert.Equal([corrected, newCard], merged);
    }
}
