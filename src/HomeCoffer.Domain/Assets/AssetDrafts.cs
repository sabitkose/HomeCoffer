using HomeCoffer.Domain.Family;
using HomeCoffer.Domain.Monetary;

namespace HomeCoffer.Domain.Assets;

public enum AssetField
{
    Name,
    HeldCurrency,
    StartQuantity,
    StartValue,
    StartDate,
    Quantity,
    Amount,
    Date,
    Asset,
}

public readonly record struct AssetDraftError(AssetField Field, AssetProblem Problem);

/// <summary>The add / edit asset dialog as entered. The start position is all or nothing.</summary>
public sealed record AssetDraft
{
    public string Name { get; init; } = "";

    public AssetKind Kind { get; init; }

    /// <summary>Used for currency, cash and bank accounts.</summary>
    public Currency? HeldCurrency { get; init; }

    public Currency CostCurrency { get; init; }

    /// <summary>Used for metal accounts; 24 karat gold in grams when not set.</summary>
    public MetalSpec? Metal { get; init; }

    /// <summary>Null: shared by the household.</summary>
    public FamilyMemberId? Owner { get; init; }

    /// <summary>Null: the kind's default (<see cref="AssetKinds.IsLiquidByDefault"/>).</summary>
    public bool? IsLiquid { get; init; }

    /// <summary>Only used when the kind counts a quantity.</summary>
    public decimal? StartQuantity { get; init; }

    public decimal? StartValue { get; init; }

    public DateOnly? StartDate { get; init; }

    public static AssetDraft New(Currency costCurrency) => new() { CostCurrency = costCurrency };

    public static AssetDraft FromAsset(Asset asset)
    {
        ArgumentNullException.ThrowIfNull(asset);
        return new AssetDraft
        {
            Name = asset.Name,
            Kind = asset.Kind,
            HeldCurrency = asset.HeldCurrency,
            CostCurrency = asset.CostCurrency,
            Metal = asset.Metal,
            Owner = asset.Owner,
            IsLiquid = asset.IsLiquid,
            StartQuantity = asset.Kind.HasQuantity() ? asset.Start?.Quantity : null,
            StartValue = asset.Start?.Value,
            StartDate = asset.Start?.Date,
        };
    }

    /// <summary>A start field is filled: the start position is being entered (never for cash and bank accounts).</summary>
    public bool HasStart => !Kind.IsBalance()
        && ((Kind.HasQuantity() && StartQuantity is not null) || StartValue is not null || StartDate is not null);

    public IReadOnlyList<AssetDraftError> Validate(DateOnly today)
    {
        var errors = new List<AssetDraftError>();
        void Add(AssetField field, AssetProblem problem) => errors.Add(new(field, problem));

        if (string.IsNullOrWhiteSpace(Name))
        {
            Add(AssetField.Name, AssetProblem.Required);
        }

        if (Kind.HoldsCurrency() && HeldCurrency is null)
        {
            Add(AssetField.HeldCurrency, AssetProblem.Required);
        }

        if (!HasStart)
        {
            return errors;
        }

        if (Kind.HasQuantity())
        {
            if (StartQuantity is null)
            {
                Add(AssetField.StartQuantity, AssetProblem.Required);
            }
            else if (StartQuantity <= 0)
            {
                Add(AssetField.StartQuantity, AssetProblem.MustBePositive);
            }
        }

        if (StartValue is null)
        {
            Add(AssetField.StartValue, AssetProblem.Required);
        }
        else if (StartValue < 0)
        {
            Add(AssetField.StartValue, AssetProblem.Negative);
        }

        if (StartDate is null)
        {
            Add(AssetField.StartDate, AssetProblem.Required);
        }
        else if (StartDate > today)
        {
            Add(AssetField.StartDate, AssetProblem.InFuture);
        }

        return errors;
    }

