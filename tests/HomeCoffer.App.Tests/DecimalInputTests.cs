using HomeCoffer.App.ViewModels;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Tracking;
using static HomeCoffer.App.Tests.InputNumberTests;

namespace HomeCoffer.App.Tests;

/// <summary>Under Turkish settings a dot typed as a decimal point is refused in every dialog, never read 100 times bigger.</summary>
public sealed class DecimalInputTests : EditorFixture
{
    [Fact]
    public void The_item_editor_refuses_a_dot_decimal_and_accepts_a_comma() => WithCulture("tr-TR", () =>
    {
        var editor = NewEditor(ItemKind.Expense);
        editor.Name = "Gym";

        editor.AmountText = "4.25";
        Assert.Contains(",", editor.AmountError, StringComparison.Ordinal);
        Assert.False(editor.CanSave);

        editor.AmountText = "4,25";
        Assert.Null(editor.AmountError);
        editor.AmountText = "12.000";
        Assert.Null(editor.AmountError);
    });

    [Fact]
    public void The_cell_dialog_refuses_a_dot_decimal() => WithCulture("tr-TR", () =>
    {
        Screen.OpenDetails(Rent.Id, new BudgetMonth(2026, 6));
        var details = Assert.IsType<CellDetailsViewModel>(Screen.Details);

        details.AmountInput = "1500.50";
        details.AddEntryCommand.Execute(null);

        Assert.Contains(",", details.Error, StringComparison.Ordinal);
        Assert.Null(Store.RecordOf(Rent.Id, new BudgetMonth(2026, 6)));

        details.AmountInput = "1.500,50";
        details.AddEntryCommand.Execute(null);
        Assert.Equal(new Money(1500.50m, Try), Store.RecordOf(Rent.Id, new BudgetMonth(2026, 6))!.Actual);
    });

    [Fact]
    public void The_card_dialog_refuses_a_dot_interest_rate() => WithCulture("tr-TR", () =>
    {
        var debts = new DebtsViewModel(Store, Time);
        debts.AddCardCommand.Execute(null);
        var editor = debts.Editor!;
        editor.Name = "Everyday card";
        editor.DueDayText = "15";
        editor.EstimateText = "12.000";
        editor.StatementText = "14.500";

        editor.InterestText = "4.25";
        Assert.Contains(",", editor.InterestError, StringComparison.Ordinal);
        Assert.False(editor.CanSave);

        editor.InterestText = "4,25";
        Assert.Null(editor.InterestError);
        Assert.True(editor.CanSave);
    });
}
