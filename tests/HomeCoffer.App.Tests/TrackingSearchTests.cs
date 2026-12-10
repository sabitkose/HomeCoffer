using Avalonia.Input;
using HomeCoffer.App.ViewModels;
using HomeCoffer.App.Views.Controls;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;

namespace HomeCoffer.App.Tests;

public sealed class TrackingSearchTests : EditorFixture
{
    private SearchViewModel Open(string query)
    {
        Screen.OpenSearchCommand.Execute(null);
        Screen.Search!.Query = query;
        return Screen.Search;
    }

    [Fact]
    public void A_name_finds_the_entries_of_all_years_newest_first()
    {
        Store.AddEntry(Rent.Id, new BudgetMonth(2019, 3), new Money(4000, Try), new DateOnly(2019, 3, 5));

        var results = Open("ren").Results;

        Assert.Equal(["Rent", "Rent"], results.Select(r => r.Name));
        Assert.Contains("2026", results[0].When, StringComparison.Ordinal);
        Assert.Contains("2019", results[1].When, StringComparison.Ordinal);
    }

    [Fact]
    public void A_number_finds_entries_of_that_amount()
    {
        Store.AddEntry(Electricity.Id, new BudgetMonth(2026, 2), new Money(870, Try), new DateOnly(2026, 2, 7));

        Assert.Equal("Electricity", Assert.Single(Open("870").Results).Name);
    }

    [Fact]
    public void Nothing_found_is_said_only_for_a_written_query()
    {
        var search = Open("");
        Assert.False(search.HasNoResults);

        search.Query = "boiler";
        Assert.True(search.HasNoResults);
    }

    [Fact]
    public void A_result_opens_its_cell_and_the_search_is_up_to_date_after_closing_it()
    {
        var search = Open("rent");

        search.Results[0].OpenCommand.Execute(null);
        Assert.IsType<CellDetailsViewModel>(Screen.Details);

        Store.UndoRealization(Rent.Id, new BudgetMonth(2026, 1));
        Screen.CloseCommand.Execute(null);

        Assert.Same(search, Screen.Search);
        Assert.Empty(search.Results);
        Assert.True(Screen.IsDialogOpen);
        Screen.CloseSearchCommand.Execute(null);
        Assert.False(Screen.IsDialogOpen);
    }

    [Theory]
    [InlineData(0, 0, Key.Right, 0, 2)] // skips an unreachable cell
    [InlineData(0, 0, Key.Down, 2, 0)] // skips a row without a reachable cell in that month
    [InlineData(2, 2, Key.Up, 0, 2)]
    [InlineData(2, 2, Key.Left, 2, 0)]
    public void Arrows_go_to_the_next_reachable_cell(int row, int column, Key key, int toRow, int toColumn) =>
        Assert.Equal((toRow, toColumn), GridNavigation.Move(Reachable, row, column, key));

    [Theory]
    [InlineData(0, 0, Key.Up)]
    [InlineData(0, 0, Key.Left)]
    [InlineData(2, 2, Key.Down)]
    [InlineData(2, 2, Key.Right)]
    public void Arrows_stop_at_the_edge(int row, int column, Key key) =>
        Assert.Null(GridNavigation.Move(Reachable, row, column, key));

    private static readonly bool[][] Reachable = [[true, false, true], [false, false, false], [true, false, true]];
}
