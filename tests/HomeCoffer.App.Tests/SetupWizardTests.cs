using HomeCoffer.App.Setup;
using HomeCoffer.App.ViewModels;
using HomeCoffer.Data;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Snapshots;

namespace HomeCoffer.App.Tests;

public sealed class SetupWizardTests : IDisposable
{
    private static readonly DateOnly Today = new(2026, 6, 10);
    private static readonly ValuationUnit Lira = ValuationUnit.Of(Currency.Parse("TRY"));
    private readonly BudgetDatabase _database = BudgetDatabase.OpenInMemory();
    private readonly BudgetStore _store;
    private readonly StubRates _rates = new();
    private readonly SetupWizardViewModel _wizard;
    private readonly List<string> _languages = [];
    private int _finished;

    public SetupWizardTests()
    {
        var clock = new SetupClock();
        _store = new BudgetStore(_database, clock);
        _wizard = new SetupWizardViewModel(_store, clock, _rates, "en", _languages.Add, () => _finished++,
            new SetupSyncHost(_database, () => Task.FromResult<string?>(null)));
    }

    public void Dispose() => _database.Dispose();

    private void PickTurkey()
    {
        _wizard.Country = _wizard.Countries.Single(c => c.Code == "TR");
    }

    private void GoTo(SetupStep step)
    {
        while (_wizard.Step < step)
        {
            var before = _wizard.Step;
            _wizard.NextCommand.Execute(null);
            Assert.NotEqual(before, _wizard.Step);
        }
    }

    [Fact]
    public void The_country_brings_its_currency()
    {
        PickTurkey();

        Assert.Equal(Currency.Parse("TRY"), _wizard.MainCurrency);
        Assert.True(_wizard.HasCountryTemplates);
        Assert.Equal(SetupStep.Basics, _wizard.Step);
        Assert.False(_wizard.CanGoBack);
    }

    [Fact]
    public void An_unknown_currency_keeps_the_first_step()
    {
        PickTurkey();
        _wizard.CurrencyText = "XYZ nothing";

        _wizard.NextCommand.Execute(null);

        Assert.Equal(SetupStep.Basics, _wizard.Step);
        Assert.NotNull(_wizard.CurrencyError);
    }

    [Fact]
    public void Items_follow_the_country_and_start_ticked()
    {
        PickTurkey();
        GoTo(SetupStep.Items);

        Assert.Equal(SetupTemplates.Items("TR").Count, _wizard.Items.Count);
        Assert.All(_wizard.Items, r => Assert.True(r.IsChecked));
        var tax = _wizard.Items.Single(r => r.Template.UsualMonth == 1);
        Assert.True(tax.HasMonth);
        Assert.Equal(1, tax.Month!.Value);
        Assert.Equal(6, _wizard.Items.First(r => r.HasMonth && r.Template.UsualMonth is null).Month!.Value);
    }

    [Fact]
    public void A_bad_amount_keeps_the_items_step()
    {
        PickTurkey();
        GoTo(SetupStep.Items);
        _wizard.Items[0].AmountText = "abc";

        _wizard.NextCommand.Execute(null);

        Assert.Equal(SetupStep.Items, _wizard.Step);
        Assert.NotNull(_wizard.Items[0].Error);
        Assert.NotNull(_wizard.Error);
    }

    [Fact]
    public void Opening_the_debts_step_saves_the_settings_to_the_staging_store()
    {
        PickTurkey();
        GoTo(SetupStep.Debts);

        Assert.Equal("TR", _store.Country);
        Assert.Equal(Currency.Parse("TRY"), _store.MainCurrency);
        Assert.NotNull(_wizard.Debts);
        Assert.False(_wizard.IsLast);
        Assert.False(_wizard.CanJoin);
        Assert.Equal(0, _finished);
        Assert.Empty(_store.LoadItems());
    }

