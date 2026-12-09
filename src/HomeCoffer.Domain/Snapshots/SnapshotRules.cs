using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Monetary;

namespace HomeCoffer.Domain.Snapshots;

public enum Subtotal
{
    MoneyAssets,
    Investments,
    Valuables,
    Receivables,
}

/// <summary>A metal or currency account counted differently from what its trades hold on the snapshot date.</summary>
public sealed record QuantityWarning(AssetId Account, decimal Counted, decimal Held);

/// <summary>Which accounts a snapshot counts, in which unit, and how snapshot figures feed the account boxes.</summary>
public static class SnapshotRules
{
    public static Subtotal SubtotalOf(AssetKind kind) => kind switch
    {
        AssetKind.Cash or AssetKind.BankAccount or AssetKind.Currency or AssetKind.Metal => Subtotal.MoneyAssets,
        AssetKind.Investment => Subtotal.Investments,
        _ => Subtotal.Valuables,
    };

    /// <summary>Grams of the pure metal for a metal, the held currency for currency, cash and bank accounts, else the line's currency.</summary>
    public static ValuationUnit UnitOf(Asset asset, SnapshotAccountLine line)
    {
        ArgumentNullException.ThrowIfNull(asset);
        ArgumentNullException.ThrowIfNull(line);
        if (asset.Metal is { } metal)
        {
            return ValuationUnit.MetalGram(metal.Metal);
        }

        return ValuationUnit.Of(asset.Kind.HoldsCurrency() ? asset.HeldCurrency!.Value : line.Currency ?? asset.CostCurrency);
    }

    /// <summary>The line's figure in <see cref="UnitOf"/>: a metal's quantity (in the account's unit) as grams of pure metal, else the amount.</summary>
    public static decimal Worth(Asset asset, SnapshotAccountLine line)
    {
        ArgumentNullException.ThrowIfNull(asset);
        ArgumentNullException.ThrowIfNull(line);
        return asset.Metal is { } metal ? line.Amount * metal.PureGrams : line.Amount;
    }

    /// <summary>
    /// Cash and bank: not closed on or before <paramref name="date"/>. Others: started (start position or first trade) on
    /// or before it and not sold off on or before it.
    /// </summary>
    public static bool IsEligible(AssetState state, DateOnly date)
    {
        ArgumentNullException.ThrowIfNull(state);
        var asset = state.Asset;
        if (asset.Kind.IsBalance())
        {
            return asset.CloseDate is not { } closed || closed > date;
        }

        var position = AssetLedger.Position(state);
        return position.Start is { } start && start <= date && (position.ClosedOn is not { } closedOn || closedOn > date);
    }

    /// <summary>The account with only what is dated on or before <paramref name="date"/>: start position, trades, values.</summary>
    public static AssetState AsOf(AssetState state, DateOnly date)
    {
        ArgumentNullException.ThrowIfNull(state);
        var asset = state.Asset;
        var kept = asset.Start is { } start && start.Date > date
            ? new Asset(asset.Id, asset.Name, asset.Kind, asset.HeldCurrency, asset.CostCurrency) { Metal = asset.Metal }
            : asset;
        return AssetState.Of(kept, state.Trades.Where(t => t.Date <= date), state.Values.Where(v => v.Date <= date));
    }

    /// <summary>The quantity held by the start position and the trades dated on or before <paramref name="date"/>.</summary>
    public static decimal QuantityOn(AssetState state, DateOnly date) => AssetLedger.Position(AsOf(state, date)).Quantity;

    /// <summary>The units the figures and lines are in, in order of first use (USD included when used).</summary>
    public static IReadOnlyList<ValuationUnit> FigureUnits(IReadOnlyDictionary<AssetId, Asset> assets, IEnumerable<SnapshotAccountLine> accounts,
        IEnumerable<SnapshotDebtLine> lines)
    {
        ArgumentNullException.ThrowIfNull(assets);
        ArgumentNullException.ThrowIfNull(accounts);
        ArgumentNullException.ThrowIfNull(lines);
        return accounts.Select(l => UnitOf(assets[l.Account], l))
            .Concat(lines.Select(l => ValuationUnit.Of(l.Amount.Currency)))
            .Distinct()
            .ToArray();
    }

    /// <summary>
    /// The units the snapshot dialog asks a rate for: the valuation units, then the figure units, then USD and the main
    /// currency, without the unit rates are shown against (the main currency, or USD when shown in dollars): its rate
    /// follows from the others.
    /// </summary>
    public static IReadOnlyList<ValuationUnit> ShownUnits(ValuationUnit main, IEnumerable<ValuationUnit> valuationUnits,
        IEnumerable<ValuationUnit> figureUnits, RateDirection direction = RateDirection.InMain)
    {
        ArgumentNullException.ThrowIfNull(valuationUnits);
        ArgumentNullException.ThrowIfNull(figureUnits);
        var baseUnit = direction.Base(main);
        return valuationUnits.Concat(figureUnits).Append(ValuationUnit.Usd).Append(main).Distinct()
            .Where(u => u != baseUnit)
            .ToArray();
    }

    /// <summary>
    /// A valued account's snapshot figures as value records (dated as the snapshot, with its id), so the latest of value
    /// records and snapshots is the current value. Other kinds give none.
    /// </summary>
    public static IReadOnlyList<AssetValue> ValuesOf(Asset asset, IEnumerable<Snapshot> snapshots)
    {
        ArgumentNullException.ThrowIfNull(asset);
        ArgumentNullException.ThrowIfNull(snapshots);
        if (!asset.Kind.IsValued())
        {
            return [];
        }

        return snapshots
            .SelectMany(s => s.Accounts.Where(l => l.Account == asset.Id)
                .Select(l => new AssetValue(s.Id.Value, asset.Id, s.Date, new Money(l.Amount, l.Currency ?? asset.CostCurrency))))
            .ToArray();
    }

    /// <summary>A cash or bank account's balance in the latest snapshot that counts it; null otherwise.</summary>
    public static (Money Balance, DateOnly Date)? LatestBalance(Asset asset, IEnumerable<Snapshot> snapshots)
    {
        ArgumentNullException.ThrowIfNull(asset);
        ArgumentNullException.ThrowIfNull(snapshots);
        if (!asset.Kind.IsBalance())
        {
            return null;
        }

        foreach (var snapshot in snapshots.OrderByDescending(s => s.Date))
        {
            if (snapshot.Accounts.FirstOrDefault(l => l.Account == asset.Id) is { } line)
            {
                return (new Money(line.Amount, asset.HeldCurrency!.Value), snapshot.Date);
            }
        }

        return null;
    }

    /// <summary>Metal and currency figures that differ from the quantity held by trades on <paramref name="date"/>.</summary>
    public static IReadOnlyList<QuantityWarning> Warnings(DateOnly date, IEnumerable<SnapshotAccountLine> accounts,
        IReadOnlyDictionary<AssetId, AssetState> states)
    {
        ArgumentNullException.ThrowIfNull(accounts);
        ArgumentNullException.ThrowIfNull(states);
        return accounts
            .Where(l => states[l.Account].Asset.Kind is AssetKind.Metal or AssetKind.Currency)
            .Select(l => new QuantityWarning(l.Account, l.Amount, QuantityOn(states[l.Account], date)))
            .Where(w => w.Counted != w.Held)
            .ToArray();
    }
}
