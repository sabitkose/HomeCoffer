using HomeCoffer.Domain.Assets;

namespace HomeCoffer.Domain.Snapshots;

/// <summary>What a new snapshot starts with, so the user only corrects what changed.</summary>
public static class SnapshotPrefill
{
    /// <summary>
    /// The figure of the latest snapshot before <paramref name="date"/> that counts the account. Never counted: metal and
    /// currency start from the quantity held on the date, valued kinds from their worth then (latest value record, else
    /// remaining cost), cash and bank from nothing (null).
    /// </summary>
    public static SnapshotAccountLine? Account(AssetState state, DateOnly date, IEnumerable<Snapshot> snapshots)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(snapshots);
        var asset = state.Asset;
        var previous = snapshots.Where(s => s.Date < date)
            .OrderByDescending(s => s.Date)
            .Select(s => s.Accounts.FirstOrDefault(l => l.Account == asset.Id))
            .FirstOrDefault(l => l is not null);
        if (previous is not null)
        {
            return previous;
        }

        if (asset.Kind.IsBalance())
        {
            return null;
        }

        var position = AssetLedger.Position(SnapshotRules.AsOf(state, date));
        if (!asset.Kind.IsValued())
        {
            return new SnapshotAccountLine(asset.Id, position.Quantity);
        }

        var worth = position.Worth;
        return new SnapshotAccountLine(asset.Id, worth.Amount, worth.Currency);
    }

    /// <summary>USD per unit, each from the latest snapshot before <paramref name="date"/> that has a rate for it.</summary>
    public static IReadOnlyDictionary<ValuationUnit, decimal> Rates(DateOnly date, IEnumerable<Snapshot> snapshots)
    {
        ArgumentNullException.ThrowIfNull(snapshots);
        var rates = new Dictionary<ValuationUnit, decimal>();
        foreach (var snapshot in snapshots.Where(s => s.Date < date).OrderBy(s => s.Date))
        {
            foreach (var (unit, rate) in snapshot.Rates.UsdPerUnit)
            {
                rates[unit] = rate;
            }
        }

        return rates;
    }
}
