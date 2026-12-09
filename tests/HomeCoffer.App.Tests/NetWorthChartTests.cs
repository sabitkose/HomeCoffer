using HomeCoffer.App.ViewModels;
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
}
