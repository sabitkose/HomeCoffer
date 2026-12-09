using System.Globalization;
using HomeCoffer.App.Resources;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Snapshots;

namespace HomeCoffer.App.Formatting;

/// <summary>Display text for a snapshot's change history: one entry per saved version, newest first.</summary>
public static class SnapshotHistoryText
{
    public static IReadOnlyList<string> Entries(IReadOnlyList<SnapshotRevision> revisions, IReadOnlyDictionary<AssetId, Asset> assets,
        ValuationUnit main, WeightUnit weight = WeightUnit.Gram)
    {
        ArgumentNullException.ThrowIfNull(revisions);
        ArgumentNullException.ThrowIfNull(assets);
        var entries = new List<string>();
        for (var i = revisions.Count - 1; i >= 0; i--)
        {
            var when = revisions[i].At.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);
            if (i == 0)
            {
                entries.Add(DisplayText.Format(Strings.History_Created, when));
                continue;
            }

            var before = revisions[i - 1].Snapshot;
            var after = revisions[i].Snapshot;
            var changes = SnapshotHistory.Diff(before, after).Select(c => Change(c, before, after, assets, main, weight)).ToArray();
            entries.Add(changes.Length == 0
                ? DisplayText.Format(Strings.History_Saved, when)
                : DisplayText.Format(Strings.History_Changed, when, string.Join("; ", changes)));
        }

        return entries;
    }

    private static string Change(SnapshotChange change, Snapshot before, Snapshot after, IReadOnlyDictionary<AssetId, Asset> assets,
        ValuationUnit main, WeightUnit weight) => change.Kind switch
    {
        SnapshotChangeKind.Date => DisplayText.Format(Strings.History_Date, DisplayText.Date(change.OldDate!.Value), DisplayText.Date(change.NewDate!.Value)),
        SnapshotChangeKind.Rate => DisplayText.Format(Strings.History_Rate, SnapshotText.Unit(change.Unit!.Value, weight),
            change.OldRate is null ? Strings.Snapshots_Missing : SnapshotText.Rate(change.Unit.Value, main, before.Rates, weight),
            change.NewRate is null ? Strings.Snapshots_Missing : SnapshotText.Rate(change.Unit.Value, main, after.Rates, weight)),
        SnapshotChangeKind.Account => Account(change, assets),
        _ => DisplayText.Format(Strings.History_Item, SnapshotText.LineName((change.NewLine ?? change.OldLine)!),
            change.OldLine is null ? Strings.Snapshots_Missing : SnapshotText.LineAmount(change.OldLine),
            change.NewLine is null ? Strings.Snapshots_Missing : SnapshotText.LineAmount(change.NewLine)),
    };

    private static string Account(SnapshotChange change, IReadOnlyDictionary<AssetId, Asset> assets)
    {
        var id = (change.NewAccount ?? change.OldAccount)!.Account;
        if (!assets.TryGetValue(id, out var asset))
        {
            return DisplayText.Format(Strings.History_Item, Strings.Snapshots_Missing, "", "");
        }

        return DisplayText.Format(Strings.History_Item, asset.Name,
            change.OldAccount is null ? Strings.Snapshots_Missing : SnapshotText.Figure(asset, change.OldAccount),
            change.NewAccount is null ? Strings.Snapshots_Missing : SnapshotText.Figure(asset, change.NewAccount));
    }
}
