using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.App.ViewModels;
using HomeCoffer.Domain.Debts;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;

namespace HomeCoffer.App.Tests;

/// <summary>
/// 10 June 2026. Brother: a debt of 12,000 TRY, 5,000 a month on the 15th from June. Friend: a receivable of 8,000 TRY
/// due 20 September 2026.
/// </summary>
public sealed class DebtMovementsTests : EditorFixture
{
    private static readonly BudgetMonth June = new(2026, 6);

    private readonly PersonalDebt _brother = new(PersonalDebtId.New(), DebtDirection.Debt, "Brother", Try, new Money(12000, Try),
        new Money(12000, Try), June) { MonthlyAmount = new Money(5000, Try), PaymentDay = 15 };

    private readonly PersonalDebt _friend = new(PersonalDebtId.New(), DebtDirection.Receivable, "Friend", Try, new Money(8000, Try),
        new Money(8000, Try), June) { DueDate = new DateOnly(2026, 9, 20) };

    public DebtMovementsTests()
    {
        Store.AddDebt(_brother);
        Store.AddDebt(_friend);
        Screen.Rebuild();
    }

    private LineRowViewModel Row(string label) => Screen.Rows.OfType<LineRowViewModel>().Single(r => r.Label == label);

    private static string TL(decimal amount) => DisplayText.AmountWithCurrency(new Money(amount, Try));

    [Fact]
    public void The_movements_section_comes_last_with_a_subgroup_per_direction()
    {
        var rows = Screen.Rows.ToList();
        var section = rows.FindIndex(r => r is NoteSectionRowViewModel note && note.Title == Strings.Section_Movements);

        Assert.True(section > rows.FindLastIndex(r => r is SectionRowViewModel));
        Assert.Equal(new SubheadingRowViewModel(Strings.Section_PersonalDebtPayments), rows[section + 1]);
        Assert.Same(Row("Brother"), rows[section + 2]);
        Assert.Equal(new SubheadingRowViewModel(Strings.Section_ReceivableCollections), rows[section + 3]);
        Assert.Same(Row("Friend"), rows[section + 4]);
        Assert.Equal(DisplayText.Format(Strings.Debt_RowSubtitle, TL(12000)), Row("Brother").Subtitle);
    }

    [Fact]
    public void Debt_cells_show_the_plan_and_never_change_the_totals()
    {
        var before = Screen.Totals.Select(t => t.Cells[5].Text).ToArray();

        Assert.True(Row("Brother").Cells[5].IsPlanned);
        Assert.Equal(DisplayText.Amount(new Money(5000, Try)), Row("Brother").Cells[5].Text);
        Assert.True(Row("Friend").Cells[8].IsPlanned);
        Screen.QuickRealizeDebt(_brother.Id, June);
        Assert.True(Row("Brother").Cells[5].IsRealized);
        Assert.Equal(before, Screen.Totals.Select(t => t.Cells[5].Text));
    }

    [Fact]
    public void A_record_with_nothing_in_the_year_hides_the_section()
    {
        Store.DeleteDebt(_brother.Id);
        Store.DeleteDebt(_friend.Id);
        Store.AddDebt(new PersonalDebt(PersonalDebtId.New(), DebtDirection.Debt, "Neighbour", Try, new Money(100, Try), new Money(100, Try), June));

        Screen.Rebuild();

        Assert.DoesNotContain(Screen.Rows, r => r is NoteSectionRowViewModel note && note.Title == Strings.Section_Movements);
    }

    [Fact]
    public void The_cell_dialog_refuses_more_than_what_is_left()
    {
        Screen.OpenDebtDetails(_brother.Id, June);
        var details = Assert.IsType<DebtCellDetailsViewModel>(Screen.Details);

        details.AmountInput = "12001";
        details.AddEntryCommand.Execute(null);

        Assert.Equal(DisplayText.Format(Strings.Debt_AboveLeft, TL(12000)), details.Error);
        Assert.Empty(details.Entries);
    }

    [Fact]
    public void A_partial_payment_lowers_what_is_left_and_warns()
    {
        Screen.OpenDebtDetails(_brother.Id, June);
        var details = Assert.IsType<DebtCellDetailsViewModel>(Screen.Details);

        details.AmountInput = "3000";
        details.AddEntryCommand.Execute(null);

        Assert.Null(details.Error);
        Assert.Single(details.Entries);
        Assert.Equal(TL(9000), details.LeftText);
        Assert.NotNull(details.DeviationText);
        Assert.True(details.CanUndo);
        Assert.True(Row("Brother").Cells[5].IsAdverse);
    }

    [Fact]
    public void The_cell_dialog_realizes_the_plan_and_undoes_it()
    {
        Screen.OpenDebtDetails(_friend.Id, new BudgetMonth(2026, 9));
        var details = Assert.IsType<DebtCellDetailsViewModel>(Screen.Details);
        Assert.Equal(Strings.Modal_ReceivableExcluded, details.ExcludedText);
        Assert.True(details.CanRealizeAsPlanned);

        details.RealizeAsPlannedCommand.Execute(null);
        Assert.Equal(TL(0), details.LeftText);
        details.UndoCommand.Execute(null);

        Assert.Equal(TL(8000), details.LeftText);
        Assert.True(Row("Friend").Cells[8].IsPlanned);
    }
}
