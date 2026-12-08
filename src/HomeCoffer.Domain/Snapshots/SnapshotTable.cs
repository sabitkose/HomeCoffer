using HomeCoffer.Domain.Assets;

namespace HomeCoffer.Domain.Snapshots;

public enum SnapshotColumnGroup
{
    Accounts,
    Receivables,
    Debts,
    CurrencyTotals,
}

/// <summary>
/// One column of the snapshot table: an account, a receivable or debt line (as in the newest snapshot that has it), or a
/// money unit's total. The Total assets · Total debt · Net worth columns are not listed: they come from <see cref="SnapshotValuation"/>.
/// </summary>
public sealed record SnapshotColumn(SnapshotColumnGroup Group, AssetId? Account = null, SnapshotDebtLine? Line = null, ValuationUnit? Unit = null);

/// <summary>The table's columns across every snapshot, and a snapshot's figure in a column.</summary>
public static class SnapshotTable
{
    public static IReadOnlyList<SnapshotColumn> Columns(IReadOnlyList<Snapshot> snapshots, IReadOnlyDictionary<AssetId, Asset> assets,
        ValuationUnit main)
    {
        ArgumentNullException.ThrowIfNull(snapshots);
        ArgumentNullException.ThrowIfNull(assets);
        var newestFirst = snapshots.OrderByDescending(s => s.Date).ToArray();

        var accounts = newestFirst.SelectMany(s => s.Accounts).Select(l => l.Account).Distinct()
            .Select(id => assets[id])
            .OrderBy(a => a.Kind.GroupRank())
            .ThenBy(a => a.Name, StringComparer.CurrentCulture)
            .Select(a => new SnapshotColumn(SnapshotColumnGroup.Accounts, Account: a.Id));

        // The newest snapshot's line names the column; within a source, first seen (newest first) comes first.
        var lines = newestFirst.SelectMany(s => s.Lines).DistinctBy(l => l.Key).ToArray();
        var receivables = lines.Where(l => l.Side == DebtSide.Receivable)
            .Select(l => new SnapshotColumn(SnapshotColumnGroup.Receivables, Line: l));
        var debts = lines.Where(l => l.Side == DebtSide.Debt)
            .OrderBy(l => l.Source)
            .Select(l => new SnapshotColumn(SnapshotColumnGroup.Debts, Line: l));

        var units = newestFirst.SelectMany(s => s.Accounts)
            .Where(l => SnapshotRules.SubtotalOf(assets[l.Account].Kind) == Subtotal.MoneyAssets)
            .Select(l => SnapshotRules.UnitOf(assets[l.Account], l))
            .Distinct()
            .OrderBy(u => u == main ? 0 : u.IsMetal ? 2 : 1)
            .ThenBy(u => u.Metal)
            .ThenBy(u => u.Code, StringComparer.Ordinal)
            .Select(u => new SnapshotColumn(SnapshotColumnGroup.CurrencyTotals, Unit: u));

        return [.. accounts, .. receivables, .. debts, .. units];
    }

    /// <summary>
    /// The snapshot narrowed to the accounts <paramref name="keep"/> picks, without receivables and debts (they have no owner);
    /// null when it counts none of them.
    /// </summary>
    public static Snapshot? AccountsOnly(Snapshot snapshot, IReadOnlyDictionary<AssetId, Asset> assets, Func<Asset, bool> keep)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(assets);
        ArgumentNullException.ThrowIfNull(keep);
        var accounts = snapshot.Accounts.Where(l => keep(assets[l.Account])).ToArray();
        return accounts.Length == 0 ? null : snapshot with { Accounts = accounts, Lines = [] };
    }

    public static SnapshotAccountLine? AccountLine(Snapshot snapshot, SnapshotColumn column)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(column);
        return snapshot.Accounts.FirstOrDefault(l => l.Account == column.Account);
    }

    public static SnapshotDebtLine? DebtLine(Snapshot snapshot, SnapshotColumn column)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(column);
        return column.Line is { } line ? snapshot.Lines.FirstOrDefault(l => l.Key == line.Key) : null;
    }

    /// <summary>The snapshot's money-account figures in the column's unit (metals as pure grams), added up; null when it has none in that unit.</summary>
    public static decimal? CurrencyTotal(Snapshot snapshot, SnapshotColumn column, IReadOnlyDictionary<AssetId, Asset> assets)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(column);
        ArgumentNullException.ThrowIfNull(assets);
        var figures = snapshot.Accounts
            .Where(l => SnapshotRules.SubtotalOf(assets[l.Account].Kind) == Subtotal.MoneyAssets
                        && SnapshotRules.UnitOf(assets[l.Account], l) == column.Unit)
            .Select(l => SnapshotRules.Worth(assets[l.Account], l))
            .ToArray();
        return figures.Length == 0 ? null : figures.Sum();
    }
}
