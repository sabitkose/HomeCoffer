using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.App.ViewModels;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Scheduling;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.App.Tests;

/// <summary>
/// The Dashboard's summary boxes on 10 June 2026 with the fixture budget: items run from January without due days, rent
/// was paid only in January, so rent (February–May), electricity and Netflix (January–May) are overdue.
/// </summary>
public sealed class DashboardBoxesTests : EditorFixture
{
    private DashboardViewModel Open(Action? showPaymentTracking = null, Action? showDebts = null, Action? showAssets = null) =>
        new(Store, Time, rates: null, () => { }, showPaymentTracking, showDebts, showAssets);

    private static string Text(decimal amount, Currency currency) => DisplayText.AmountWithCurrency(new Money(amount, currency));

    private Item AddDue(string name, decimal amount, int dueDay)
    {
        var item = new Item(ItemId.New(), name, ItemKind.Expense, Try, new Money(amount, Try),
            Schedule.MonthBased(Frequency.Monthly, new BudgetMonth(2026, 6), dueDay, ScheduleEnd.Never));
        Store.AddItem(item);
        return item;
    }

    [Fact]
    public void This_month_shows_income_expense_and_difference_per_currency()
    {
        var dashboard = Open();

        Assert.Equal(DisplayText.Format(Strings.Dashboard_ThisMonth, DisplayText.MonthLong(new BudgetMonth(2026, 6))), dashboard.ThisMonthTitle);
        Assert.Equal(["TRY", "USD"], dashboard.ThisMonth.Select(r => r.Currency));
        var lira = dashboard.ThisMonth[0];
        Assert.Equal((Text(50000, Try), Text(15900, Try), Text(34100, Try), false, (string?)null),
            (lira.IncomeText, lira.ExpenseText, lira.DifferenceText, lira.IsNegative, lira.NowText));
        Assert.True(dashboard.ThisMonth[1].IsNegative);
    }

    [Fact]
    public void Overdue_counts_every_unpaid_payment_of_earlier_months_and_leaves_income_out()
    {
        var dashboard = Open();

        Assert.Equal(DisplayText.Format(Strings.Dashboard_OverdueCount, 14), dashboard.OverdueCountText);
        Assert.Equal(Text(64500, Try) + " · " + Text(75, Usd), dashboard.OverdueTotalText);
    }

    [Fact]
    public void Upcoming_lists_the_first_five_due_within_seven_days()
    {
        AddDue("Past", 100, 9); // overdue, not upcoming
        AddDue("Today", 110, 10);
        AddDue("Phone", 120, 11);
        AddDue("Internet", 130, 12);
        AddDue("Water", 140, 13);
        AddDue("Gas", 150, 14);
        AddDue("Gym", 160, 17);
        AddDue("Late", 170, 18); // beyond seven days

        var dashboard = Open();

        Assert.Equal(["Today", "Phone", "Internet", "Water", "Gas"], dashboard.Upcoming.Select(r => r.Name));
        Assert.Equal(DisplayText.Date(new DateOnly(2026, 6, 10)), dashboard.Upcoming[0].DueText);
        Assert.Equal(Text(110, Try), dashboard.Upcoming[0].AmountText);
        Assert.Equal(DisplayText.Format(Strings.Dashboard_MoreUpcoming, 1), dashboard.MoreUpcomingText);
        Assert.Equal(Text(810, Try), dashboard.UpcomingTotalText);
    }

    [Fact]
    public void Without_due_dates_nothing_is_upcoming()
    {
        var dashboard = Open();

        Assert.Empty(dashboard.Upcoming);
        Assert.Null(dashboard.MoreUpcomingText);
        Assert.Equal("", dashboard.UpcomingTotalText);
    }

    [Fact]
    public void The_debt_box_shows_the_debts_screen_summary()
    {
        var dashboard = Open();

        // Overdue 64,500 plus June's rent and electricity 15,900; Netflix 75 overdue plus June's 15.
        Assert.Equal([(Text(80400, Try), Text(15900, Try)), (Text(90, Usd), Text(15, Usd))],
            dashboard.Debts.Select(d => (d.TotalText, d.ThisMonthText)));
        var debts = new DebtsViewModel(Store, Time);
        Assert.True(debts.HasSummary);
        var lira = debts.Summary[0];
        Assert.Equal((Text(80400, Try), Text(15900, Try), Text(64500, Try), (string?)null),
            (lira.TotalText, lira.ThisMonthText, lira.OverdueEarlierText, lira.ReceivableText));
    }

    [Fact]
    public void The_boxes_open_their_screens()
    {
        var shell = new ShellViewModel(Store, Time);

        shell.Dashboard.ShowDebtsCommand.Execute(null);
        Assert.Same(shell.Debts, shell.Current);
        shell.ShowDashboardCommand.Execute(null);
        shell.Dashboard.ShowPaymentTrackingCommand.Execute(null);
        Assert.Same(shell.PaymentTracking, shell.Current);
    }

    private Asset AddHolding(string name, decimal cost, decimal worth)
    {
        var asset = new Asset(AssetId.New(), name, AssetKind.Metal, null, Try, new StartPosition(10, cost, new DateOnly(2026, 1, 1)));
        Store.AddAsset(asset);
        Store.AddAssetValue(new AssetValue(Guid.NewGuid(), asset.Id, new DateOnly(2026, 5, 1), new Money(worth, Try)));
        return asset;
    }

    [Fact]
    public void My_assets_adds_up_gains_and_names_the_best_and_worst_account()
    {
        AddHolding("Gold", 60000, 72000);
        AddHolding("Silver", 10000, 8500);
        AddHolding("Platinum", 5000, 5100);

        var row = Assert.Single(Open().Gains);

        Assert.Equal("+" + Text(10600, Try), row.TotalText);
        Assert.False(row.IsLoss);
        Assert.Equal(DisplayText.Format(Strings.Dashboard_GainBest, "Gold +" + Text(12000, Try)), row.BestText);
        Assert.Equal(DisplayText.Format(Strings.Dashboard_GainWorst, "Silver " + Text(-1500, Try)), row.WorstText);
    }

    [Fact]
    public void My_assets_is_empty_without_a_value_in_the_cost_currency_and_opens_the_assets_screen()
    {
        var opened = 0;
        var dashboard = Open(showAssets: () => opened++);

        Assert.Empty(dashboard.Gains);
        dashboard.ShowAssetsCommand.Execute(null);
        Assert.Equal(1, opened);
    }
}
