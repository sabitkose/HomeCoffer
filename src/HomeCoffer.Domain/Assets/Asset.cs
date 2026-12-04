using HomeCoffer.Domain.Monetary;

namespace HomeCoffer.Domain.Assets;

public readonly record struct AssetId(Guid Value)
{
    public static AssetId New() => new(Guid.NewGuid());
}

public enum AssetKind
{
    /// <summary>Gold and other metals, counted in grams.</summary>
    Metal,

    /// <summary>A foreign currency, counted in that currency.</summary>
    Currency,

    /// <summary>Shares, funds, crypto: counted in units.</summary>
    Investment,

    Home,
    Car,
    Other,
}

public static class AssetKinds
{
    /// <summary>Metals (grams), currencies (the held currency) and investments (units) count a quantity; the others are one thing.</summary>
    public static bool HasQuantity(this AssetKind kind) => kind is AssetKind.Metal or AssetKind.Currency or AssetKind.Investment;
}

/// <summary>What was held before the app: taken as a purchase of <see cref="Quantity"/> for <see cref="Value"/> (cost currency).</summary>
public sealed record StartPosition
{
    public StartPosition(decimal Quantity, decimal Value, DateOnly Date)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(Quantity);
        ArgumentOutOfRangeException.ThrowIfNegative(Value);
        this.Quantity = Quantity;
        this.Value = Value;
        this.Date = Date;
    }

    public decimal Quantity { get; }

    public decimal Value { get; }

    public DateOnly Date { get; }
}

/// <summary>
/// An asset account. Every trade amount and the start value are in <see cref="CostCurrency"/>; a currency account also
/// names the currency it holds. Home, car and other accounts hold one thing (a quantity of 1).
/// </summary>
public sealed record Asset
{
    public Asset(AssetId Id, string Name, AssetKind Kind, Currency? HeldCurrency, Currency CostCurrency, StartPosition? Start = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(Name);
        if ((Kind == AssetKind.Currency) != (HeldCurrency is not null))
        {
            throw new ArgumentException("A currency asset needs the currency it holds; other kinds have none.", nameof(HeldCurrency));
        }

        if (Start is not null && !Kind.HasQuantity() && Start.Quantity != 1)
        {
            throw new ArgumentException("A home, car or other asset starts with a quantity of 1.", nameof(Start));
        }

        this.Id = Id;
        this.Name = Name;
        this.Kind = Kind;
        this.HeldCurrency = HeldCurrency;
        this.CostCurrency = CostCurrency;
        this.Start = Start;
    }

    public AssetId Id { get; }

    public string Name { get; }

    public AssetKind Kind { get; }

    public Currency? HeldCurrency { get; }

    public Currency CostCurrency { get; }

    public StartPosition? Start { get; }
}

public enum TradeKind
{
    Buy,
    Sell,
}

/// <summary>A purchase or a sale: the quantity in the account's unit and the amount paid or received in its cost currency.</summary>
public sealed record AssetTrade
{
    public AssetTrade(Guid Id, AssetId Asset, TradeKind Kind, DateOnly Date, decimal Quantity, Money Amount)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(Quantity);
        if (Amount.Amount <= 0)
        {
            throw new ArgumentException("A purchase or sale must be a positive amount.", nameof(Amount));
        }

        this.Id = Id;
        this.Asset = Asset;
        this.Kind = Kind;
        this.Date = Date;
        this.Quantity = Quantity;
        this.Amount = Amount;
    }

    public Guid Id { get; }

    public AssetId Asset { get; }

    public TradeKind Kind { get; }

    public DateOnly Date { get; }

    public decimal Quantity { get; }

    public Money Amount { get; }
}

/// <summary>What the asset would sell for on a date, as the user puts it, in any currency.</summary>
public sealed record AssetValue
{
    public AssetValue(Guid Id, AssetId Asset, DateOnly Date, Money Amount)
    {
        if (Amount.Amount < 0)
        {
            throw new ArgumentException("A value cannot be negative.", nameof(Amount));
        }

        this.Id = Id;
        this.Asset = Asset;
        this.Date = Date;
        this.Amount = Amount;
    }

    public Guid Id { get; }

    public AssetId Asset { get; }

    public DateOnly Date { get; }

    public Money Amount { get; }
}
