using HomeCoffer.Domain.Assets;
using static HomeCoffer.Domain.Tests.Tracking.TrackingFixture;
using CurrencyCode = HomeCoffer.Domain.Monetary.Currency;
using MoneyValue = HomeCoffer.Domain.Monetary.Money;

namespace HomeCoffer.Domain.Tests.Assets;

/// <summary>Asset accounts that cost in TRY, on a fixed today: 10 June 2026.</summary>
internal static class AssetFixture
{
    public static readonly DateOnly Today = D(2026, 6, 10);

    public static Asset Gold(StartPosition? start = null) => new(AssetId.New(), "Gold", AssetKind.Metal, null, Try, start);

    public static Asset Car(StartPosition? start = null) => new(AssetId.New(), "Car", AssetKind.Car, null, Try, start);

    public static Asset DollarAccount(StartPosition? start = null) => new(AssetId.New(), "Dollar account", AssetKind.Currency, Usd, Try, start);

    public static Asset Wallet() => new(AssetId.New(), "Wallet", AssetKind.Cash, Try, Try);

    public static Asset Bank() => new(AssetId.New(), "Bank account", AssetKind.BankAccount, Try, Try);

    public static AssetTrade Buy(Asset asset, DateOnly date, decimal quantity, decimal amount) =>
        new(Guid.NewGuid(), asset.Id, TradeKind.Buy, date, quantity, new MoneyValue(amount, asset.CostCurrency));

    public static AssetTrade Sell(Asset asset, DateOnly date, decimal quantity, decimal amount) =>
        new(Guid.NewGuid(), asset.Id, TradeKind.Sell, date, quantity, new MoneyValue(amount, asset.CostCurrency));

    public static AssetValue Value(Asset asset, DateOnly date, decimal amount, CurrencyCode? currency = null) =>
        new(Guid.NewGuid(), asset.Id, date, new MoneyValue(amount, currency ?? asset.CostCurrency));

    public static AssetState State(Asset asset, params AssetTrade[] trades) => AssetState.Of(asset, trades, []);

    public static AssetState State(Asset asset, IEnumerable<AssetTrade> trades, IEnumerable<AssetValue> values) =>
        AssetState.Of(asset, trades, values);
}
