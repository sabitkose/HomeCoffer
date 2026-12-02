namespace HomeCoffer.Domain.Monetary;

/// <summary>An ISO 4217 style currency code such as TRY, USD or EUR.</summary>
public readonly record struct Currency
{
    private Currency(string code) => Code = code;

    /// <summary>Three upper-case ASCII letters.</summary>
    public string Code { get; }

    /// <summary>Parses a three-letter code, ignoring surrounding spaces and letter case.</summary>
    /// <exception cref="ArgumentException">The code is not exactly three ASCII letters.</exception>
    public static Currency Parse(string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        var normalized = code.Trim().ToUpperInvariant();
        if (normalized.Length != 3 || !normalized.All(char.IsAsciiLetterUpper))
        {
            throw new ArgumentException($"'{code}' is not a three-letter currency code.", nameof(code));
        }

        return new Currency(normalized);
    }

    public override string ToString() => Code;
}
