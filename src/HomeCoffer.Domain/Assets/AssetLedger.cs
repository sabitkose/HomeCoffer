using HomeCoffer.Domain.Monetary;

namespace HomeCoffer.Domain.Assets;

public enum AssetProblem
{
    Required,
    MustBePositive,
    Negative,

    /// <summary>Dated after today.</summary>
    InFuture,

    /// <summary>Dated before the account's start (its start position, or else its first trade).</summary>
    BeforeStart,

    /// <summary>A value record on an account with neither a start position nor a trade.</summary>
    NoHoldings,

    /// <summary>A sale above the quantity held at that point.</summary>
    Oversold,

    /// <summary>A home, car or other asset bought while it is held.</summary>
    AlreadyHeld,

    /// <summary>A trade, or a value dated after the close, once everything was sold.</summary>
    AfterClose,

    /// <summary>The kind, held currency or cost currency changes after a trade.</summary>
    Locked,

    /// <summary>The account has trades, so it cannot be deleted.</summary>
    HasTrades,

    /// <summary>A purchase, sale, start position or value record on a cash or bank account.</summary>
    NotTraded,

    /// <summary>A snapshot counts the account: it cannot be deleted and its kind and currency cannot change.</summary>
    Counted,

    /// <summary>The change would leave a snapshot counting the account on a day it had not started or was already closed.</summary>
    Invalidates,

    /// <summary>A cash or bank account would close on or before a snapshot that counts it.</summary>
    CloseBeforeSnapshot,
}

/// <summary>An asset account with its trades and value records.</summary>
public sealed record AssetState
{
    private AssetState(Asset asset, IReadOnlyList<AssetTrade> trades, IReadOnlyList<AssetValue> values)
    {
        Asset = asset;
        Trades = trades;
        Values = values;
    }

    public Asset Asset { get; }

    /// <summary>By date; on the same date purchases come before sales, otherwise the given order is kept.</summary>
    public IReadOnlyList<AssetTrade> Trades { get; }

    /// <summary>By date, in the given order on the same date; the last one is the current value.</summary>
    public IReadOnlyList<AssetValue> Values { get; }

    public bool HasTrades => Trades.Count > 0;

    /// <summary>Builds the state from rows in stored order; rows of other accounts are ignored.</summary>
    /// <exception cref="ArgumentException">
    /// A trade is not in the cost currency, or a home, car or other trade has a quantity other than 1.
    /// </exception>
    public static AssetState Of(Asset asset, IEnumerable<AssetTrade> trades, IEnumerable<AssetValue> values)
    {
        ArgumentNullException.ThrowIfNull(asset);
        ArgumentNullException.ThrowIfNull(trades);
        ArgumentNullException.ThrowIfNull(values);
        var ownTrades = trades.Where(t => t.Asset == asset.Id).OrderBy(t => t.Date).ThenBy(t => t.Kind).ToArray(); // OrderBy is stable; Kind order relies on TradeKind.Buy before Sell
        if (ownTrades.Any(t => t.Amount.Currency != asset.CostCurrency))
        {
            throw new ArgumentException($"Every trade of '{asset.Name}' is in {asset.CostCurrency}.", nameof(trades));
        }

        if (!asset.Kind.HasQuantity() && ownTrades.Any(t => t.Quantity != 1))
        {
            throw new ArgumentException($"'{asset.Name}' is one thing: its trades have a quantity of 1.", nameof(trades));
        }

        return new AssetState(asset, ownTrades, values.Where(v => v.Asset == asset.Id).OrderBy(v => v.Date).ToArray());
    }
}

/// <summary>An account's holdings by the average cost method; amounts in its cost currency except the current value.</summary>
public sealed record AssetPosition(decimal Quantity, Money Cost, Money Realized, bool HasSale, DateOnly? Start, DateOnly? ClosedOn,
    AssetValue? CurrentValue)
{
    public bool IsClosed => ClosedOn is not null;

    /// <summary>Cost ÷ quantity; null when nothing is held.</summary>
    public Money? AverageCost => Quantity > 0 ? new Money(Cost.Amount / Quantity, Cost.Currency) : null;

    /// <summary>Current value − remaining cost, only when the value is in the cost currency (there are no rates).</summary>
    public Money? Unrealized =>
        !IsClosed && CurrentValue is { } value && value.Amount.Currency == Cost.Currency ? value.Amount - Cost : null;

    /// <summary>What the account adds to the total: its current value, or its remaining cost without one.</summary>
    public Money Worth => CurrentValue?.Amount ?? Cost;
}

