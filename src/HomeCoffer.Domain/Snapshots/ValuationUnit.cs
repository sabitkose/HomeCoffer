using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Monetary;

namespace HomeCoffer.Domain.Snapshots;

/// <summary>A unit net worth is counted in: a currency, or grams of a pure metal ("XAU-g", "XAG-g", "XPT-g", "XPD-g").</summary>
public readonly record struct ValuationUnit
{
    public const string GoldGramCode = "XAU-g";

    private const string GramSuffix = "-g";

    private static readonly Dictionary<Metal, string> MetalCodes = new()
    {
        [Assets.Metal.Gold] = "XAU",
        [Assets.Metal.Silver] = "XAG",
        [Assets.Metal.Platinum] = "XPT",
        [Assets.Metal.Palladium] = "XPD",
    };

    private ValuationUnit(string code) => Code = code;

    /// <summary>The three-letter code of a currency, or a metal's ISO code followed by "-g".</summary>
    public string Code { get; }

    public static ValuationUnit GoldGram { get; } = MetalGram(Assets.Metal.Gold);

    public static ValuationUnit Usd { get; } = new("USD");

    /// <summary>Grams of each metal, in the order they are offered.</summary>
    public static IReadOnlyList<ValuationUnit> MetalGrams { get; } = Enum.GetValues<Metal>().Select(MetalGram).ToArray();

    public static ValuationUnit Btc { get; } = new("BTC");

    public static ValuationUnit Eth { get; } = new("ETH");

    /// <summary>Bitcoin and Ether: shown with more decimals; only ever a valuation unit.</summary>
    public static IReadOnlyList<ValuationUnit> Cryptos { get; } = [Btc, Eth];

    public bool IsCrypto => Code is "BTC" or "ETH";

    public bool IsGoldGram => Code == GoldGramCode;

    /// <summary>The metal whose pure grams this unit counts; null for a currency.</summary>
    public Metal? Metal
    {
        get
        {
            foreach (var (metal, code) in MetalCodes)
            {
                if (Code == code + GramSuffix)
                {
                    return metal;
                }
            }

            return null;
        }
    }

    public bool IsMetal => Metal is not null;

    /// <exception cref="InvalidOperationException">The unit is a metal.</exception>
    public Currency AsCurrency => IsMetal
        ? throw new InvalidOperationException("Grams of a metal are not a currency.")
        : Currency.Parse(Code);

    public static ValuationUnit Of(Currency currency) => new(currency.Code);

    public static ValuationUnit MetalGram(Metal metal) => new(MetalCodes[metal] + GramSuffix);

    /// <exception cref="ArgumentException">The code is neither a currency code nor a metal's gram code.</exception>
    public static ValuationUnit Parse(string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        var unit = new ValuationUnit(code.Trim());
        return unit.IsMetal ? unit : Of(Currency.Parse(code));
    }

    public override string ToString() => Code;
}
