using HomeCoffer.App.ViewModels;
using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;

namespace HomeCoffer.App.Tests;

/// <summary>The fixture's day is 10 June 2026. The card is due on the 15th, estimated at 12000 TRY.</summary>
public sealed class CardPaymentsTests : EditorFixture
{
    private readonly Card _card;

    public CardPaymentsTests()
    {
        _card = new Card(CardId.New(), "Everyday card", Try, 15, new Money(12000, Try), new BudgetMonth(2026, 5));
        Store.AddCard(_card, new Statement(_card.Id, new BudgetMonth(2026, 5), new Money(9000, Try)));
        Store.SetStatement(new Statement(_card.Id, new BudgetMonth(2026, 6), new Money(14500, Try), new Money(4350, Try)));
        Screen.Rebuild();
    }

    private LineRowViewModel CardRow => Screen.Rows.OfType<LineRowViewModel>().Single(r => r.Label == "Everyday card");

    [Fact]
    public void The_card_section_comes_after_expenses_with_its_card()
    {
        var sections = Screen.Rows.Select((row, index) => (row, index)).ToArray();
        var cardSection = sections.Single(x => x.row is NoteSectionRowViewModel).index;
        var cardLine = sections.Single(x => x.row is LineRowViewModel { Label: "Everyday card" }).index;

        Assert.True(cardSection > sections.Last(x => x.row is SectionRowViewModel).index);
        Assert.Equal(cardSection + 1, cardLine);
    }

    [Fact]
    public void Card_cells_show_the_statement_and_do_not_change_the_totals()
    {
        var before = Screen.Totals.Select(t => t.Cells[5].Text).ToArray();

        Assert.True(CardRow.Cells[5].IsPlanned);
        Assert.Contains("14", CardRow.Cells[5].Text, StringComparison.Ordinal);
        Screen.QuickRealizeCard(_card.Id, new BudgetMonth(2026, 6));
        Assert.True(CardRow.Cells[5].IsRealized);
        Assert.Equal(before, Screen.Totals.Select(t => t.Cells[5].Text));
    }

    [Fact]
    public void Without_cards_there_is_no_card_section()
    {
        Store.DeleteCard(_card.Id);
        Screen.Rebuild();

        Assert.DoesNotContain(Screen.Rows, r => r is NoteSectionRowViewModel);
    }

    [Fact]
    public void A_partial_payment_shows_carry_over_and_below_minimum_in_the_dialog()
    {
        Screen.OpenCardDetails(_card.Id, new BudgetMonth(2026, 6));
        var details = Assert.IsType<CardCellDetailsViewModel>(Screen.Details);

        details.AmountInput = "4000";
        details.AddEntryCommand.Execute(null);

        Assert.NotNull(details.DeviationText);
        Assert.NotNull(details.BelowMinimumText);
        Assert.True(CardRow.Cells[5].IsBelowMinimum);
        Assert.True(CardRow.Cells[6].IsPlanned);
        Screen.OpenCardDetails(_card.Id, new BudgetMonth(2026, 7));
        Assert.NotNull(Assert.IsType<CardCellDetailsViewModel>(Screen.Details).CarryOverText);
    }

    [Fact]
    public void Undo_in_the_card_dialog_brings_back_the_plan()
    {
        Screen.QuickRealizeCard(_card.Id, new BudgetMonth(2026, 6));
        Screen.OpenCardDetails(_card.Id, new BudgetMonth(2026, 6));
        var details = (CardCellDetailsViewModel)Screen.Details!;

        details.UndoCommand.Execute(null);

        Assert.True(CardRow.Cells[5].IsPlanned);
    }

    [Fact]
    public void The_card_row_header_and_the_dialog_link_open_the_debts_screen()
    {
        var opened = 0;
        var screen = new PaymentTrackingViewModel(Store, TimeProvider.System, () => opened++);
        screen.SelectedYear = new BudgetYear(2026, 1); // the card's year, whatever today is
        var row = screen.Rows.OfType<LineRowViewModel>().Single(r => r.Label == "Everyday card");

        row.EditCommand!.Execute(null);
        screen.OpenCardDetails(_card.Id, new BudgetMonth(2026, 6));
        ((CardCellDetailsViewModel)screen.Details!).OpenDebtsCommand.Execute(null);

        Assert.Equal(2, opened);
        Assert.Null(screen.Details);
    }
}