public static class AssetLedger
{
    /// <summary>
    /// Applies the start position and the trades in order: purchases add to the cost, sales remove their share of it.
    /// Callers must check <see cref="Problem"/> first: an oversold history is clamped to 0 here, not reported.
    /// </summary>
    public static AssetPosition Position(AssetState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var asset = state.Asset;
        var quantity = asset.Start?.Quantity ?? 0m;
        var cost = asset.Start?.Value ?? 0m;
        var realized = 0m;
        var hasSale = false;
        DateOnly? closedOn = null;
        foreach (var trade in state.Trades)
        {
            if (trade.Kind == TradeKind.Buy)
            {
                quantity += trade.Quantity;
                cost += trade.Amount.Amount;
                closedOn = null;
                continue;
            }

            var removed = trade.Quantity >= quantity ? cost : cost * trade.Quantity / quantity;
            quantity = Math.Max(0m, quantity - trade.Quantity);
            cost -= removed;
            realized += trade.Amount.Amount - removed;
            hasSale = true;
            if (quantity == 0)
            {
                closedOn = trade.Date;
            }
        }

        if (asset.Kind.IsBalance())
        {
            closedOn = asset.CloseDate;
        }

        var currency = asset.CostCurrency;
        return new AssetPosition(quantity, new Money(cost, currency), new Money(realized, currency), hasSale, StartOf(state), closedOn,
            state.Values.Count > 0 ? state.Values[^1] : null);
    }

    /// <summary>The first rule the account's history breaks, or null when it is valid.</summary>
    public static AssetProblem? Problem(AssetState state, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(state);
        var asset = state.Asset;
        if (asset.Kind.IsBalance())
        {
            if (state.Trades.Count > 0 || state.Values.Count > 0)
            {
                return AssetProblem.NotTraded;
            }

            return asset.CloseDate > today ? AssetProblem.InFuture : null;
        }

        if (asset.Start?.Date > today || state.Trades.Any(t => t.Date > today) || state.Values.Any(v => v.Date > today))
        {
            return AssetProblem.InFuture;
        }

        if (StartOf(state) is not { } start)
        {
            return state.Values.Count > 0 ? AssetProblem.NoHoldings : null;
        }

        if (state.Trades.Any(t => t.Date < start) || state.Values.Any(v => v.Date < start))
        {
            return AssetProblem.BeforeStart;
        }

        var quantity = asset.Start?.Quantity ?? 0m;
        DateOnly? closedOn = null;
        foreach (var trade in state.Trades)
        {
            if (closedOn is not null)
            {
                return AssetProblem.AfterClose;
            }

            if (trade.Kind == TradeKind.Buy)
            {
                if (!asset.Kind.HasQuantity() && quantity > 0)
                {
                    return AssetProblem.AlreadyHeld;
                }

                quantity += trade.Quantity;
                continue;
            }

            if (trade.Quantity > quantity)
            {
                return AssetProblem.Oversold;
            }

            quantity -= trade.Quantity;
            if (quantity == 0)
            {
                closedOn = trade.Date;
            }
        }

        return closedOn is { } closed && state.Values.Any(v => v.Date > closed) ? AssetProblem.AfterClose : null;
    }

    /// <summary>The worth of the open, started accounts added up per currency, in order of first appearance.</summary>
    public static IReadOnlyList<Money> Totals(IEnumerable<AssetPosition> positions) => Totals(positions, []);

    /// <summary>Like <see cref="Totals(IEnumerable{AssetPosition})"/>, plus the balances of open cash and bank accounts.</summary>
    public static IReadOnlyList<Money> Totals(IEnumerable<AssetPosition> positions, IEnumerable<Money> balances)
    {
        ArgumentNullException.ThrowIfNull(positions);
        ArgumentNullException.ThrowIfNull(balances);
        return positions.Where(p => !p.IsClosed && p.Start is not null)
            .Select(p => p.Worth)
            .Concat(balances)
            .GroupBy(m => m.Currency)
            .Select(g => Money.Sum(g, g.Key))
            .ToArray();
    }

    /// <summary>The start position's date, or else the first trade's date; null when the account has neither.</summary>
    private static DateOnly? StartOf(AssetState state) =>
        state.Asset.Start?.Date ?? (state.Trades.Count > 0 ? state.Trades[0].Date : null);
}
