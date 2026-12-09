using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Family;
using HomeCoffer.Domain.Snapshots;

namespace HomeCoffer.App.Export;

/// <summary>
/// Net worth history as files: two CSVs in a fixed English layout (so the same files can be imported again) and the
/// history table as a spreadsheet. Everything is exported; the screen's owner filter does not narrow it.
/// </summary>
public static class SnapshotExport
{
    /// <summary>One row per account per snapshot: date, account, kind, owner, liquid, unit, amount (metals as pure grams).</summary>
    public static string BalancesCsv(IReadOnlyList<Snapshot> snapshots, IReadOnlyDictionary<AssetId, Asset> assets,
        IReadOnlyList<FamilyMember> family)
    {
        ArgumentNullException.ThrowIfNull(snapshots);
        ArgumentNullException.ThrowIfNull(assets);
        ArgumentNullException.ThrowIfNull(family);
        var csv = new CsvBuilder().Row("date", "account", "kind", "owner", "liquid", "unit", "amount");
        foreach (var snapshot in snapshots.OrderBy(s => s.Date))
        {
            foreach (var line in snapshot.Accounts)
            {
                var asset = assets[line.Account];
                var owner = family.FirstOrDefault(m => m.Id == asset.Owner)?.Name ?? "";
                csv.Row(CsvBuilder.Date(snapshot.Date), CsvBuilder.Text(asset.Name), asset.Kind.ToString(), CsvBuilder.Text(owner),
                    asset.IsLiquid ? "true" : "false", SnapshotRules.UnitOf(asset, line).Code, CsvBuilder.Number(SnapshotRules.Worth(asset, line)));
            }
        }

        return csv.ToString();
    }

    /// <summary>
    /// Rates, debts and receivables: date, type (rate, debt, receivable), name, unit, value, flag. A rate is USD per one unit and
    /// its flag is "by_hand" when typed; a debt or receivable has its source as the name and the flag "corrected" when typed over.
    /// </summary>
    public static string RatesAndDebtsCsv(IReadOnlyList<Snapshot> snapshots)
    {
        ArgumentNullException.ThrowIfNull(snapshots);
        var csv = new CsvBuilder().Row("date", "type", "name", "unit", "value", "flag");
        foreach (var snapshot in snapshots.OrderBy(s => s.Date))
        {
            var date = CsvBuilder.Date(snapshot.Date);
            foreach (var (unit, rate) in snapshot.Rates.UsdPerUnit.OrderBy(p => p.Key.Code, StringComparer.Ordinal))
            {
                csv.Row(date, "rate", "", unit.Code, CsvBuilder.Number(rate), snapshot.Rates.IsByHand(unit) ? "by_hand" : "");
            }

            foreach (var line in snapshot.Lines)
            {
                csv.Row(date, line.Side == DebtSide.Debt ? "debt" : "receivable",
                    CsvBuilder.Text(line.Source == DebtSource.Overdue ? "overdue" : line.Name ?? ""), line.Amount.Currency.Code,
                    CsvBuilder.Number(line.Amount.Amount), line.Corrected ? "corrected" : "");
            }
        }

        return csv.ToString();
    }

    /// <summary>
    /// The history table, newest first: a date column, one column per account, line and money total (figures in their own unit),
    /// then total assets, total debt and net worth in each of <paramref name="units"/>. A missing figure is an empty cell.
    /// </summary>
    public static XlsxSheet Table(IReadOnlyList<Snapshot> snapshots, IReadOnlyDictionary<AssetId, Asset> assets, ValuationUnit main,
        IReadOnlyList<ValuationUnit> units, Func<SnapshotColumn, string> header, Func<ValuationUnit, string> unitName,
        (string Date, string Assets, string Debt, string NetWorth) titles)
    {
        ArgumentNullException.ThrowIfNull(snapshots);
        ArgumentNullException.ThrowIfNull(assets);
        ArgumentNullException.ThrowIfNull(units);
        ArgumentNullException.ThrowIfNull(header);
        ArgumentNullException.ThrowIfNull(unitName);
        var columns = SnapshotTable.Columns(snapshots, assets, main);
        var head = new List<object?> { titles.Date };
        head.AddRange(columns.Select(c => (object?)header(c)));
        foreach (var unit in units)
        {
            var name = unitName(unit);
            head.AddRange([$"{titles.Assets} ({name})", $"{titles.Debt} ({name})", $"{titles.NetWorth} ({name})"]);
        }

        var rows = new List<IReadOnlyList<object?>> { head };
        foreach (var snapshot in snapshots.OrderByDescending(s => s.Date))
        {
            var row = new List<object?> { snapshot.Date };
            foreach (var column in columns)
            {
                row.Add(column.Group switch
                {
                    SnapshotColumnGroup.Accounts => SnapshotTable.AccountLine(snapshot, column) is { } a
                        ? SnapshotRules.Worth(assets[a.Account], a) : null,
                    SnapshotColumnGroup.CurrencyTotals => SnapshotTable.CurrencyTotal(snapshot, column, assets),
                    _ => SnapshotTable.DebtLine(snapshot, column)?.Amount.Amount,
                });
            }

            foreach (var unit in units)
            {
                var totals = SnapshotValuation.In(snapshot, unit, assets);
                row.AddRange([totals?.TotalAssets, totals?.TotalDebt, totals?.NetWorth]);
            }

            rows.Add(row);
        }

        return new XlsxSheet(rows);
    }
}