    [Fact]
    public void Finishing_writes_the_ticked_items_and_the_first_snapshot()
    {
        _rates.Answer = new Dictionary<ValuationUnit, RateQuote>
        {
            [Lira] = new(1m / 40m, Today), [ValuationUnit.GoldGram] = new(100m, Today),
        };
        PickTurkey();
        GoTo(SetupStep.Items);
        foreach (var row in _wizard.Items.Skip(1))
        {
            row.IsChecked = false;
        }

        _wizard.Items[0].AmountText = "50000";
        GoTo(SetupStep.Assets);
        var cash = _wizard.Assets.Single(a => a.Kind == AssetKind.Cash);
        cash.IsChecked = true;
        cash.AmountText = "2000";
        var gold = _wizard.Assets.Single(a => a.Kind == AssetKind.Metal);
        gold.IsChecked = true;
        gold.AmountText = "10";

        Assert.True(_wizard.HasRates);
        Assert.Equal("40", _wizard.Rates.Single(r => r.Unit == ValuationUnit.Usd).Text);
        Assert.Equal("4000", _wizard.Rates.Single(r => r.Unit == ValuationUnit.GoldGram).Text);
        GoTo(SetupStep.SyncFolder);
        _wizard.FinishCommand.Execute(null);

        Assert.Equal(1, _finished);
        Assert.Equal(new Money(50000, Currency.Parse("TRY")), Assert.Single(_store.LoadItems()).PlannedAmount);
        Assert.Equal(2, _store.LoadAssetStates().Count);
        var snapshot = Assert.Single(_store.LoadSnapshots());
        Assert.Equal(Today, snapshot.Date);
        Assert.Equal(new StartPosition(10, 40000, Today), _store.LoadAssetStates().Single(s => s.Asset.Kind == AssetKind.Metal).Asset.Start);
    }

    [Fact]
    public void Missing_rates_stop_finishing_and_show_on_the_debts_step()
    {
        PickTurkey();
        GoTo(SetupStep.Assets);
        var cash = _wizard.Assets.Single(a => a.Kind == AssetKind.Cash);
        cash.IsChecked = true;
        cash.AmountText = "2000";

        _wizard.NextCommand.Execute(null);

        Assert.Equal(SetupStep.Assets, _wizard.Step);
        Assert.NotNull(_wizard.Error);
        foreach (var rate in _wizard.Rates)
        {
            rate.Text = "40";
        }

        GoTo(SetupStep.Debts);
        _wizard.Rates[0].Text = "";
        _wizard.NextCommand.Execute(null);

        Assert.Equal(SetupStep.Debts, _wizard.Step);
        Assert.Equal(0, _finished);
        Assert.True(_wizard.ShowsRatesOnDebts);
        Assert.Empty(_store.LoadSnapshots());
    }

    [Fact]
    public void Skipping_the_items_adds_none()
    {
        PickTurkey();
        GoTo(SetupStep.Items);

        _wizard.SkipCommand.Execute(null);
        GoTo(SetupStep.SyncFolder);
        _wizard.FinishCommand.Execute(null);

        Assert.Null(_wizard.Error);
        Assert.Equal(1, _finished);
        Assert.Empty(_store.LoadItems());
        Assert.Empty(_store.LoadSnapshots());
        Assert.False(_store.NeedsSetup);
    }

    [Fact]
    public void An_added_currency_row_cannot_be_the_main_currency()
    {
        PickTurkey();
        GoTo(SetupStep.Assets);
        _wizard.AddKind = _wizard.AddKinds.Single(k => k.Value == AssetKind.Currency);
        _wizard.AddCurrencyText = "TRY";

        _wizard.AddAssetCommand.Execute(null);
        Assert.NotNull(_wizard.AddError);

        _wizard.AddCurrencyText = "GBP";
        _wizard.AddAssetCommand.Execute(null);
        var row = _wizard.Assets[^1];
        Assert.Equal(Currency.Parse("GBP"), row.HeldCurrency);
        Assert.True(row.CanRemove);
        row.RemoveCommand.Execute(null);
        Assert.DoesNotContain(row, _wizard.Assets);
    }

    private sealed class SetupClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 6, 10, 12, 0, 0, TimeSpan.Zero);

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private sealed class StubRates : IRateSource
    {
        public IReadOnlyDictionary<ValuationUnit, RateQuote> Answer { get; set; } = new Dictionary<ValuationUnit, RateQuote>();

        public Task<IReadOnlyDictionary<ValuationUnit, RateQuote>> FetchAsync(DateOnly day, CancellationToken cancellationToken) =>
            Task.FromResult(Answer);
    }
}
