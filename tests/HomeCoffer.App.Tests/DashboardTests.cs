using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.App.ViewModels;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Snapshots;
using static HomeCoffer.App.Tests.SnapshotSeed;

namespace HomeCoffer.App.Tests;

/// <summary>Units TRY and USD; the fixture's wallet is counted at 1 USD = 40 TRY; today is 10 June 2026, the year starts in January.</summary>
public sealed class DashboardTests : EditorFixture
{
    private static readonly ValuationUnit LiraUnit = ValuationUnit.Of(Lira);
    private readonly StubRates _rates = new();

    public DashboardTests() => Store.SaveUnitSettings(Lira, [LiraUnit, ValuationUnit.Usd]);

    private static DateOnly D(int y, int m, int d) => new(y, m, d);

    private static string Amount(decimal amount, Currency currency) => SnapshotText.Amount(amount, ValuationUnit.Of(currency));

    private DashboardViewModel Open(Action? firstSnapshot = null) => new(Store, Time, _rates, firstSnapshot ?? (() => { }));

    [Fact]
    public void Without_snapshots_it_invites_the_first_one_and_fetches_nothing()
    {
        var invited = false;
        var dashboard = Open(() => invited = true);

        Assert.True(dashboard.HasNoSnapshots);
        Assert.Empty(dashboard.Cards);
        Assert.Empty(_rates.Asked);
        dashboard.FirstSnapshotCommand.Execute(null);
        Assert.True(invited);
    }

    [Fact]
    public void Goals_are_added_shown_with_progress_changed_and_deleted()
    {
        var wallet = AddWallet(Store);
        Count(Store, D(2026, 1, 1), new SnapshotAccountLine(wallet.Id, 8000));
        Count(Store, D(2026, 6, 1), new SnapshotAccountLine(wallet.Id, 16000)); // 400 USD
        var dashboard = Open();
        Assert.True(dashboard.HasNoGoals);

        dashboard.AddGoalCommand.Execute(null);
        var form = dashboard.GoalEditor!;
        form.SelectedUnit = form.Units.First(u => u.Unit == ValuationUnit.Usd);
        form.TargetText = "1000";
        form.Date = new DateTime(2030, 12, 31);
        form.SaveCommand.Execute(null);

        Assert.Null(dashboard.GoalEditor);
        var card = Assert.Single(dashboard.Goals);
        Assert.Equal(40, card.Bar);
        Assert.Equal(GoalForecastText(card), card.ForecastText);

        card.EditCommand.Execute(null);
        dashboard.GoalEditor!.TargetText = "-5";
        dashboard.GoalEditor.SaveCommand.Execute(null);
        Assert.NotNull(dashboard.GoalEditor.Error);

        dashboard.GoalEditor.DeleteCommand.Execute(null);
        Assert.Empty(dashboard.Goals);
        Assert.Empty(Store.LoadGoals());
    }

    [Fact]
    public void A_goal_in_the_shown_unit_becomes_a_target_line_on_the_chart()
    {
        var wallet = AddWallet(Store);
        Count(Store, D(2026, 1, 1), new SnapshotAccountLine(wallet.Id, 8000));
        Count(Store, D(2026, 6, 1), new SnapshotAccountLine(wallet.Id, 16000));
        Store.AddGoal(new HomeCoffer.Domain.Goals.Goal(HomeCoffer.Domain.Goals.GoalId.New(), HomeCoffer.Domain.Goals.GoalMetric.NetWorth, 1000m,
            ValuationUnit.Usd, D(2030, 1, 1)));

        var dashboard = Open();
        Assert.Empty(dashboard.Chart.GoalLines); // the chart opens in the main unit (TRY)

        dashboard.Chart.SelectedUnit = dashboard.Chart.Units.First(u => u.Unit == ValuationUnit.Usd);
        Assert.Equal([1000m], dashboard.Chart.GoalLines.Select(l => l.Target));
    }

    private static string GoalForecastText(GoalCardViewModel card) => card.ForecastText;

    [Fact]
    public void Monthly_changes_list_each_snapshot_of_a_month_with_several()
    {
        var wallet = AddWallet(Store);
        Count(Store, D(2026, 3, 31), new SnapshotAccountLine(wallet.Id, 8000));
        Count(Store, D(2026, 4, 1), new SnapshotAccountLine(wallet.Id, 16000));
        Count(Store, D(2026, 5, 1), new SnapshotAccountLine(wallet.Id, 12000));
        Count(Store, D(2026, 5, 20), new SnapshotAccountLine(wallet.Id, 13000));

        var dashboard = Open();
        var rows = dashboard.MonthlyChanges;

        Assert.Equal([false, true, true, false], rows.Select(r => r.IsStep));
        Assert.Equal(
            ["▼ " + Amount(3000, Lira), "▼ " + Amount(4000, Lira), "▲ " + Amount(1000, Lira), "▲ " + Amount(8000, Lira)],
            rows.Select(r => r.Gross.Text));
        Assert.IsType<MonthlyChangeCardViewModel>(dashboard.TopCards[^1]);
        Assert.Equal(dashboard.Cards.Count + 1, dashboard.TopCards.Count);
    }

