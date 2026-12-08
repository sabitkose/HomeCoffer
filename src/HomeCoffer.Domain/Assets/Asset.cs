using HomeCoffer.Domain.Family;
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

    /// <summary>Cash in a wallet or at home: a balance typed in each snapshot.</summary>
    Cash,

    /// <summary>A bank account: a balance typed in each snapshot; it may be overdrawn.</summary>
    BankAccount,
}

public static class AssetKinds
{
    /// <summary>Metals (grams), currencies (the held currency) and investments (units) count a quantity; the others are one thing.</summary>
    public static bool HasQuantity(this AssetKind kind) => kind is AssetKind.Metal or AssetKind.Currency or AssetKind.Investment;

    /// <summary>Cash and bank accounts: a balance in their currency; no trades, start position or value records.</summary>
    public static bool IsBalance(this AssetKind kind) => kind is AssetKind.Cash or AssetKind.BankAccount;

    /// <summary>Investments, home, car and other: a snapshot gives their value as an amount in a chosen currency.</summary>
    public static bool IsValued(this AssetKind kind) => kind is AssetKind.Investment or AssetKind.Home or AssetKind.Car or AssetKind.Other;

    /// <summary>The account names the currency it holds: a currency account, cash and bank accounts.</summary>
    public static bool HoldsCurrency(this AssetKind kind) => kind == AssetKind.Currency || kind.IsBalance();

    /// <summary>Whether a new account of this kind is liquid (quickly turned into cash): all but home, car and other.</summary>
    public static bool IsLiquidByDefault(this AssetKind kind) => kind is not (AssetKind.Home or AssetKind.Car or AssetKind.Other);

    /// <summary>The order of the account groups: cash and bank, metals, currencies, investments, home and car, other.</summary>
    public static int GroupRank(this AssetKind kind) => kind switch
    {
        AssetKind.Cash or AssetKind.BankAccount => 0,
        AssetKind.Metal => 1,
        AssetKind.Currency => 2,
        AssetKind.Investment => 3,
        AssetKind.Home or AssetKind.Car => 4,
        _ => 5,
    };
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
/// An asset account (including cash and bank accounts). Every trade amount and the start value are in <see cref="CostCurrency"/>; a currency account also
/// names the currency it holds. Home, car and other accounts hold one thing (a quantity of 1).
/// </summary>
public sealed record Asset
{
    public Asset(AssetId Id, string Name, AssetKind Kind, Currency? HeldCurrency, Currency CostCurrency, StartPosition? Start = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(Name);
        if (Kind.HoldsCurrency() != (HeldCurrency is not null))
        {
            throw new ArgumentException("A currency, cash or bank account needs the currency it holds; other kinds have none.", nameof(HeldCurrency));
        }

        if (Kind.IsBalance() && (Start is not null || CostCurrency != HeldCurrency))
        {
            throw new ArgumentException("A cash or bank account has no start position and costs in the currency it holds.", nameof(Start));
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
        Metal = null;
        IsLiquid = Kind.IsLiquidByDefault();
    }

    public AssetId Id { get; }

    public string Name { get; }

    public AssetKind Kind { get; }

    public Currency? HeldCurrency { get; }

    public Currency CostCurrency { get; }

    public StartPosition? Start { get; }

    /// <summary>What a metal account holds (24 karat gold in grams unless set); null for other kinds.</summary>
    public MetalSpec? Metal
    {
        get;
        init => field = value is not null && Kind != AssetKind.Metal
            ? throw new ArgumentException("Only a metal account has a metal.", nameof(Metal))
            : value ?? (Kind == AssetKind.Metal ? MetalSpec.GoldGram : null);
    }

    /// <summary>The family member who owns the account; null when it is shared by the household.</summary>
    public FamilyMemberId? Owner { get; init; }

    /// <summary>Quickly turned into cash; defaults by kind (<see cref="AssetKinds.IsLiquidByDefault"/>).</summary>
    public bool IsLiquid { get; init; }

    /// <summary>The day a cash or bank account was closed; other kinds close by selling everything.</summary>
    public DateOnly? CloseDate
    {
        get;
        init => field = value is not null && !Kind.IsBalance()
            ? throw new ArgumentException("Only a cash or bank account is closed by date.", nameof(CloseDate))
            : value;
    }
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
