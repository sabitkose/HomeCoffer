using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Goals;
using HomeCoffer.Domain.Snapshots;
using static HomeCoffer.Domain.Tests.Assets.AssetFixture;
using static HomeCoffer.Domain.Tests.Snapshots.SnapshotFixture;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Goals;

public sealed class GoalProgressTests
{
    private static readonly Asset Account = Wallet();
    private static readonly Dictionary<AssetId, Asset> Assets = new() { [Account.Id] = Account };

    private static Snapshot Count(DateOnly date, decimal usd) => Snap(date, new SnapshotAccountLine(Account.Id, usd * 40));

    private static Goal Target(decimal usd) => new(GoalId.New(), GoalMetric.NetWorth, usd, ValuationUnit.Usd, D(2030, 12, 31));

    private static GoalProgress Of(Goal goal, params Snapshot[] snapshots) => GoalProgressCalculator.Of(goal, snapshots, Assets);

    [Fact]
    public void Without_snapshots_nothing_is_known()
    {
        var progress = Of(Target(1000));

        Assert.Equal(GoalForecast.Unknown, progress.Forecast);
        Assert.Null(progress.Percent);
    }

    [Fact]
    public void A_single_snapshot_gives_the_share_but_no_pace()
    {
        var progress = Of(Target(1000), Count(D(2026, 6, 1), 400));

        Assert.Equal(40m, progress.Percent);
        Assert.Equal(GoalForecast.Unknown, progress.Forecast);
    }

    [Fact]
    public void The_pace_of_the_last_year_gives_the_reach_date()
    {
        // +100 USD every 100 days: 600 left needs 600 more days after the newest snapshot.
        var progress = Of(Target(1000), Count(D(2026, 1, 1), 300), Count(D(2026, 4, 11), 400));

        Assert.Equal(GoalForecast.OnPace, progress.Forecast);
        Assert.Equal(D(2026, 4, 11).AddDays(600), progress.ReachDate);
    }

    [Fact]
    public void Snapshots_older_than_a_year_do_not_count_for_the_pace()
    {
        var progress = Of(Target(1000), Count(D(2020, 1, 1), 0), Count(D(2025, 7, 1), 500), Count(D(2026, 6, 1), 600));

        Assert.Equal(D(2026, 6, 1).AddDays(1340), progress.ReachDate);
    }

    [Fact]
    public void A_flat_or_falling_value_is_unreachable()
    {
        Assert.Equal(GoalForecast.Unreachable, Of(Target(1000), Count(D(2026, 1, 1), 500), Count(D(2026, 6, 1), 400)).Forecast);
        Assert.Equal(GoalForecast.Unreachable, Of(Target(1000), Count(D(2026, 1, 1), 500), Count(D(2026, 6, 1), 500)).Forecast);
    }

    [Fact]
    public void A_met_goal_is_reached_and_a_late_forecast_is_flagged()
    {
        Assert.Equal(GoalForecast.Reached, Of(Target(1000), Count(D(2026, 1, 1), 900), Count(D(2026, 6, 1), 1000)).Forecast);

        var late = Of(Target(1000), Count(D(2026, 1, 1), 100), Count(D(2026, 2, 1), 110));
        Assert.True(late.LateForTarget);
    }
}