    [Fact]
    public void Monthly_changes_can_be_counted_in_another_unit()
    {
        var wallet = AddWallet(Store);
        Count(Store, D(2026, 4, 1), new SnapshotAccountLine(wallet.Id, 16000));
        Count(Store, D(2026, 5, 1), new SnapshotAccountLine(wallet.Id, 12000));

        var dashboard = Open();
        Assert.Equal(Lira, dashboard.SelectedMonthlyUnit?.Unit.AsCurrency);
        var inMain = dashboard.MonthlyChanges.Select(r => r.Gross.Text).ToArray();

        dashboard.SelectedMonthlyUnit = dashboard.MonthlyUnits.First(c => c.Unit == ValuationUnit.Usd);
        var picked = dashboard.MonthlyChanges.Select(r => r.Gross.Text).ToArray();
        Assert.NotEqual(inMain, picked);

        dashboard.Refresh();
        Assert.Equal(ValuationUnit.Usd, dashboard.SelectedMonthlyUnit?.Unit);
        Assert.Equal(picked, dashboard.MonthlyChanges.Select(r => r.Gross.Text));
    }

    [Fact]
    public void Monthly_changes_show_six_months_until_asked_for_more()
    {
        var wallet = AddWallet(Store);
        for (var month = 1; month <= 9; month++)
        {
            Count(Store, D(2025, month, 10), new SnapshotAccountLine(wallet.Id, month * 100));
        }

        var dashboard = Open();
        Assert.Equal(6, dashboard.MonthlyChanges.Count);
        Assert.True(dashboard.HasMoreMonths);

        dashboard.ShowMoreMonthsCommand.Execute(null);

        Assert.Equal(8, dashboard.MonthlyChanges.Count);
        Assert.False(dashboard.HasMoreMonths);
    }

    [Fact]
    public void A_card_per_unit_shows_the_newest_snapshot_and_its_changes()
    {
        var wallet = AddWallet(Store);
        Count(Store, D(2025, 12, 20), new SnapshotAccountLine(wallet.Id, 8000));
        Count(Store, D(2026, 5, 1), new SnapshotAccountLine(wallet.Id, 16000));
        Count(Store, D(2026, 6, 1), new SnapshotAccountLine(wallet.Id, 12000));

        var dashboard = Open();

        Assert.False(dashboard.HasNoSnapshots);
        Assert.Equal(DisplayText.Format(Strings.Dashboard_LastSnapshot, DisplayText.LongDate(D(2026, 6, 1))), dashboard.LastSnapshotText);
        Assert.Equal(["TRY", "USD"], dashboard.Cards.Select(c => c.Title));
        var lira = dashboard.Cards[0];
        Assert.Equal(Amount(12000, Lira), lira.GrossText);
        Assert.Equal(Amount(12000, Lira), lira.NetText);
        Assert.Equal(Amount(12000, Lira), lira.LiquidGrossText);
        Assert.Equal(Amount(12000, Lira), lira.LiquidNetText);
        Assert.Null(lira.TodayText);
        Assert.Equal(DisplayText.Format(Strings.Dashboard_SincePrevious, DisplayText.Format(Strings.Dashboard_ChangePercent, "▼ " + Amount(4000, Lira), "25")),
            lira.SincePreviousText);
        Assert.True(lira.SincePreviousIsDown);
        Assert.Equal(DisplayText.Format(Strings.Dashboard_SinceYearStart, DisplayText.Format(Strings.Dashboard_ChangePercent, "▲ " + Amount(4000, Lira), "50")),
            lira.SinceYearStartText);
        Assert.False(lira.SinceYearStartIsDown);
        Assert.Equal(Amount(300, Currency.Parse("USD")), dashboard.Cards[1].NetText);
    }

    [Fact]
    public async Task Todays_rates_add_the_net_at_todays_rates()
    {
        var wallet = AddWallet(Store);
        Count(Store, D(2026, 6, 1), new SnapshotAccountLine(wallet.Id, 12000));
        _rates.Answer = new() { [LiraUnit] = new(1m / 48m, D(2026, 6, 10)) };

        var dashboard = Open();
        await dashboard.RatesFetched;

        Assert.Equal([D(2026, 6, 10)], _rates.Asked);
        Assert.Equal(DisplayText.Format(Strings.Dashboard_NetToday, Amount(250, Currency.Parse("USD"))), dashboard.Cards[1].TodayText);
        Assert.Equal(DisplayText.Format(Strings.Dashboard_NetToday, Amount(12000, Lira)), dashboard.Cards[0].TodayText);
        Assert.Null(dashboard.Cards[0].SincePreviousText);

        dashboard.Refresh();
        Assert.Single(_rates.Asked); // once a day
    }

    [Fact]
    public void The_shell_opens_on_the_dashboard_and_its_invitation_opens_a_new_snapshot()
    {
        var shell = new ShellViewModel(Store, Time);

        shell.Dashboard.FirstSnapshotCommand.Execute(null);

        Assert.Same(shell.Assets, shell.Current);
        Assert.IsType<SnapshotEditorViewModel>(shell.Assets.Dialog);
    }

    [Fact]
    public void Returning_to_the_dashboard_counts_a_new_snapshot()
    {
        var shell = new ShellViewModel(Store, Time);
        shell.ShowAssetsCommand.Execute(null);
        Count(Store, D(2026, 6, 1), new SnapshotAccountLine(AddWallet(Store).Id, 500));

        shell.ShowDashboardCommand.Execute(null);

        Assert.Same(shell.Dashboard, shell.Current);
        Assert.Equal(2, shell.Dashboard.Cards.Count);
    }

    private sealed class StubRates : IRateSource
    {
        public Dictionary<ValuationUnit, RateQuote> Answer { get; set; } = [];

        public List<DateOnly> Asked { get; } = [];

        public Task<IReadOnlyDictionary<ValuationUnit, RateQuote>> FetchAsync(DateOnly day, CancellationToken cancellationToken)
        {
            Asked.Add(day);
            return Task.FromResult<IReadOnlyDictionary<ValuationUnit, RateQuote>>(Answer);
        }
    }
}
