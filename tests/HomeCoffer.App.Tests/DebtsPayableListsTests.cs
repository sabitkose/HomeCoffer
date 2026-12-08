using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.App.ViewModels;
using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Scheduling;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.App.Tests;

/// <summary>
/// The Debts screen's OVERDUE and THIS MONTH'S DEBTS lists on 10 June 2026 with the fixture budget: rent (February–May),
/// electricity and Netflix (January–May) are overdue; June's rent, electricity and Netflix have no due date.
/// </summary>
public sealed class DebtsPayableListsTests : EditorFixture
{
    private static string Text(decimal amount, Currency currency) => DisplayText.AmountWithCurrency(new Money(amount, currency));

    private static string Month(int month) => DisplayText.MonthLong(new BudgetMonth(2026, month));

    [Fact]
    public void Overdue_lists_unpaid_payments_of_earlier_months_oldest_first_with_their_month()
    {
        var debts = new DebtsViewModel(Store, Time);

        Assert.True(debts.HasOverdue);
        Assert.Equal(14, debts.Overdue.Count);
        Assert.Equal(["Electricity · " + Month(1), "Netflix · " + Month(1), "Electricity · " + Month(2), "Netflix · " + Month(2),
            "Rent · " + Month(2)], debts.Overdue.Take(5).Select(r => r.Name));
        var rent = debts.Overdue[4];
        Assert.Equal((Text(15000, Try), "", true, (string?)null), (rent.AmountText, rent.DueText, rent.IsOverdue, rent.PartOfText));
    }

    [Fact]
    public void This_month_lists_unpaid_payments_by_due_date_with_potential_and_linked_rows()
    {
        var internet = new Item(ItemId.New(), "Internet", ItemKind.Expense, Try, new Money(450, Try),
            Schedule.MonthBased(Frequency.Monthly, new BudgetMonth(2026, 6), 5, ScheduleEnd.Never));
        Store.AddItem(internet);
        var card = new Card(CardId.New(), "Everyday card", Try, 15, new Money(12000, Try), new BudgetMonth(2026, 6));
        Store.AddCard(card, new Statement(card.Id, new BudgetMonth(2026, 6), new Money(14500, Try)));
        Store.AddEntry(Electricity.Id, new BudgetMonth(2026, 6), new Money(300, Try), new DateOnly(2026, 6, 3));

        var debts = new DebtsViewModel(Store, Time);

        Assert.Equal(DisplayText.Format(Strings.Debts_ThisMonthSection, Month(6)), debts.ThisMonthTitle);
        Assert.False(debts.HasNothingThisMonth);
        Assert.Equal(["Internet", "Everyday card", DisplayText.Format(Strings.Debts_Remaining, "Electricity"), "Netflix", "Rent"],
            debts.ThisMonth.Select(r => r.Name));
        var (first, cardRow, electricity) = (debts.ThisMonth[0], debts.ThisMonth[1], debts.ThisMonth[2]);
        Assert.Equal((DisplayText.Format(Strings.Debts_Due, DisplayText.Date(new DateOnly(2026, 6, 5))), true), (first.DueText, first.IsOverdue));
        Assert.Equal((Text(14500, Try), false, Strings.Debts_PartOfCard), (cardRow.AmountText, cardRow.IsOverdue, cardRow.PartOfText));
        Assert.Equal((Text(600, Try), Strings.Debts_Potential), (electricity.AmountText, electricity.DueText));
    }
}
