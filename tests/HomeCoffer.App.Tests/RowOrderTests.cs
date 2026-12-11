using HomeCoffer.App.ViewModels;

namespace HomeCoffer.App.Tests;

public sealed class RowOrderTests : EditorFixture
{
    private IReadOnlyList<LineRowViewModel> Lines => [.. Screen.Rows.OfType<LineRowViewModel>()];

    private RowOrder OrderOf(string label) => Lines.Single(l => l.Label == label).Order!;

    private IEnumerable<string> Expenses => Lines.Select(l => l.Label).Where(l => l != "Salary");

    [Fact]
    public void A_line_dropped_below_goes_after_the_target_and_above_goes_before_it()
    {
        Screen.Drop(OrderOf("Rent"), OrderOf("Netflix"));
        Assert.Equal(["Bills", "Electricity", "Netflix", "Rent"], Expenses);

        Screen.Drop(OrderOf("Rent"), OrderOf("Netflix"));
        Assert.Equal(["Bills", "Electricity", "Rent", "Netflix"], Expenses);
    }

    [Fact]
    public void A_line_does_not_leave_its_level()
    {
        Screen.Drop(OrderOf("Electricity"), OrderOf("Rent"));
        Screen.Drop(OrderOf("Rent"), OrderOf("Salary"));
        Screen.Drop(OrderOf("Rent"), OrderOf("Bills"));

        Assert.Equal(["Salary", "Bills", "Electricity", "Rent", "Netflix"], Lines.Select(l => l.Label));
    }

    [Fact]
    public void The_keyboard_moves_one_place_and_stops_at_the_ends()
    {
        Screen.MoveBy(OrderOf("Netflix"), -1);
        Screen.MoveBy(OrderOf("Netflix"), -1);

        Assert.Equal(["Bills", "Electricity", "Netflix", "Rent"], Expenses);
    }
}
