using System.Globalization;
using HomeCoffer.App.Resources;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Snapshots;

namespace HomeCoffer.App.Formatting;

/// <summary>Display text for asset accounts: kinds, quantities with their unit, results and trade lines.</summary>
public static class AssetText
{
    public static string Kind(AssetKind kind) => kind switch
    {
        AssetKind.Cash => Strings.AssetKind_Cash,
        AssetKind.BankAccount => Strings.AssetKind_BankAccount,
        AssetKind.Metal => Strings.AssetKind_Metal,
        AssetKind.Currency => Strings.AssetKind_Currency,
        AssetKind.Investment => Strings.AssetKind_Investment,
        AssetKind.Home => Strings.AssetKind_Home,
        AssetKind.Car => Strings.AssetKind_Car,
        _ => Strings.AssetKind_Other,
    };

    /// <summary>The heading of the kind's group on the Assets screen; home and car share one.</summary>
    public static string Group(AssetKind kind) => kind switch
    {
        AssetKind.Cash or AssetKind.BankAccount => Strings.AssetGroup_CashAndBank,
        AssetKind.Metal => Strings.AssetGroup_Metals,
        AssetKind.Currency => Strings.AssetGroup_Currency,
        AssetKind.Investment => Strings.AssetGroup_Investments,
        AssetKind.Home or AssetKind.Car => Strings.AssetGroup_HomeAndCar,
        _ => Strings.AssetGroup_Other,
    };

    /// <summary>A quantity, grouped, with every significant decimal and no trailing zeros (30,5 or 1.200 or 0,00012).</summary>
    public static string Number(decimal value) => value.ToString("#,0.############################", CultureInfo.CurrentCulture);

    private static string Count(decimal quantity) => DisplayText.Hideable(quantity, Number(quantity));

    /// <summary>"30 g", "10 oz silver", "5 × Quarter", "1,200 USD", "150 units"; home, car and other show the bare number.</summary>
    public static string Quantity(Asset asset, decimal quantity)
    {
        ArgumentNullException.ThrowIfNull(asset);
        return asset.Kind switch
        {
            AssetKind.Metal => MetalQuantity(asset.Metal!, quantity),
            AssetKind.Currency => $"{Count(quantity)} {asset.HeldCurrency!.Value.Code}",
            AssetKind.Investment => DisplayText.Format(Strings.Asset_Units, Count(quantity)),
            _ => Count(quantity),
        };
    }

    /// <summary>What a metal account's quantity is counted in: "g", "oz silver" or "Quarter"; empty for other kinds.</summary>
    public static string QuantityUnit(Asset asset)
    {
        ArgumentNullException.ThrowIfNull(asset);
        return asset.Metal switch
        {
            null => "",
            { Form: var form } when form.IsCoin() => Form(asset.Metal),
            { Metal: Metal.Gold } metal => Weight(metal.Weight!.Value),
            var metal => DisplayText.Format(Strings.Unit_Metal, Weight(metal.Weight!.Value), MetalName(metal.Metal)),
        };
    }

    private static string MetalQuantity(MetalSpec metal, decimal quantity) => metal switch
    {
        { Form: var form } when form.IsCoin() => DisplayText.Format(Strings.Asset_Coins, Count(quantity), Form(metal)),
        { Metal: Metal.Gold } => DisplayText.Format(Strings.Asset_Weight, Count(quantity), Weight(metal.Weight!.Value)),
        _ => DisplayText.Format(Strings.Asset_WeightOfMetal, Count(quantity), Weight(metal.Weight!.Value), MetalName(metal.Metal)),
    };

    /// <summary>"gold", "silver": the metal inside a unit's name.</summary>
    public static string MetalName(Metal metal) => metal switch
    {
        Metal.Silver => Strings.Metal_Silver,
        Metal.Platinum => Strings.Metal_Platinum,
        Metal.Palladium => Strings.Metal_Palladium,
        _ => Strings.Metal_Gold,
    };

    /// <summary>"Gold", "Silver": the metal on its own, as offered in a list.</summary>
    public static string MetalChoice(Metal metal) => metal switch
    {
        Metal.Silver => Strings.MetalChoice_Silver,
        Metal.Platinum => Strings.MetalChoice_Platinum,
        Metal.Palladium => Strings.MetalChoice_Palladium,
        _ => Strings.MetalChoice_Gold,
    };

    /// <summary>"g", "oz", "tola".</summary>
    public static string Weight(WeightUnit unit) => unit switch
    {
        WeightUnit.TroyOunce => Strings.Weight_TroyOunce,
        WeightUnit.Tola => Strings.Weight_Tola,
        _ => Strings.Weight_Gram,
    };

    /// <summary>"Gram", "Troy ounce", "Tola", as offered in a list.</summary>
    public static string DirectionChoice(RateDirection direction) => direction == RateDirection.InUsd
        ? Strings.RateDirection_InUsd
        : Strings.RateDirection_InMain;

    public static string WeightChoice(WeightUnit unit) => unit switch
    {
        WeightUnit.TroyOunce => Strings.WeightChoice_TroyOunce,
        WeightUnit.Tola => Strings.WeightChoice_Tola,
        _ => Strings.WeightChoice_Gram,
    };

    /// <summary>"24 karat" for pure gold, "Pure" for other metals, "22 karat", "Custom", "Quarter"…</summary>
    public static string Form(MetalSpec metal)
    {
        ArgumentNullException.ThrowIfNull(metal);
        return Form(metal.Metal, metal.Form);
    }

    public static string Form(Metal metal, MetalForm form) => form switch
    {
        MetalForm.Pure => metal == Metal.Gold ? Strings.MetalForm_Pure24 : Strings.MetalForm_Pure,
        MetalForm.Karat22 => Strings.MetalForm_Karat22,
        MetalForm.Karat18 => Strings.MetalForm_Karat18,
        MetalForm.Karat14 => Strings.MetalForm_Karat14,
        MetalForm.Custom => Strings.MetalForm_Custom,
        MetalForm.Quarter => Strings.MetalForm_Quarter,
        MetalForm.Half => Strings.MetalForm_Half,
        MetalForm.Full => Strings.MetalForm_Full,
        MetalForm.Ata => Strings.MetalForm_Ata,
        MetalForm.Sovereign => Strings.MetalForm_Sovereign,
        _ => Strings.MetalForm_HalfSovereign,
    };

    /// <summary>A profit or loss: "+3,000 TRY", "-3,000 TRY", "0 TRY".</summary>
    public static string WithSign(Money money) => (money.Amount > 0 ? "+" : "") + DisplayText.AmountWithCurrency(money);

    /// <summary>"05.03.2026 · Purchase · 10 g · 20,000 TRY"; without the quantity for home, car and other.</summary>
    public static string Trade(Asset asset, AssetTrade trade)
    {
        ArgumentNullException.ThrowIfNull(asset);
        ArgumentNullException.ThrowIfNull(trade);
        var kind = trade.Kind == TradeKind.Buy ? Strings.Trade_Buy : Strings.Trade_Sell;
        var quantity = asset.Kind.HasQuantity() ? $" · {Quantity(asset, trade.Quantity)}" : "";
        return $"{DisplayText.Date(trade.Date)} · {kind}{quantity} · {DisplayText.AmountWithCurrency(trade.Amount)}";
    }

    /// <summary>"01.05.2026 · 90,000 TRY".</summary>
    public static string Value(AssetValue value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return $"{DisplayText.Date(value.Date)} · {DisplayText.AmountWithCurrency(value.Amount)}";
    }
}
