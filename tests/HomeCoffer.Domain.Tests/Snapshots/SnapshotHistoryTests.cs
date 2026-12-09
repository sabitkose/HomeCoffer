using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Snapshots;
using static HomeCoffer.Domain.Tests.Assets.AssetFixture;
using static HomeCoffer.Domain.Tests.Snapshots.SnapshotFixture;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Snapshots;

public sealed class SnapshotHistoryTests
{
    private readonly Asset _wallet = Wallet();
    private readonly Asset _bank = Bank();

    [Fact]
    public void Identical_versions_have_no_changes()
    {
        var snapshot = Snap(D(2026, 6, 1), new SnapshotAccountLine(_wallet.Id, 2000));

        Assert.Empty(SnapshotHistory.Diff(snapshot, snapshot with { }));
    }

    [Fact]
    public void A_date_and_a_figure_change_are_reported()
    {
        var before = Snap(D(2026, 6, 1), new SnapshotAccountLine(_wallet.Id, 2000));
        var after = before with { Date = D(2026, 6, 2), Accounts = [new SnapshotAccountLine(_wallet.Id, 2500)] };

        var changes = SnapshotHistory.Diff(before, after);

        Assert.Equal([SnapshotChangeKind.Date, SnapshotChangeKind.Account], changes.Select(c => c.Kind));
        Assert.Equal(2000, changes[1].OldAccount!.Amount);
        Assert.Equal(2500, changes[1].NewAccount!.Amount);
    }

    [Fact]
    public void An_added_and_a_removed_account_are_reported()
    {
        var before = Snap(D(2026, 6, 1), new SnapshotAccountLine(_wallet.Id, 2000));
        var after = before with { Accounts = [new SnapshotAccountLine(_bank.Id, 100)] };

        var changes = SnapshotHistory.Diff(before, after);

        Assert.Contains(changes, c => c.OldAccount?.Account == _wallet.Id && c.NewAccount is null);
        Assert.Contains(changes, c => c.NewAccount?.Account == _bank.Id && c.OldAccount is null);
    }
}
