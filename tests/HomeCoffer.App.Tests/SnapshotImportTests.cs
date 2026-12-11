using System.Text;
using HomeCoffer.App.Export;
using HomeCoffer.App.Import;
using HomeCoffer.App.ViewModels;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Family;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Snapshots;
using static HomeCoffer.App.Tests.SnapshotSeed;

namespace HomeCoffer.App.Tests;

public sealed class SnapshotImportTests : EditorFixture
{
    private static readonly ValuationUnit TryUnit = ValuationUnit.Of(Try);

    private static DateOnly D(int y, int m, int d) => new(y, m, d);

    /// <summary>USD 40 TRY and a gram of gold 3000 TRY on every date.</summary>
    private sealed class StubRates(bool offline = false) : IRateSource
    {
        public Task<IReadOnlyDictionary<ValuationUnit, RateQuote>> FetchAsync(DateOnly day, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<ValuationUnit, RateQuote>>(offline ? new Dictionary<ValuationUnit, RateQuote>()
                : new Dictionary<ValuationUnit, RateQuote>
                {
                    [TryUnit] = new(0.025m, day),
                    [ValuationUnit.GoldGram] = new(75m, day),
                });
    }

    private async Task<(AssetsViewModel Screen, SnapshotImportViewModel Dialog)> Open(string balances, string? rates = null, bool offline = false)
    {
        var screen = new AssetsViewModel(Store, Time, new StubRates(offline));
        screen.ImportSnapshotsCommand.Execute(null);
        var dialog = Assert.IsType<SnapshotImportViewModel>(screen.Dialog);
        dialog.SetBalances(new PickedFile("balances.csv", Encoding.UTF8.GetBytes(balances)));
        if (rates is not null)
        {
            dialog.SetRates(new PickedFile("rates.csv", Encoding.UTF8.GetBytes(rates)));
        }

        dialog.ContinueCommand.Execute(null);
        await dialog.RatesFetched;
        return (screen, dialog);
    }

    [Fact]
    public async Task Four_columns_are_enough_and_new_accounts_are_opened()
    {
        var (screen, dialog) = await Open("date,account,unit,amount\n2026-01-01,Checking,TRY,5000\n2026-01-01,Gold,XAU-g,50\n2026-02-01,Gold,XAU-g,50\n2026-02-01,Checking,TRY,-100\n");

        Assert.Empty(dialog.Errors);
        Assert.Equal(["Checking", "Gold"], dialog.Accounts.Select(a => a.Name));
        Assert.False(dialog.Accounts[0].HasCost);
        Assert.Equal(150000m, dialog.Accounts[1].Cost); // 50 g on the first date at 3000
        Assert.True(dialog.CanImport, dialog.Problem);
        dialog.ImportCommand.Execute(null);

        Assert.Null(screen.Dialog);
        var assets = Store.LoadAssetStates().Select(s => s.Asset).ToDictionary(a => a.Name);
        Assert.Equal(AssetKind.BankAccount, assets["Checking"].Kind);
        Assert.Equal(AssetKind.Metal, assets["Gold"].Kind);
        Assert.Equal(new StartPosition(50, 150000, D(2026, 1, 1)), assets["Gold"].Start);
        Assert.Equal([D(2026, 1, 1), D(2026, 2, 1)], Store.LoadSnapshots().Select(s => s.Date));
    }

    [Fact]
    public async Task The_sample_files_can_be_imported_as_they_are()
    {
        var main = UnitSettings.Main(Store);

        var (_, dialog) = await Open(SnapshotSamples.Balances(main), SnapshotSamples.RatesAndDebts(main));

        Assert.Empty(dialog.Errors);
        Assert.True(dialog.CanImport, dialog.Problem);
        dialog.ImportCommand.Execute(null);
        Assert.Equal(2, Store.LoadSnapshots().Count);
    }

    [Fact]
    public async Task A_bad_row_stops_the_whole_file()
    {
        var (_, dialog) = await Open("date,account,unit,amount\n2026-01-01,Checking,TRY,5000\n2026-01-01,Cash,TRY,\"5.000,50 TL\"\n,Cash,TRY,1\n");

        Assert.True(dialog.IsChoosing);
        Assert.Equal(2, dialog.Errors.Count);
        Assert.Contains("3", dialog.Errors[0]);
        Assert.Empty(Store.LoadAssetStates());
    }

