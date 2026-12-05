using HomeCoffer.Domain.Monetary;

namespace HomeCoffer.Domain.Snapshots;

/// <summary>A unit net worth is counted in: a currency, or grams of pure gold ("XAU-g").</summary>
public readonly record struct ValuationUnit
{
    public const string GoldGramCode = "XAU-g";

    private ValuationUnit(string code) => Code = code;

    /// <summary>The three-letter code of a currency, or <see cref="GoldGramCode"/>.</summary>
    public string Code { get; }

    public static ValuationUnit GoldGram { get; } = new(GoldGramCode);

    public static ValuationUnit Usd { get; } = new("USD");

    public bool IsGoldGram => Code == GoldGramCode;

    /// <exception cref="InvalidOperationException">The unit is grams of gold.</exception>
    public Currency AsCurrency => IsGoldGram
        ? throw new InvalidOperationException("Grams of gold are not a currency.")
        : Currency.Parse(Code);

    public static ValuationUnit Of(Currency currency) => new(currency.Code);

    /// <exception cref="ArgumentException">The code is neither a currency code nor <see cref="GoldGramCode"/>.</exception>
    public static ValuationUnit Parse(string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        return code.Trim() == GoldGramCode ? GoldGram : Of(Currency.Parse(code));
    }

    public override string ToString() => Code;
}
