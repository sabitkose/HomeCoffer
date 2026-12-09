using HomeCoffer.Domain.Assets;

namespace HomeCoffer.Domain.Snapshots;

public enum SnapshotChangeKind
{
    Date,
    Rate,
    Account,
    Line,
}

/// <summary>
/// One difference between two saved versions of a snapshot. A null <c>Old</c> means the item was added, a null
/// <c>New</c> that it was removed. Date changes always carry both dates.
/// </summary>
public sealed record SnapshotChange(
    SnapshotChangeKind Kind,
    DateOnly? OldDate = null,
    DateOnly? NewDate = null,
    ValuationUnit? Unit = null,
    decimal? OldRate = null,
    decimal? NewRate = null,
    SnapshotAccountLine? OldAccount = null,
    SnapshotAccountLine? NewAccount = null,
    SnapshotDebtLine? OldLine = null,
    SnapshotDebtLine? NewLine = null);

/// <summary>A saved version of a snapshot: when it was saved and what it held then.</summary>
public sealed record SnapshotRevision(DateTimeOffset At, Snapshot Snapshot);

public static class SnapshotHistory
{
    /// <summary>What changed from <paramref name="before"/> to <paramref name="after"/>; empty when nothing did.</summary>
    public static IReadOnlyList<SnapshotChange> Diff(Snapshot before, Snapshot after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        var changes = new List<SnapshotChange>();
        if (before.Date != after.Date)
        {
            changes.Add(new SnapshotChange(SnapshotChangeKind.Date, OldDate: before.Date, NewDate: after.Date));
        }

        var units = before.Rates.UsdPerUnit.Keys.Union(after.Rates.UsdPerUnit.Keys).OrderBy(u => u.Code, StringComparer.Ordinal);
        foreach (var unit in units)
        {
            decimal? old = before.Rates.UsdPerUnit.TryGetValue(unit, out var o) ? o : null;
            decimal? now = after.Rates.UsdPerUnit.TryGetValue(unit, out var n) ? n : null;
            if (old != now)
            {
                changes.Add(new SnapshotChange(SnapshotChangeKind.Rate, Unit: unit, OldRate: old, NewRate: now));
            }
        }

        var oldAccounts = before.Accounts.ToDictionary(a => a.Account);
        var newAccounts = after.Accounts.ToDictionary(a => a.Account);
        foreach (var id in before.Accounts.Select(a => a.Account).Concat(after.Accounts.Select(a => a.Account)).Distinct())
        {
            oldAccounts.TryGetValue(id, out var old);
            newAccounts.TryGetValue(id, out var now);
            if (old != now)
            {
                changes.Add(new SnapshotChange(SnapshotChangeKind.Account, OldAccount: old, NewAccount: now));
            }
        }

        var oldLines = before.Lines.ToDictionary(l => l.Key);
        var newLines = after.Lines.ToDictionary(l => l.Key);
        foreach (var key in before.Lines.Select(l => l.Key).Concat(after.Lines.Select(l => l.Key)).Distinct())
        {
            oldLines.TryGetValue(key, out var old);
            newLines.TryGetValue(key, out var now);
            if (old is null || now is null || old.Amount != now.Amount || old.Corrected != now.Corrected || old.Name != now.Name)
            {
                changes.Add(new SnapshotChange(SnapshotChangeKind.Line, OldLine: old, NewLine: now));
            }
        }

        return changes;
    }
}
