using HomeCoffer.App.Formatting;
using HomeCoffer.Data;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Snapshots;

namespace HomeCoffer.App.ViewModels;

/// <summary>The household's main currency and valuation units: stored, or computed until the first save (reading writes nothing).</summary>
internal static class UnitSettings
{
    public static bool IsSaved(BudgetStore store) => store.MainCurrency is not null && store.ValuationUnits is not null;

    public static Currency Main(BudgetStore store) => store.MainCurrency ?? CurrencyCatalog.DefaultFor(CurrenciesInUse(store));

    public static IReadOnlyList<ValuationUnit> Units(BudgetStore store, Currency main) =>
        store.ValuationUnits ?? new[] { ValuationUnit.Of(main), ValuationUnit.Usd, ValuationUnit.GoldGram }.Distinct().ToArray();

    /// <summary>The weight unit metal units are shown in: stored, or the usual one for the main currency.</summary>
    public static WeightUnit Weight(BudgetStore store, Currency main) => store.MetalWeightUnit ?? WeightUnits.DefaultFor(main);

    /// <summary>How rates are shown and typed: stored, or the usual one for the main currency.</summary>
    public static RateDirection Direction(BudgetStore store, Currency main) => store.RateDirection ?? RateDirections.DefaultFor(main);

    /// <summary>The currencies of items, cards, personal debts, loans and asset accounts.</summary>
    public static IEnumerable<Currency> CurrenciesInUse(BudgetStore store) =>
        store.LoadItems().Select(i => i.Currency).Concat(store.LoadCards().Select(c => c.Currency))
            .Concat(store.LoadDebts().Select(d => d.Currency)).Concat(store.LoadLoans().Select(l => l.Currency))
            .Concat(store.LoadAssetStates().Select(s => s.Asset.CostCurrency));
}
