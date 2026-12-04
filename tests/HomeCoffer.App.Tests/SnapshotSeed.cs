using HomeCoffer.Data;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Snapshots;

namespace HomeCoffer.App.Tests;

/// <summary>Cash and bank accounts and snapshots for the App tests; rates are 1 USD = 40 TRY and 1 g gold = 3,000 TRY.</summary>
internal static class SnapshotSeed
{
    public static readonly Currency Lira = Currency.Parse("TRY");

    public static RateTable Rates() => RateTable.FromShown(ValuationUnit.Of(Lira), new Dictionary<ValuationUnit, decimal>
    {
        [ValuationUnit.Usd] = 40m, [ValuationUnit.GoldGram] = 3000m,
    });

    public static Asset AddWallet(BudgetStore store, string name = "Wallet")
    {
        var wallet = new Asset(AssetId.New(), name, AssetKind.Cash, Lira, Lira);
        store.AddAsset(wallet);
        return wallet;
    }

    public static Asset AddBank(BudgetStore store, string name = "Bank account")
    {
        var bank = new Asset(AssetId.New(), name, AssetKind.BankAccount, Lira, Lira);
        store.AddAsset(bank);
        return bank;
    }

    public static Snapshot Count(BudgetStore store, DateOnly date, params SnapshotAccountLine[] accounts)
    {
        var snapshot = new Snapshot(SnapshotId.New(), date, Rates(), accounts, []);
        store.AddSnapshot(snapshot);
        return snapshot;
    }
}
