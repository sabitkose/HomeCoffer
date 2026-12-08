using HomeCoffer.Domain.Monetary;

namespace HomeCoffer.Domain.Assets;

public enum Metal
{
    Gold,
    Silver,
    Platinum,
    Palladium,
}

public enum WeightUnit
{
    Gram,
    TroyOunce,
    Tola,
}

/// <summary>What one unit of a metal account is: a weight of some fineness, or a gold coin.</summary>
public enum MetalForm
{
    /// <summary>Pure metal (24 karat gold), weighed.</summary>
    Pure,
    Karat22,
    Karat18,
    Karat14,

    /// <summary>Weighed, with a fineness the user types.</summary>
    Custom,

    /// <summary>Turkish quarter gold coin ("çeyrek").</summary>
    Quarter,
    Half,
    Full,

    /// <summary>Turkish Republic ("Ata") gold coin.</summary>
    Ata,
    Sovereign,
    HalfSovereign,
}

public static class WeightUnits
{
    private static readonly HashSet<string> TolaCurrencies = ["INR", "PKR", "AED", "SAR", "QAR", "KWD", "BHD", "OMR"];

    /// <summary>Grams in one unit: 1, 31.1034768 (troy ounce), 11.6638038 (tola).</summary>
    public static decimal Grams(this WeightUnit unit) => unit switch
    {
        WeightUnit.TroyOunce => 31.1034768m,
        WeightUnit.Tola => 11.6638038m,
        _ => 1m,
    };

    /// <summary>The household's usual weight unit: troy ounce for USD, tola for South Asia and the Gulf, else gram.</summary>
    public static WeightUnit DefaultFor(Currency main) =>
        main.Code == "USD" ? WeightUnit.TroyOunce : TolaCurrencies.Contains(main.Code) ? WeightUnit.Tola : WeightUnit.Gram;
}

public static class MetalForms
{
    /// <summary>Coins are counted; every other form is weighed.</summary>
    public static bool IsCoin(this MetalForm form) => form >= MetalForm.Quarter;

    /// <summary>Karats and coins exist for gold only.</summary>
    public static bool IsGoldOnly(this MetalForm form) => form is not (MetalForm.Pure or MetalForm.Custom);

    /// <summary>
    /// The forms offered for <paramref name="metal"/>: pure, the karats (gold), custom, then the coins of the main
    /// currency's country (TRY: quarter, half, full, Ata; GBP: sovereign, half sovereign).
    /// </summary>
    public static IReadOnlyList<MetalForm> Offered(Metal metal, Currency main)
    {
        if (metal != Metal.Gold)
        {
            return [MetalForm.Pure, MetalForm.Custom];
        }

        List<MetalForm> forms = [MetalForm.Pure, MetalForm.Karat22, MetalForm.Karat18, MetalForm.Karat14, MetalForm.Custom];
        if (main.Code == "TRY")
        {
            forms.AddRange([MetalForm.Quarter, MetalForm.Half, MetalForm.Full, MetalForm.Ata]);
        }
        else if (main.Code == "GBP")
        {
            forms.AddRange([MetalForm.Sovereign, MetalForm.HalfSovereign]);
        }

        return forms;
    }
}

/// <summary>
/// What a metal account holds: the metal, its form, its fineness (pure share, 0–1) and, for weighed forms, the weight
/// unit its quantities are in. One unit of the account holds <see cref="PureGrams"/> grams of pure metal.
/// </summary>
public sealed record MetalSpec
{
    private const decimal CoinFineness = 22m / 24m;

    /// <summary>A metal account's content; <paramref name="Fineness"/> is typed for <see cref="MetalForm.Custom"/> only (0 &lt; fineness ≤ 1), other forms fix it.</summary>
    /// <exception cref="ArgumentException">The form does not fit the metal, the weight unit or the fineness.</exception>
    public MetalSpec(Metal Metal, MetalForm Form, WeightUnit? Weight, decimal? Fineness = null)
    {
        if (Form.IsGoldOnly() && Metal != Metal.Gold)
        {
            throw new ArgumentException("Karats and coins are gold only.", nameof(Form));
        }

        if (Form.IsCoin() == (Weight is not null))
        {
            throw new ArgumentException("A coin is counted; every other form needs a weight unit.", nameof(Weight));
        }

        if ((Form == MetalForm.Custom) != (Fineness is not null) || Fineness is <= 0 or > 1)
        {
            throw new ArgumentException("Only a custom form takes a fineness, above 0 and at most 1.", nameof(Fineness));
        }

        this.Metal = Metal;
        this.Form = Form;
        this.Weight = Weight;
        this.Fineness = Fineness ?? Form switch
        {
            MetalForm.Pure => 1m,
            MetalForm.Karat22 => 22m / 24m,
            MetalForm.Karat18 => 18m / 24m,
            MetalForm.Karat14 => 14m / 24m,
            _ => CoinFineness,
        };
    }

    /// <summary>24 karat gold in grams: what every metal account was before metal types.</summary>
    public static MetalSpec GoldGram { get; } = new(Metal.Gold, MetalForm.Pure, WeightUnit.Gram);

    public Metal Metal { get; }

    public MetalForm Form { get; }

    public WeightUnit? Weight { get; }

    public decimal Fineness { get; }

    /// <summary>Grams of pure metal in one unit of the account.</summary>
    public decimal PureGrams => Form switch
    {
        MetalForm.Quarter => 1.75m * CoinFineness,
        MetalForm.Half => 3.5m * CoinFineness,
        MetalForm.Full => 7m * CoinFineness,
        MetalForm.Ata => 7.216m * CoinFineness,
        MetalForm.Sovereign => 7.98805m * CoinFineness,
        MetalForm.HalfSovereign => 3.994025m * CoinFineness,
        _ => Weight!.Value.Grams() * Fineness,
    };
}
