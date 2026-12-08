using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Debts;
using HomeCoffer.Domain.Snapshots;
using HomeCoffer.Domain.Tracking;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Overview;

/// <summary>
/// 12 June 2026: rent (17,000, due 5th) overdue, internet (450, due 20th) planned, market (6,000) 2,350 spent, electricity
/// (900, due 5th) overdue since May, a 9,000 card statement due 15 June, a loan instalment of 25,000 overdue since 10 June,
/// 5,000 of a 12,000 personal debt due 15 June, a 2,500 receivable and a 15 USD subscription due 20 June.
/// </summary>
internal static class OverviewFixture
{
    public static readonly DateOnly Today = D(2026, 6, 12);

    public static SnapshotSources Sources()
    {
        var june = M(2026, 6);
        var rent = Monthly("Rent", ItemKind.Expense, TL(17000), dueDay: 5, start: june);
        var internet = Monthly("Internet", ItemKind.Expense, TL(450), dueDay: 20, start: june);
        var market = Monthly("Market", ItemKind.Expense, TL(6000), start: june);
        var electricity = Monthly("Electricity", ItemKind.Expense, TL(900), dueDay: 5, start: M(2026, 5));
        var streaming = Monthly("Streaming", ItemKind.Expense, Dollars(15), dueDay: 20, start: june);
        var salary = Monthly("Salary", ItemKind.Income, TL(50000), dueDay: 1, start: june);
        var card = Cards.CardFixture.NewCard(start: june);
        var loan = Loans.LoanFixture.NewLoan();
        var debt = Debts.DebtFixture.NewDebt(monthly: 5000, day: 15, start: june);
        var receivable = Debts.DebtFixture.NewDebt(total: 2500, monthly: 500, day: 15, start: june, direction: DebtDirection.Receivable);
        return SnapshotSources.None with
        {
            Items = [rent, internet, market, electricity, streaming, salary],
            Records = [CellRecord.Realized(market, june, TL(2350), D(2026, 6, 3), Calendar)],
            Cards = [card],
            Statements = [new Statement(card.Id, june, TL(9000))],
            Loans = [Loans.LoanFixture.State(loan, segments: [Loans.LoanFixture.Segment(loan, D(2026, 6, 10))])],
            Debts = [DebtState.Of(debt, [], []), DebtState.Of(receivable, [], [])],
        };
    }
}
