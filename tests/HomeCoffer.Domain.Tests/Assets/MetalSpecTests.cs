using HomeCoffer.Domain.Assets;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;
using CurrencyCode = HomeCoffer.Domain.Monetary.Currency;

namespace HomeCoffer.Domain.Tests.Assets;

public sealed class MetalSpecTests
{
    [Fact]
    public void Weighed_forms_hold_their_weight_times_their_fineness()
    {
        Assert.Equal(1m, MetalSpec.GoldGram.PureGrams);
        Assert.Equal(31.1034768m, new MetalSpec(Metal.Gold, MetalForm.Pure, WeightUnit.TroyOunce).PureGrams);
        Assert.Equal(11.6638038m, new MetalSpec(Metal.Silver, MetalForm.Pure, WeightUnit.Tola).PureGrams);
        Assert.Equal(0.75m, new MetalSpec(Metal.Gold, MetalForm.Karat18, WeightUnit.Gram).PureGrams);
        Assert.Equal(0.925m, new MetalSpec(Metal.Silver, MetalForm.Custom, WeightUnit.Gram, 0.925m).PureGrams);
    }

    [Fact]
    public void Coins_hold_their_gross_weight_at_22_karats()
    {
        Assert.Equal(1.6042m, Math.Round(new MetalSpec(Metal.Gold, MetalForm.Quarter, null).PureGrams, 4));
        Assert.Equal(6.4167m, Math.Round(new MetalSpec(Metal.Gold, MetalForm.Full, null).PureGrams, 4));
        Assert.Equal(6.6147m, Math.Round(new MetalSpec(Metal.Gold, MetalForm.Ata, null).PureGrams, 4));
        Assert.Equal(7.3224m, Math.Round(new MetalSpec(Metal.Gold, MetalForm.Sovereign, null).PureGrams, 4));
    }

    [Fact]
    public void A_spec_refuses_forms_that_do_not_fit()
    {
        Assert.Throws<ArgumentException>(() => new MetalSpec(Metal.Silver, MetalForm.Karat22, WeightUnit.Gram));
        Assert.Throws<ArgumentException>(() => new MetalSpec(Metal.Gold, MetalForm.Quarter, WeightUnit.Gram));
        Assert.Throws<ArgumentException>(() => new MetalSpec(Metal.Gold, MetalForm.Pure, null));
        Assert.Throws<ArgumentException>(() => new MetalSpec(Metal.Gold, MetalForm.Custom, WeightUnit.Gram));
        Assert.Throws<ArgumentException>(() => new MetalSpec(Metal.Gold, MetalForm.Custom, WeightUnit.Gram, 1.2m));
        Assert.Throws<ArgumentException>(() => new MetalSpec(Metal.Gold, MetalForm.Pure, WeightUnit.Gram, 0.9m));
    }

    [Fact]
    public void Coins_are_offered_by_the_main_currency()
    {
        Assert.Contains(MetalForm.Quarter, MetalForms.Offered(Metal.Gold, Try));
        Assert.DoesNotContain(MetalForm.Sovereign, MetalForms.Offered(Metal.Gold, Try));
        Assert.Contains(MetalForm.Sovereign, MetalForms.Offered(Metal.Gold, CurrencyCode.Parse("GBP")));
        Assert.Equal([MetalForm.Pure, MetalForm.Karat22, MetalForm.Karat18, MetalForm.Karat14, MetalForm.Custom],
            MetalForms.Offered(Metal.Gold, Usd));
        Assert.Equal([MetalForm.Pure, MetalForm.Custom], MetalForms.Offered(Metal.Silver, Try));
    }

    [Fact]
    public void The_usual_weight_unit_follows_the_main_currency()
    {
        Assert.Equal(WeightUnit.Gram, WeightUnits.DefaultFor(Try));
        Assert.Equal(WeightUnit.TroyOunce, WeightUnits.DefaultFor(Usd));
        Assert.Equal(WeightUnit.Tola, WeightUnits.DefaultFor(CurrencyCode.Parse("INR")));
    }

    [Fact]
    public void Only_a_metal_account_has_a_metal_and_it_defaults_to_gold_grams()
    {
        Assert.Equal(MetalSpec.GoldGram, AssetFixture.Gold().Metal);
        Assert.Null(AssetFixture.Car().Metal);
        Assert.Throws<ArgumentException>(() => AssetFixture.Car() with { Metal = MetalSpec.GoldGram });
    }
}