    /// <exception cref="InvalidOperationException">The draft has errors (dates are not checked here).</exception>
    public Asset ToAsset(AssetId id)
    {
        var heldMissing = Kind.HoldsCurrency() && HeldCurrency is null;
        var startBroken = HasStart && ((Kind.HasQuantity() && StartQuantity is not > 0) || StartValue is not >= 0 || StartDate is null);
        if (string.IsNullOrWhiteSpace(Name) || heldMissing || startBroken)
        {
            throw new InvalidOperationException("The asset draft has errors.");
        }

        var liquid = IsLiquid ?? Kind.IsLiquidByDefault();
        if (Kind.IsBalance())
        {
            return new Asset(id, Name.Trim(), Kind, HeldCurrency, HeldCurrency!.Value) { Owner = Owner, IsLiquid = liquid };
        }

        var start = HasStart ? new StartPosition(Kind.HasQuantity() ? StartQuantity!.Value : 1m, StartValue!.Value, StartDate!.Value) : null;
        return new Asset(id, Name.Trim(), Kind, Kind == AssetKind.Currency ? HeldCurrency : null, CostCurrency, start)
        {
            Metal = Kind == AssetKind.Metal ? Metal : null,
            Owner = Owner,
            IsLiquid = liquid,
        };
    }
}

/// <summary>The purchase / sale dialog as entered.</summary>
public sealed record TradeDraft
{
    public TradeKind Kind { get; init; }

    /// <summary>The account counts a quantity; otherwise the quantity is 1 and not asked.</summary>
    public bool HasQuantity { get; init; } = true;

    public decimal? Quantity { get; init; }

    /// <summary>Paid or received, in the account's cost currency.</summary>
    public decimal? Amount { get; init; }

    public DateOnly? Date { get; init; }

    public IReadOnlyList<AssetDraftError> Validate(DateOnly today)
    {
        var errors = new List<AssetDraftError>();
        void Add(AssetField field, AssetProblem problem) => errors.Add(new(field, problem));

        if (HasQuantity)
        {
            if (Quantity is null)
            {
                Add(AssetField.Quantity, AssetProblem.Required);
            }
            else if (Quantity <= 0)
            {
                Add(AssetField.Quantity, AssetProblem.MustBePositive);
            }
        }

        if (Amount is null)
        {
            Add(AssetField.Amount, AssetProblem.Required);
        }
        else if (Amount <= 0)
        {
            Add(AssetField.Amount, AssetProblem.MustBePositive);
        }

        if (Date is null)
        {
            Add(AssetField.Date, AssetProblem.Required);
        }
        else if (Date > today)
        {
            Add(AssetField.Date, AssetProblem.InFuture);
        }

        return errors;
    }

    /// <exception cref="InvalidOperationException">The draft has errors (dates are not checked here).</exception>
    public AssetTrade ToTrade(Guid id, Asset asset)
    {
        ArgumentNullException.ThrowIfNull(asset);
        if ((HasQuantity && Quantity is not > 0) || Amount is not > 0 || Date is not { } date)
        {
            throw new InvalidOperationException("The trade draft has errors.");
        }

        return new AssetTrade(id, asset.Id, Kind, date, HasQuantity ? Quantity!.Value : 1m, new Money(Amount.Value, asset.CostCurrency));
    }
}

/// <summary>The update value dialog as entered.</summary>
public sealed record ValueDraft
{
    public decimal? Amount { get; init; }

    public Currency Currency { get; init; }

    public DateOnly? Date { get; init; }

    public IReadOnlyList<AssetDraftError> Validate(DateOnly today)
    {
        var errors = new List<AssetDraftError>();
        void Add(AssetField field, AssetProblem problem) => errors.Add(new(field, problem));

        if (Amount is null)
        {
            Add(AssetField.Amount, AssetProblem.Required);
        }
        else if (Amount < 0)
        {
            Add(AssetField.Amount, AssetProblem.Negative);
        }

        if (Date is null)
        {
            Add(AssetField.Date, AssetProblem.Required);
        }
        else if (Date > today)
        {
            Add(AssetField.Date, AssetProblem.InFuture);
        }

        return errors;
    }

    /// <exception cref="InvalidOperationException">The draft has errors (dates are not checked here).</exception>
    public AssetValue ToValue(Guid id, AssetId asset)
    {
        if (Amount is not >= 0 || Date is not { } date)
        {
            throw new InvalidOperationException("The value draft has errors.");
        }

        return new AssetValue(id, asset, date, new Money(Amount.Value, Currency));
    }
}
