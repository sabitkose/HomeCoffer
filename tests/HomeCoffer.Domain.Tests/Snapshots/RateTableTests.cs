using HomeCoffer.Domain.Snapshots;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;

namespace HomeCoffer.Domain.Tests.Snapshots;

public sealed class RateTableTests
{
    private static readonly ValuationUnit Lira = ValuationUnit.Of(Try);
    private static readonly ValuationUnit Euro = ValuationUnit.Parse("EUR");
    private static readonly ValuationUnit Gold = ValuationUnit.GoldGram;

    /// <summary>1 USD = 34.50 TRY, 1 EUR = 37.20 TRY, 1 g gold = 2,600 TRY.</summary>
    private static RateTable Shown() => RateTable.FromShown(Lira, new Dictionary<ValuationUnit, decimal>
    {
        [ValuationUnit.Usd] = 34.5m, [Euro] = 37.2m, [Gold] = 2600m,
    });

    [Fact]
    public void Units_are_currencies_or_grams_of_gold()
    {
        Assert.Equal("TRY", Lira.Code);
        Assert.Equal("XAU-g", Gold.Code);
        Assert.True(Gold.IsGoldGram);
        Assert.Equal(Try, Lira.AsCurrency);
        Assert.Equal(Gold, ValuationUnit.Parse("XAU-g"));
        Assert.Equal(Lira, ValuationUnit.Parse("try"));
        Assert.Throws<InvalidOperationException>(() => Gold.AsCurrency);
    }

    [Fact]
    public void Usd_is_always_one_and_never_stored()
    {
        var rates = new RateTable(new Dictionary<ValuationUnit, decimal> { [ValuationUnit.Usd] = 5m, [Euro] = 1.08m });

        Assert.Equal(1m, rates.RateOf(ValuationUnit.Usd));
        Assert.True(rates.Has(ValuationUnit.Usd));
        Assert.Equal([Euro], rates.UsdPerUnit.Keys);
        Assert.Null(rates.RateOf(Lira));
        Assert.False(rates.Has(Lira));
    }

    [Fact]
    public void Rates_must_be_positive()
    {
        Assert.Throws<ArgumentException>(() => new RateTable(new Dictionary<ValuationUnit, decimal> { [Euro] = 0m }));
    }

    [Fact]
    public void Shown_rates_in_the_main_currency_are_stored_per_usd_and_shown_back()
    {
        var rates = Shown();

        Assert.Equal(1m / 34.5m, rates.RateOf(Lira));
        Assert.Equal(34.5m, rates.ShownIn(ValuationUnit.Usd, Lira));
        Assert.Equal(37.2m, rates.ShownIn(Euro, Lira));
        Assert.Equal(2600m, rates.ShownIn(Gold, Lira));
        Assert.Equal(1m, rates.ShownIn(Lira, Lira));
        Assert.Null(rates.ShownIn(ValuationUnit.Parse("GBP"), Lira));
    }

    [Fact]
    public void With_usd_as_main_the_shown_rates_are_the_stored_ones()
    {
        var rates = RateTable.FromShown(ValuationUnit.Usd, new Dictionary<ValuationUnit, decimal> { [Euro] = 1.08m });

        Assert.Equal(1.08m, rates.RateOf(Euro));
        Assert.Equal(1.08m, rates.ShownIn(Euro, ValuationUnit.Usd));
    }

    [Fact]
    public void Amounts_convert_through_usd()
    {
        var rates = Shown();

        Assert.Equal(345m, Math.Round(rates.Convert(10m, ValuationUnit.Usd, Lira), 8));
        Assert.Equal(2600m, Math.Round(rates.Convert(1m, Gold, Lira), 8));
        Assert.Equal(1m, Math.Round(rates.Convert(2600m, Lira, Gold), 8));
        Assert.Equal(7m, rates.Convert(7m, Euro, Euro));
        Assert.Throws<KeyNotFoundException>(() => rates.Convert(1m, ValuationUnit.Parse("GBP"), Lira));
    }

    [Fact]
    public void Tables_with_the_same_rates_are_equal()
    {
        Assert.Equal(Shown(), Shown());
        Assert.NotEqual(Shown(), RateTable.Empty);
    }
}
