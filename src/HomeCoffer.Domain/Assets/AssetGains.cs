using HomeCoffer.Domain.Monetary;

namespace HomeCoffer.Domain.Assets;

/// <summary>One account's gain or loss: the sales' realized result plus the open holding's unrealized one.</summary>
public sealed record AssetGain(string Name, Money Amount);

/// <summary>The gains of the accounts costing in one currency: their total and the best and worst account.</summary>
public sealed record GainSummary(Currency Currency, Money Total, AssetGain? Best, AssetGain? Worst);

public static class AssetGains
{
    /// <summary>
    /// Per cost currency, in order of first appearance: the total gain or loss, the account that gained most (only if it
    /// gained) and the one that lost most (only if it lost). An account counts once it has a sale, or a current value in
    /// its cost currency; accounts whose history breaks a rule are left out.
    /// </summary>
    public static IReadOnlyList<GainSummary> Summarize(IEnumerable<AssetState> states, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(states);
        var gains = new List<AssetGain>();
        foreach (var state in states)
        {
            if (state.Asset.Kind.IsBalance() || AssetLedger.Problem(state, today) is not null)
            {
                continue;
            }

            var position = AssetLedger.Position(state);
            if (position.Unrealized is null && !position.HasSale)
            {
                continue;
            }

            gains.Add(new AssetGain(state.Asset.Name, (position.Unrealized ?? Money.Zero(position.Cost.Currency)) + position.Realized));
        }

        return [.. gains.GroupBy(g => g.Amount.Currency).Select(group =>
        {
            var best = group.MaxBy(g => g.Amount.Amount);
            var worst = group.MinBy(g => g.Amount.Amount);
            return new GainSummary(group.Key, Money.Sum(group.Select(g => g.Amount), group.Key),
                best is { Amount.Amount: > 0 } ? best : null, worst is { Amount.Amount: < 0 } ? worst : null);
        })];
    }
}
