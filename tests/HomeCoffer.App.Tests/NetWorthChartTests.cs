using HomeCoffer.App.ViewModels;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Family;
using HomeCoffer.Domain.Snapshots;
using static HomeCoffer.App.Tests.SnapshotSeed;

namespace HomeCoffer.App.Tests;

/// <summary>Units TRY and USD; today is 10 June 2026; the wallet is counted at 1 USD = 40 TRY.</summary>
public sealed class NetWorthChartTests : EditorFixture
{
    public NetWorthChartTests() => Store.SaveUnitSettings(Lira, [ValuationUnit.Of(Lira), ValuationUnit.Usd]);

    private static DateOnly D(int y, int m, int d) => new(y, m, d);

    private DashboardViewModel Open() => new(Store, Time, null, () => { });

    [Fact]
    public void Without_snapshots_the_box_is_hidden()
    {
        var chart = Open().Chart;

        Assert.False(chart.HasSnapshots);
        Assert.False(chart.HasChart);
    }

    [Fact]
    public void One_snapshot_is_not_enough_to_draw()
    {
        var wallet = AddWallet(Store);
        Count(Store, D(2026, 6, 1), new SnapshotAccountLine(wallet.Id, 4000m));

        var chart = Open().Chart;

        Assert.True(chart.HasSnapshots);
        Assert.False(chart.HasChart);
    }

    [Fact]
    public void It_starts_in_the_main_unit_over_one_year_and_follows_the_choices()
    {
        var wallet = AddWallet(Store);
        Count(Store, D(2024, 1, 1), new SnapshotAccountLine(wallet.Id, 2000m));
        Count(Store, D(2025, 12, 1), new SnapshotAccountLine(wallet.Id, 4000m));
        Count(Store, D(2026, 6, 1), new SnapshotAccountLine(wallet.Id, 8000m));
        var chart = Open().Chart;

        Assert.Equal(ValuationUnit.Of(Lira), chart.Unit);
        Assert.Equal([4000m, 8000m], chart.Points.Select(p => p.Net));
        Assert.Equal(2, chart.Rows.Count);

        chart.SelectedUnit = chart.Units.Single(u => u.Unit == ValuationUnit.Usd);
        Assert.Equal([100m, 200m], chart.Points.Select(p => p.Net));

        chart.SelectedRange = chart.Ranges.Single(r => r.Range == ChartRange.All);
        Assert.Equal(3, chart.Points.Count);
    }

    [Fact]
    public void The_summary_tells_the_change_and_the_unit_survives_a_refresh()
    {
        var wallet = AddWallet(Store);
        Count(Store, D(2026, 1, 1), new SnapshotAccountLine(wallet.Id, 4000m));
        Count(Store, D(2026, 6, 1), new SnapshotAccountLine(wallet.Id, 5000m));
        var dashboard = Open();
        dashboard.Chart.SelectedUnit = dashboard.Chart.Units.Single(u => u.Unit == ValuationUnit.Usd);

        dashboard.Refresh();

        Assert.Equal(ValuationUnit.Usd, dashboard.Chart.Unit);
        Assert.Contains("25%", dashboard.Chart.SummaryText);
        Assert.Contains("125", dashboard.Chart.SummaryText);
    }

    [Theory]
    [InlineData(ChartMode.Breakdown)]
    [InlineData(ChartMode.Compare)]
    public void The_chart_is_drawable_when_the_view_hears_of_new_marks(ChartMode mode)
    {
        var wallet = AddWallet(Store);
        Count(Store, D(2026, 1, 1), new SnapshotAccountLine(wallet.Id, 4000m));
        Count(Store, D(2026, 6, 1), new SnapshotAccountLine(wallet.Id, 5000m));
        var chart = Open().Chart;
        var drawable = false;
        chart.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(chart.Marks))
            {
                drawable = chart.HasChart;
            }
        };

        chart.SelectedMode = chart.Modes.Single(m => m.Mode == mode);

        Assert.True(drawable);
    }

    [Fact]
    public void A_tenfold_rise_suggests_the_log_scale_until_it_is_chosen()
    {
        var wallet = AddWallet(Store);
        Count(Store, D(2025, 12, 1), new SnapshotAccountLine(wallet.Id, 100m));
        Count(Store, D(2026, 6, 1), new SnapshotAccountLine(wallet.Id, 5000m));
        var chart = Open().Chart;

        Assert.True(chart.SuggestLog);
        chart.IsLog = true;
        Assert.False(chart.SuggestLog);
    }

    [Fact]
    public void Breakdown_tables_the_subtotals_and_comparison_the_percent_of_every_unit()
    {
        var wallet = AddWallet(Store);
        Count(Store, D(2026, 1, 1), new SnapshotAccountLine(wallet.Id, 4000m));
        Count(Store, D(2026, 6, 1), new SnapshotAccountLine(wallet.Id, 5000m));
        var chart = Open().Chart;

        chart.SelectedMode = chart.Modes.Single(m => m.Mode == ChartMode.Breakdown);
        Assert.Equal(4, chart.TableHeaders.Count);
        Assert.Equal(2, chart.Rows.Count);
        Assert.False(chart.CanScale);

        chart.SelectedMode = chart.Modes.Single(m => m.Mode == ChartMode.Compare);
        Assert.False(chart.PicksUnit);
        Assert.Equal(2, chart.Lines.Count);
        Assert.Equal(["+25%", "+25%"], chart.Rows[1].Cells);
        Assert.Contains("+25%", chart.SummaryText);
        Assert.Contains("+25%", chart.HoverAt(1));
    }

    [Fact]
    public void An_owner_filter_draws_gross_only_and_hides_debt_and_net()
    {
        var mum = new FamilyMember(FamilyMemberId.New(), "Mum");
        Store.SaveFamilyMembers([mum]);
        var wallet = new Asset(AssetId.New(), "Mum's wallet", AssetKind.Cash, Lira, Lira) { Owner = mum.Id };
        Store.AddAsset(wallet);
        var shared = AddBank(Store);
        Count(Store, D(2026, 1, 1), new SnapshotAccountLine(wallet.Id, 1000m), new SnapshotAccountLine(shared.Id, 3000m));
        Count(Store, D(2026, 6, 1), new SnapshotAccountLine(wallet.Id, 2000m), new SnapshotAccountLine(shared.Id, 3000m));
        var chart = Open().Chart;
        Assert.True(chart.HasOwnerFilter);
        Assert.Equal([4000m, 5000m], chart.Points.Select(p => p.Gross));

        chart.OwnerFilter = chart.OwnerFilters.Single(o => o.Member == mum.Id);

        Assert.True(chart.IsFiltered);
        Assert.False(chart.CanDebt);
        Assert.Equal([1000m, 2000m], chart.Points.Select(p => p.Gross));
        Assert.Single(chart.TableHeaders);
        Assert.NotNull(chart.FilterBannerText);

        chart.ClearFilterCommand.Execute(null);
        Assert.False(chart.IsFiltered);
    }

    [Fact]
    public void Opening_a_mark_asks_for_that_snapshot()
    {
        var wallet = AddWallet(Store);
        Count(Store, D(2026, 1, 1), new SnapshotAccountLine(wallet.Id, 4000m));
        var newest = Count(Store, D(2026, 6, 1), new SnapshotAccountLine(wallet.Id, 5000m));
        SnapshotId? opened = null;
        var chart = new DashboardViewModel(Store, Time, null, () => { }, openSnapshot: id => opened = id).Chart;

        chart.Open(1);

        Assert.Equal(newest.Id, opened);
    }
}
