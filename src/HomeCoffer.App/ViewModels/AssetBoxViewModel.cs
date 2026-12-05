using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Monetary;

namespace HomeCoffer.App.ViewModels;

/// <summary>The open accounts of one kind group on the Assets screen.</summary>
public sealed record AssetGroupViewModel(string Title, IReadOnlyList<AssetBoxViewModel> Boxes);

/// <summary>One open asset account: holdings, value, cost and results.</summary>
public sealed class AssetBoxViewModel
{
    public AssetBoxViewModel(AssetState state, AssetPosition position, (Money Balance, DateOnly Date)? balance, AssetsViewModel screen)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(position);
        ArgumentNullException.ThrowIfNull(screen);
        var asset = state.Asset;
        IsBalance = asset.Kind.IsBalance();
        var counted = asset.Kind.HasQuantity();
        Id = asset.Id;
        Kind = asset.Kind;
        Name = asset.Name;
        QuantityText = counted ? AssetText.Quantity(asset, position.Quantity) : null;
        ValueText = IsBalance
            ? balance is { } b
                ? DisplayText.Format(Strings.Asset_Balance, DisplayText.AmountWithCurrency(b.Balance), DisplayText.Date(b.Date))
                : Strings.Asset_NotCounted
            : position.CurrentValue is { } value
                ? DisplayText.Format(Strings.Asset_Value, DisplayText.AmountWithCurrency(value.Amount), DisplayText.Date(value.Date))
                : Strings.Asset_NoValue;
        AverageCostText = counted && position.AverageCost is { } average
            ? DisplayText.Format(Strings.Asset_AverageCost, DisplayText.AmountWithCurrency(average))
            : null;
        CostText = IsBalance ? null : DisplayText.Format(Strings.Asset_Cost, DisplayText.AmountWithCurrency(position.Cost));
        UnrealizedText = position.Unrealized is { } unrealized ? DisplayText.Format(Strings.Asset_Unrealized, AssetText.WithSign(unrealized)) : null;
        RealizedText = position.HasSale ? DisplayText.Format(Strings.Asset_Realized, AssetText.WithSign(position.Realized)) : null;
        StartText = asset.Start is { } start
            ? DisplayText.Format(Strings.Asset_StartCost, DisplayText.AmountWithCurrency(new Money(start.Value, asset.CostCurrency)),
                DisplayText.Date(start.Date))
            : null;
        EditCommand = new RelayCommand(() => screen.EditAsset(asset.Id));
        EditLabel = DisplayText.Format(Strings.Asset_EditLabel, asset.Name);
        CloseCommand = new RelayCommand(() => screen.CloseAsset(asset.Id));
        CloseLabel = DisplayText.Format(Strings.Loan_ActionLabel, Strings.Asset_Close, asset.Name);
        CanBuy = counted || position.Quantity == 0;
        CanSell = position.Quantity > 0;
        CanUpdateValue = position.Start is not null;
        AddPurchaseCommand = new RelayCommand(() => screen.AddPurchase(asset.Id));
        AddSaleCommand = new RelayCommand(() => screen.AddSale(asset.Id));
        UpdateValueCommand = new RelayCommand(() => screen.UpdateValue(asset.Id));
        AddPurchaseLabel = DisplayText.Format(Strings.Loan_ActionLabel, Strings.Asset_AddPurchase, asset.Name);
        AddSaleLabel = DisplayText.Format(Strings.Loan_ActionLabel, Strings.Asset_AddSale, asset.Name);
        UpdateValueLabel = DisplayText.Format(Strings.Loan_ActionLabel, Strings.Asset_UpdateValue, asset.Name);
    }

    public AssetId Id { get; }

    /// <summary>A cash or bank account: a balance, Edit and Close, no trades.</summary>
    public bool IsBalance { get; }

    public bool IsTraded => !IsBalance;

    public IRelayCommand CloseCommand { get; }

    public string CloseLabel { get; }

    public AssetKind Kind { get; }

    public string Name { get; }

    /// <summary>"25 g"; null for home, car and other.</summary>
    public string? QuantityText { get; }

    /// <summary>"Value: 90,000 TRY (01.05.2026)" or "No value entered".</summary>
    public string ValueText { get; }

    public string? AverageCostText { get; }

    public string? CostText { get; }

    public string? UnrealizedText { get; }

    /// <summary>Shown once the account has a sale.</summary>
    public string? RealizedText { get; }

    /// <summary>"Cost: 60,000 TRY (01.06.2025)" when the account has a start position.</summary>
    public string? StartText { get; }

    public IRelayCommand EditCommand { get; }

    public string EditLabel { get; }

    /// <summary>A purchase can be entered: always for counted assets, for home, car and other only while none is held.</summary>
    public bool CanBuy { get; }

    /// <summary>Something is held, so a sale can be entered.</summary>
    public bool CanSell { get; }

    /// <summary>The account has started (a start position or a purchase), so it can have a value.</summary>
    public bool CanUpdateValue { get; }

    public IRelayCommand AddPurchaseCommand { get; }

    public IRelayCommand AddSaleCommand { get; }

    public IRelayCommand UpdateValueCommand { get; }

    public string AddPurchaseLabel { get; }

    public string AddSaleLabel { get; }

    public string UpdateValueLabel { get; }
}

/// <summary>One sold-off or closed account in the collapsed "Closed assets" list.</summary>
public sealed class ClosedAssetRowViewModel
{
    public ClosedAssetRowViewModel(AssetState state, AssetPosition position, AssetsViewModel screen)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(position);
        ArgumentNullException.ThrowIfNull(screen);
        var closedOn = position.ClosedOn ?? throw new ArgumentException("The asset is not closed.", nameof(position));
        Id = state.Asset.Id;
        Name = state.Asset.Name;
        Text = state.Asset.Kind.IsBalance()
            ? DisplayText.Format(Strings.Asset_ClosedOn, DisplayText.Date(closedOn))
            : DisplayText.Format(Strings.Asset_Closed, DisplayText.Date(closedOn), AssetText.WithSign(position.Realized));
        var id = state.Asset.Id;
        EditCommand = new RelayCommand(() => screen.EditAsset(id));
        EditLabel = DisplayText.Format(Strings.Asset_EditLabel, state.Asset.Name);
    }

    public AssetId Id { get; }

    public string Name { get; }

    /// <summary>"Sold off on 10.05.2026 · realized +17,500 TRY".</summary>
    public string Text { get; }

    public IRelayCommand EditCommand { get; }

    public string EditLabel { get; }
}
