using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Tracking;
using static HomeCoffer.Domain.Tests.Cards.CardFixture;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Cards;

public class CardRowsTests
{
    private static readonly BudgetYear Year2026 = new(2026, 1);

    [Fact]
    public void Each_card_gets_twelve_cells_and_an_annual_total()
    {
        var card = NewCard(start: M(2026, 11));

        var rows = CardRows.Build(Year2026, [card], [], [], D(2026, 11, 1), Calendar);

        var row = Assert.Single(rows);
        Assert.Equal(12, row.Cells.Count);
        Assert.Equal(CellStatus.Empty, row.Cells[9].Status);
        Assert.Equal(TL(24000), row.AnnualTotal);
    }

    [Fact]
    public void January_includes_what_december_of_the_previous_year_left_unpaid()
    {
        var card = NewCard(start: M(2025, 12));
        var december = Paid(card, M(2025, 12), TL(2000), TL(12000));

        var rows = CardRows.Build(Year2026, [card], [], [december], D(2026, 1, 1), Calendar);

        Assert.Equal(TL(10000), rows[0].Cells[0].CarryOver);
        Assert.Equal(TL(22000), rows[0].Cells[0].Planned);
    }

    [Fact]
    public void Statements_set_the_plan_of_their_month()
    {
        var card = NewCard();

        var rows = CardRows.Build(Year2026, [card], [new Statement(card.Id, M(2026, 3), TL(9000))], [], D(2026, 1, 1), Calendar);

        Assert.Equal(TL(9000), rows[0].Cells[2].Planned);
    }

    [Fact]
    public void A_card_with_nothing_in_the_year_is_hidden_unless_show_all()
    {
        var card = NewCard(start: M(2027, 2));

        Assert.Empty(CardRows.Build(Year2026, [card], [], [], D(2026, 1, 1), Calendar));
        Assert.Single(CardRows.Build(Year2026, [card], [], [], D(2026, 1, 1), Calendar, showAll: true));
    }

    [Fact]
    public void Item_records_are_ignored()
    {
        var card = NewCard();
        var rent = Monthly("Rent", ItemKind.Expense, TL(15000));
        var rentRecord = CellRecord.WithSubEntry(rent, M(2026, 1), new SubEntry(TL(15000), D(2026, 1, 5)), Calendar);

        var rows = CardRows.Build(Year2026, [card], [], [rentRecord], D(2026, 1, 1), Calendar);

        Assert.Equal(CellStatus.Planned, rows[0].Cells[0].Status);
    }
}
