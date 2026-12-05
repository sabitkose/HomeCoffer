using System.Globalization;
using HomeCoffer.App.Resources;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Monetary;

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

    /// <summary>"30 g", "1,200 USD", "150 units"; home, car and other show the bare number.</summary>
    public static string Quantity(Asset asset, decimal quantity)
    {
        ArgumentNullException.ThrowIfNull(asset);
        return asset.Kind switch
        {
            AssetKind.Metal => DisplayText.Format(Strings.Asset_Grams, Number(quantity)),
            AssetKind.Currency => $"{Number(quantity)} {asset.HeldCurrency!.Value.Code}",
            AssetKind.Investment => DisplayText.Format(Strings.Asset_Units, Number(quantity)),
            _ => Number(quantity),
        };
    }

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
