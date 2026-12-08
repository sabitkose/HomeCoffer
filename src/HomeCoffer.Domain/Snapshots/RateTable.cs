namespace HomeCoffer.Domain.Snapshots;

/// <summary>
/// Exchange rates as USD per one unit, frozen with a snapshot. USD itself is always 1 and is never stored. On screen a
/// rate is "1 unit = x main currency"; <see cref="FromShown"/> and <see cref="ShownIn"/> convert between the two.
/// </summary>
public sealed class RateTable : IEquatable<RateTable>
{
    private readonly Dictionary<ValuationUnit, decimal> _usdPerUnit;
    private readonly HashSet<ValuationUnit> _byHand;

    /// <param name="usdPerUnit">USD per one unit.</param>
    /// <param name="byHand">The units whose rate was typed by hand; units without a stored rate are dropped.</param>
    /// <exception cref="ArgumentException">A rate is zero or negative.</exception>
    public RateTable(IReadOnlyDictionary<ValuationUnit, decimal> usdPerUnit, IEnumerable<ValuationUnit>? byHand = null)
    {
        ArgumentNullException.ThrowIfNull(usdPerUnit);
        if (usdPerUnit.Values.Any(rate => rate <= 0))
        {
            throw new ArgumentException("Every rate must be positive.", nameof(usdPerUnit));
        }

        _usdPerUnit = usdPerUnit.Where(p => p.Key != ValuationUnit.Usd).ToDictionary(p => p.Key, p => p.Value);
        _byHand = (byHand ?? []).Where(_usdPerUnit.ContainsKey).ToHashSet();
    }

    public static RateTable Empty { get; } = new(new Dictionary<ValuationUnit, decimal>());

    /// <summary>The stored rates; USD is not among them.</summary>
    public IReadOnlyDictionary<ValuationUnit, decimal> UsdPerUnit => _usdPerUnit;

    public bool Has(ValuationUnit unit) => RateOf(unit) is not null;

    /// <summary>The units whose stored rate was typed by hand.</summary>
    public IReadOnlySet<ValuationUnit> ByHand => _byHand;

    /// <summary>The rate of <paramref name="unit"/> was typed by hand rather than fetched.</summary>
    public bool IsByHand(ValuationUnit unit) => _byHand.Contains(unit);

    /// <summary>USD per one <paramref name="unit"/>; 1 for USD; null when missing.</summary>
    public decimal? RateOf(ValuationUnit unit) =>
        unit == ValuationUnit.Usd ? 1m : _usdPerUnit.TryGetValue(unit, out var rate) ? rate : null;

    /// <exception cref="KeyNotFoundException">A rate is missing.</exception>
    public decimal Convert(decimal amount, ValuationUnit from, ValuationUnit to) =>
        from == to ? amount : amount * Required(from) / Required(to);

    /// <summary>
    /// Builds the table from rates shown as "1 unit = x <paramref name="main"/>"; <paramref name="byHand"/> names the shown
    /// units typed by hand (a typed USD rate marks the main currency's rate, which it gives).
    /// </summary>
    /// <exception cref="KeyNotFoundException">The main currency is not USD and USD has no shown rate.</exception>
    public static RateTable FromShown(ValuationUnit main, IReadOnlyDictionary<ValuationUnit, decimal> shown, IEnumerable<ValuationUnit>? byHand = null)
    {
        ArgumentNullException.ThrowIfNull(shown);
        var mainRate = main == ValuationUnit.Usd ? 1m : 1m / shown[ValuationUnit.Usd];
        var rates = shown.Where(p => p.Key != ValuationUnit.Usd && p.Key != main).ToDictionary(p => p.Key, p => p.Value * mainRate);
        if (main != ValuationUnit.Usd)
        {
            rates[main] = mainRate;
        }

        var typed = (byHand ?? []).ToHashSet();
        if (typed.Contains(ValuationUnit.Usd))
        {
            typed.Add(main);
        }

        return new RateTable(rates, typed);
    }

    /// <summary>"1 <paramref name="unit"/> = x <paramref name="main"/>", rounded to 8 decimals; null when a rate is missing.</summary>
    public decimal? ShownIn(ValuationUnit unit, ValuationUnit main) =>
        RateOf(unit) is { } rate && RateOf(main) is { } mainRate ? Math.Round(rate / mainRate, 8) / 1.000000000000000000000000000m : null;

    public bool Equals(RateTable? other) =>
        other is not null && _usdPerUnit.Count == other._usdPerUnit.Count
        && _usdPerUnit.All(p => other._usdPerUnit.TryGetValue(p.Key, out var rate) && rate == p.Value)
        && _byHand.SetEquals(other._byHand);

    public override bool Equals(object? obj) => Equals(obj as RateTable);

    public override int GetHashCode() => _usdPerUnit.Count;

    private decimal Required(ValuationUnit unit) =>
        RateOf(unit) ?? throw new KeyNotFoundException($"No rate for {unit}.");
}
