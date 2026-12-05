using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Snapshots;
using static HomeCoffer.Domain.Tests.Assets.AssetFixture;
using static HomeCoffer.Domain.Tests.Snapshots.SnapshotFixture;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Snapshots;

public sealed class SnapshotChecksTests
{
    private static readonly DateOnly Date = D(2026, 6, 1);
    private readonly Asset _wallet = Wallet();
    private readonly Asset _bank = Bank();
    private readonly Asset _car = Car(new StartPosition(1, 500000, D(2025, 1, 1)));
    private readonly Asset _gold = Gold(new StartPosition(20, 60000, D(2026, 6, 5)));

    private Dictionary<AssetId, AssetState> Accounts() =>
        new[] { _wallet, _bank, _car, _gold }.ToDictionary(a => a.Id, a => State(a));

    private SnapshotProblem? Problem(Snapshot snapshot, params DateOnly[] others) =>
        SnapshotChecks.Problem(snapshot, Assets.AssetFixture.Today, others, Accounts());

    [Fact]
    public void A_valid_snapshot_has_no_problem()
    {
        var snapshot = Snap(Date, new SnapshotAccountLine(_wallet.Id, 2000), new SnapshotAccountLine(_bank.Id, -500),
            new SnapshotAccountLine(_car.Id, 480000, Try));

        Assert.Null(Problem(snapshot, D(2026, 5, 1)));
    }

    [Fact]
    public void Dates_must_be_past_and_free()
    {
        Assert.Equal(SnapshotProblem.InFuture, Problem(Snap(Assets.AssetFixture.Today.AddDays(1))));
        Assert.Equal(SnapshotProblem.DateTaken, Problem(Snap(Date), Date));
    }

    [Fact]
    public void Every_account_must_be_known_once_and_counted_on_the_date()
    {
        Assert.Equal(SnapshotProblem.UnknownAccount, Problem(Snap(Date, new SnapshotAccountLine(AssetId.New(), 1))));
        Assert.Equal(SnapshotProblem.DuplicateAccount,
            Problem(Snap(Date, new SnapshotAccountLine(_wallet.Id, 1), new SnapshotAccountLine(_wallet.Id, 2))));
        Assert.Equal(SnapshotProblem.NotEligible, Problem(Snap(Date, new SnapshotAccountLine(_gold.Id, 20))));
    }

    [Fact]
    public void Figures_are_not_negative_except_a_bank_balance_and_valued_kinds_name_a_currency()
    {
        Assert.Equal(SnapshotProblem.Negative, Problem(Snap(Date, new SnapshotAccountLine(_wallet.Id, -1))));
        Assert.Equal(SnapshotProblem.CurrencyMismatch, Problem(Snap(Date, new SnapshotAccountLine(_car.Id, 1))));
        Assert.Equal(SnapshotProblem.CurrencyMismatch, Problem(Snap(Date, new SnapshotAccountLine(_wallet.Id, 1, Try))));
    }

    [Fact]
    public void Every_figure_unit_needs_a_rate()
    {
        var snapshot = Snap(Date, new SnapshotAccountLine(_car.Id, 9000, Currency("EUR")));

        Assert.Equal(SnapshotProblem.RateMissing, Problem(snapshot));
        Assert.Equal(SnapshotProblem.RateMissing, Problem(Snap(Date) with { Lines = [Debt("Loan", 1)], Rates = RateTable.Empty }));
    }

    private static global::HomeCoffer.Domain.Monetary.Currency Currency(string code) =>
        global::HomeCoffer.Domain.Monetary.Currency.Parse(code);
}
