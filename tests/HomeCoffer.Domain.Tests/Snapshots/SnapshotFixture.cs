using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Snapshots;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Snapshots;

/// <summary>Round rates (1 USD = 40 TRY, 1 g gold = 3,000 TRY) and snapshot building helpers.</summary>
internal static class SnapshotFixture
{
    public static readonly ValuationUnit Lira = ValuationUnit.Of(Try);
    public static readonly ValuationUnit GoldGram = ValuationUnit.GoldGram;

    public static RateTable Rates() => RateTable.FromShown(Lira, new Dictionary<ValuationUnit, decimal>
    {
        [ValuationUnit.Usd] = 40m, [GoldGram] = 3000m,
    });

    public static Asset Funds() => new(AssetId.New(), "Funds", AssetKind.Investment, null, Try);

    public static SnapshotDebtLine Debt(string name, decimal amount, DebtSource source = DebtSource.Loan, Guid? sourceId = null,
        bool corrected = false) =>
        new(Guid.NewGuid(), DebtSide.Debt, source, sourceId ?? Guid.NewGuid(), name, TL(amount), corrected);

    public static SnapshotDebtLine Receivable(string name, decimal amount) =>
        new(Guid.NewGuid(), DebtSide.Receivable, DebtSource.PersonalDebt, Guid.NewGuid(), name, TL(amount));

    public static Snapshot Snap(DateOnly date, params SnapshotAccountLine[] accounts) =>
        new(SnapshotId.New(), date, Rates(), accounts, []);
}
