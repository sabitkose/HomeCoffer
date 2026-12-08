using HomeCoffer.App.Setup;
using HomeCoffer.Data;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Scheduling;
using HomeCoffer.Domain.Snapshots;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.App.Tests;

public sealed class SetupWriterTests : IDisposable
{
    private static readonly Currency Try = Currency.Parse("TRY");
    private static readonly Currency Usd = Currency.Parse("USD");
    private static readonly DateOnly Today = new(2026, 6, 10);
    private readonly BudgetDatabase _database = BudgetDatabase.OpenInMemory();
    private readonly BudgetStore _store;

    public SetupWriterTests() => _store = new BudgetStore(_database, new SetupClock());

    public void Dispose() => _database.Dispose();

    private static readonly ValuationUnit[] Units = [ValuationUnit.Of(Try), ValuationUnit.Usd, ValuationUnit.GoldGram];

    [Fact]
    public void Settings_are_saved_and_saving_again_is_harmless()
    {
        SetupWriter.SaveSettings(_store, "TR", Try, new PeriodSettings(15, 1), Units);
        SetupWriter.SaveSettings(_store, "TR", Try, new PeriodSettings(15, 1), Units);

        Assert.Equal("TR", _store.Country);
        Assert.Equal(Try, _store.MainCurrency);
        Assert.Equal(15, _store.Calendar.Settings.MonthStartDay);
    }

    [Theory]
    [InlineData(1, 2027, 1)]
    [InlineData(6, 2026, 6)]
    [InlineData(11, 2026, 11)]
    public void A_picked_month_starts_at_or_after_the_current_month(int month, int year, int expected)
    {
        var item = new SetupItem("Tax", ItemKind.Expense, Frequency.SemiAnnual, null, Month: month);

        Assert.Equal(new BudgetMonth(year, expected), SetupWriter.StartMonth(item, new BudgetMonth(2026, 6)));
    }

    [Fact]
    public void Items_are_added_in_the_main_currency_with_their_groups()
    {
        SetupWriter.AddItems(_store,
        [
            new SetupItem("Salary", ItemKind.Income, Frequency.Monthly, 50000),
            new SetupItem("Electricity", ItemKind.Expense, Frequency.Monthly, null, "Bills"),
            new SetupItem("Water", ItemKind.Expense, Frequency.Monthly, 500, "Bills"),
            new SetupItem("Car insurance", ItemKind.Expense, Frequency.Yearly, 9000, Month: 3),
        ], Try, Today);

        var group = Assert.Single(_store.LoadGroups());
        Assert.Equal("Bills", group.Name);
        var items = _store.LoadItems();
        Assert.Equal(4, items.Count);
        Assert.All(items, i => Assert.Equal(Try, i.Currency));
        Assert.Null(items.Single(i => i.Name == "Electricity").PlannedAmount);
        Assert.Equal(group.Id, items.Single(i => i.Name == "Water").Group);
        Assert.Equal(new Money(50000, Try), items.Single(i => i.Name == "Salary").PlannedAmount);
    }

    [Fact]
    public void Assets_start_at_todays_worth_and_make_the_first_snapshot_with_the_debts()
    {
        var card = new Card(CardId.New(), "Card", Try, 20, new Money(5000, Try), new BudgetMonth(2026, 6));
        _store.AddCard(card, new Statement(card.Id, new BudgetMonth(2026, 6), new Money(7000, Try), null));
        SetupAsset[] assets =
        [
            new("Cash", AssetKind.Cash, null, 2000),
            new("Dollars", AssetKind.Currency, Usd, 100),
            new("Gold", AssetKind.Metal, null, 10),
            new("Home", AssetKind.Home, null, 5_000_000),
        ];
        var rates = new Dictionary<ValuationUnit, decimal> { [ValuationUnit.Usd] = 40, [ValuationUnit.GoldGram] = 3000 };

        Assert.Equal([ValuationUnit.Usd, ValuationUnit.GoldGram], SetupWriter.RateUnits(_store, Try, Units, assets, Today));
        SetupWriter.AddAssetsAndSnapshot(_store, assets, Try, rates, Today);

        var states = _store.LoadAssetStates().ToDictionary(s => s.Asset.Name, s => s.Asset);
        Assert.Equal(Try, states["Cash"].HeldCurrency);
        Assert.Null(states["Cash"].Start);
        Assert.Equal(new StartPosition(100, 4000, Today), states["Dollars"].Start);
        Assert.Equal(new StartPosition(10, 30000, Today), states["Gold"].Start);
        Assert.Equal(new StartPosition(1, 5_000_000, Today), states["Home"].Start);
        var snapshot = Assert.Single(_store.LoadSnapshots());
        Assert.Equal(Today, snapshot.Date);
        Assert.Equal(4, snapshot.Accounts.Count);
        Assert.Contains(snapshot.Lines, l => l.Amount == new Money(7000, Try));
    }

    [Fact]
    public void A_missing_rate_writes_nothing()
    {
        SetupAsset[] assets = [new("Dollars", AssetKind.Currency, Usd, 100)];

        Assert.Throws<SnapshotRefusedException>(() =>
            SetupWriter.AddAssetsAndSnapshot(_store, assets, Try, new Dictionary<ValuationUnit, decimal>(), Today));
        Assert.Empty(_store.LoadAssetStates());
    }

    [Fact]
    public void No_assets_make_no_snapshot()
    {
        SetupWriter.AddAssetsAndSnapshot(_store, [], Try, new Dictionary<ValuationUnit, decimal>(), Today);

        Assert.Empty(_store.LoadSnapshots());
    }

    private sealed class SetupClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 6, 10, 12, 0, 0, TimeSpan.Zero);

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}