    [Fact]
    public async Task A_date_already_counted_is_skipped()
    {
        var bank = AddBank(Store);
        Count(Store, D(2026, 1, 1), new SnapshotAccountLine(bank.Id, 1));

        var (_, dialog) = await Open($"date,account,unit,amount\n2026-01-01,{bank.Name},TRY,999\n2026-02-01,{bank.Name},TRY,2\n");
        Assert.NotNull(dialog.SkippedText);
        dialog.ImportCommand.Execute(null);

        Assert.Equal([1m, 2m], Store.LoadSnapshots().Select(s => Assert.Single(s.Accounts).Amount));
        Assert.Single(Store.LoadAssetStates());
    }

    [Fact]
    public async Task Missing_rates_are_asked_and_marked_as_typed()
    {
        var (_, dialog) = await Open("date,account,unit,amount\n2026-01-01,Dollars,USD,100\n", offline: true);

        Assert.False(dialog.CanImport);
        var rate = Assert.Single(dialog.MissingRates);
        rate.Text = "40";
        Assert.Equal(4000m, Assert.Single(dialog.Accounts).Cost);
        Assert.True(dialog.CanImport, dialog.Problem);
        dialog.ImportCommand.Execute(null);

        var snapshot = Assert.Single(Store.LoadSnapshots());
        Assert.Equal(0.025m, snapshot.Rates.RateOf(TryUnit));
        Assert.True(snapshot.Rates.IsByHand(TryUnit));
    }

    [Fact]
    public async Task The_exported_files_come_back_as_they_were()
    {
        var mum = new FamilyMember(FamilyMemberId.New(), "Mum");
        Store.SaveFamilyMembers([mum]);
        var wallet = new Asset(AssetId.New(), "=Mum, wallet", AssetKind.Cash, Lira, Lira) { Owner = mum.Id };
        Store.AddAsset(wallet);
        var loan = Guid.NewGuid();
        Store.AddSnapshot(new Snapshot(SnapshotId.New(), D(2026, 5, 1), RateTable.FromShown(TryUnit,
                new Dictionary<ValuationUnit, decimal> { [ValuationUnit.Usd] = 40m }, [ValuationUnit.Usd]),
            [new SnapshotAccountLine(wallet.Id, 4000.5m)],
            [new SnapshotDebtLine(Guid.NewGuid(), DebtSide.Debt, DebtSource.Loan, loan, "Car, loan", new Money(10000, Try), true)]));
        var assets = Store.LoadAssetStates().ToDictionary(s => s.Asset.Id, s => s.Asset);
        var balances = SnapshotExport.BalancesCsv(Store.LoadSnapshots(), assets, [mum]);
        var rates = SnapshotExport.RatesAndDebtsCsv(Store.LoadSnapshots());
        Store.DeleteSnapshot(Store.LoadSnapshots()[0].Id);
        Store.DeleteAsset(wallet.Id);

        var (_, dialog) = await Open("﻿" + balances, rates);
        Assert.Empty(dialog.Errors);
        dialog.ImportCommand.Execute(null);

        var after = Store.LoadAssetStates().ToDictionary(s => s.Asset.Id, s => s.Asset);
        Assert.Equal(balances, SnapshotExport.BalancesCsv(Store.LoadSnapshots(), after, [mum]));
        // Everything in the file is back; a rate the file did not have (gold, a valuation unit) is fetched on top.
        var again = SnapshotExport.RatesAndDebtsCsv(Store.LoadSnapshots()).Split("\r\n");
        Assert.All(rates.Split("\r\n"), line => Assert.Contains(line, again));
    }

    [Fact]
    public async Task A_traded_account_cannot_be_counted_before_it_started()
    {
        Store.AddAsset(new Asset(AssetId.New(), "Gold", AssetKind.Metal, null, Try, new StartPosition(10, 100, D(2026, 3, 1))));

        var (_, dialog) = await Open("date,account,unit,amount\n2026-01-01,Gold,XAU-g,10\n");

        Assert.Single(dialog.Errors);
    }
}
