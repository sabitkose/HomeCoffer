using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Snapshots;
using static HomeCoffer.Data.Tests.StoreFixture;

namespace HomeCoffer.Data.Tests;

public sealed class UnitSettingsStorageTests : IDisposable
{
    private readonly BudgetDatabase _database = BudgetDatabase.OpenInMemory();
    private readonly BudgetStore _store;

    public UnitSettingsStorageTests() => _store = NewStore(_database);

    public void Dispose()
    {
        ReplayAssert.Matches(_database);
        _database.Dispose();
    }

    [Fact]
    public void Unit_settings_are_empty_until_saved()
    {
        Assert.Null(_store.MainCurrency);
        Assert.Null(_store.ValuationUnits);
    }

    [Fact]
    public void Unit_settings_round_trip_in_one_change()
    {
        ValuationUnit[] units = [ValuationUnit.Of(Try), ValuationUnit.Usd, ValuationUnit.GoldGram];

        _store.SaveUnitSettings(Try, units);

        Assert.Equal(Try, _store.MainCurrency);
        Assert.Equal(units, _store.ValuationUnits);
        var log = Assert.Single(Log(_database));
        Assert.Equal("SettingsChanged", log.Kind);
        Assert.Contains("\"valuationUnits\":\"TRY,USD,XAU-g\"", log.Payload, StringComparison.Ordinal);
    }

    [Fact]
    public void The_main_currency_must_be_a_valuation_unit_and_units_cannot_repeat()
    {
        Assert.Throws<ArgumentException>(() => _store.SaveUnitSettings(Try, [ValuationUnit.Usd]));
        Assert.Throws<ArgumentException>(() => _store.SaveUnitSettings(Try, [ValuationUnit.Of(Try), ValuationUnit.Of(Try)]));
        Assert.Empty(Log(_database));
    }

    [Fact]
    public void Period_settings_still_load_next_to_text_settings()
    {
        _store.SavePeriodSettings(new PeriodSettings(25, 4));
        _store.SaveUnitSettings(Usd, [ValuationUnit.Usd]);

        var reopened = NewStore(_database);

        Assert.Equal(new PeriodSettings(25, 4), reopened.LoadPeriodSettings());
        Assert.Equal(Usd, reopened.MainCurrency);
    }
    [Fact]
    public void A_new_store_needs_setup_until_a_country_is_saved()
    {
        Assert.True(_store.NeedsSetup);
        Assert.Null(_store.Country);

        _store.SaveCountry("tr");

        Assert.Equal("TR", NewStore(_database).Country);
        Assert.False(_store.NeedsSetup);
        Assert.Contains("\"country\":\"TR\"", Assert.Single(Log(_database)).Payload, StringComparison.Ordinal);
    }

    [Fact]
    public void A_store_with_data_does_not_need_setup()
    {
        _store.AddItem(Monthly("Rent", Domain.Tracking.ItemKind.Expense, TL(100)));

        Assert.False(_store.NeedsSetup);
    }

    [Fact]
    public void A_country_is_two_letters()
    {
        Assert.Throws<ArgumentException>(() => _store.SaveCountry("TUR"));
        Assert.Throws<ArgumentException>(() => _store.SaveCountry("1A"));
        Assert.Empty(Log(_database));
    }

    [Fact]
    public void The_metal_weight_unit_is_saved_only_when_given()
    {
        ValuationUnit[] units = [ValuationUnit.Of(Try), ValuationUnit.GoldGram];

        _store.SaveUnitSettings(Try, units);
        Assert.Null(_store.MetalWeightUnit);

        _store.SaveUnitSettings(Try, units, HomeCoffer.Domain.Assets.WeightUnit.Tola);
        Assert.Equal(HomeCoffer.Domain.Assets.WeightUnit.Tola, _store.MetalWeightUnit);
        Assert.Contains("\"metalWeightUnit\":\"Tola\"", Log(_database)[^1].Payload, StringComparison.Ordinal);
    }
}
