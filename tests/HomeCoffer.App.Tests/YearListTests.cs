using HomeCoffer.Data;
using HomeCoffer.Domain.Periods;

namespace HomeCoffer.App.Tests;

public sealed class YearListScreenTests : EditorFixture
{
    [Fact]
    public void Only_the_year_with_data_is_listed_and_the_current_year_is_not_invented()
    {
        // The fixture holds data in 2026 only; 2025 and 2027 were never created.
        Assert.Equal([2026], Screen.Years.Select(y => y.StartYear));
        Assert.True(Screen.HasYears);
    }

    [Fact]
    public void Adding_a_year_lists_and_selects_it()
    {
        Screen.NewYear = 2028;
        Screen.AddYearCommand.Execute(null);

        Assert.Equal([2026, 2028], Screen.Years.Select(y => y.StartYear));
        Assert.Equal(2028, Screen.SelectedYear.StartYear);
        Assert.Equal([2028], Store.LoadYears());
    }

    [Fact]
    public void A_past_year_can_be_added_too()
    {
        Screen.NewYear = 2024;
        Screen.AddYearCommand.Execute(null);

        Assert.Equal([2024, 2026], Screen.Years.Select(y => y.StartYear));
    }

    [Fact]
    public void An_empty_created_year_can_be_removed()
    {
        Screen.NewYear = 2028;
        Screen.AddYearCommand.Execute(null);
        Assert.True(Screen.CanRemoveYear);

        Screen.RemoveYearCommand.Execute(null);

        Assert.Equal([2026], Screen.Years.Select(y => y.StartYear));
        Assert.Empty(Store.LoadYears());
        Assert.Equal(2026, Screen.SelectedYear.StartYear);
    }

    [Fact]
    public void A_year_with_records_cannot_be_removed()
    {
        Store.AddYear(2026);
        Screen.SelectedYear = new BudgetYear(2026, 1);

        Assert.False(Screen.CanRemoveYear);
        Screen.RemoveYearCommand.Execute(null);

        Assert.Equal([2026], Store.LoadYears());
    }

    [Fact]
    public void A_fresh_budget_has_no_year()
    {
        using var database = BudgetDatabase.OpenInMemory();
        var screen = new HomeCoffer.App.ViewModels.PaymentTrackingViewModel(new BudgetStore(database, TimeProvider.System), TimeProvider.System);

        Assert.False(screen.HasYears);
        Assert.Empty(screen.Years);
    }
}
