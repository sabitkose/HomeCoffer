using System.Globalization;
using System.Text;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Snapshots;

namespace HomeCoffer.App.Import;

public enum ImportProblem
{
    NotUtf8,
    MissingColumn,
    NoRows,
    BadDate,
    FutureDate,
    MissingName,
    BadUnit,
    BadAmount,
    BadKind,
    BadLiquid,
    BadType,
    Duplicate,
    UnitMismatch,
    TwoUnits,
    SameName,
    NotHeld,
    Negative,
}

/// <summary>Why a file cannot be imported. <see cref="Line"/> is 0 for the file as a whole.</summary>
public sealed record ImportError(bool InRatesFile, int Line, ImportProblem Problem, string Detail = "");

public sealed record BalanceRow(int Line, DateOnly Date, string Account, AssetKind? Kind, string Owner, bool? Liquid, ValuationUnit Unit, decimal Amount);

public sealed record RateRow(int Line, DateOnly Date, ValuationUnit Unit, decimal UsdPerUnit, bool ByHand);

/// <summary>A debt or receivable; <see cref="Name"/> is null for the overdue total.</summary>
public sealed record DebtRow(int Line, DateOnly Date, DebtSide Side, string? Name, Money Amount, bool Corrected);

/// <summary>Reads the two files <see cref="Export.SnapshotExport"/> writes: ISO dates, a dot as the decimal separator.</summary>
public static class SnapshotFiles
{
    public static IReadOnlyList<BalanceRow> Balances(byte[] file, ICollection<ImportError> errors)
    {
        var rows = new List<BalanceRow>();
        foreach (var row in Table(file, false, errors, "date", "account", "unit", "amount"))
        {
            var before = errors.Count;
            void Fail(ImportProblem problem, string detail) => errors.Add(new(false, row.Line, problem, detail));

            var date = Date(row["date"]);
            if (date is null)
            {
                Fail(ImportProblem.BadDate, row["date"]);
            }

            var name = Unguard(row["account"]);
            if (name.Length == 0)
            {
                Fail(ImportProblem.MissingName, "");
            }

            var unit = Unit(row["unit"]);
            if (unit is null)
            {
                Fail(ImportProblem.BadUnit, row["unit"]);
            }

            var amount = Number(row["amount"]);
            if (amount is null)
            {
                Fail(ImportProblem.BadAmount, row["amount"]);
            }

            AssetKind? kind = null;
            if (row["kind"].Length > 0)
            {
                if (Enum.TryParse<AssetKind>(row["kind"], true, out var parsed) && Enum.IsDefined(parsed) && !char.IsAsciiDigit(row["kind"][0]))
                {
                    kind = parsed;
                }
                else
                {
                    Fail(ImportProblem.BadKind, row["kind"]);
                }
            }

            bool? liquid = null;
            if (row["liquid"].Length > 0)
            {
                if (bool.TryParse(row["liquid"], out var parsed))
                {
                    liquid = parsed;
                }
                else
                {
                    Fail(ImportProblem.BadLiquid, row["liquid"]);
                }
            }

            if (errors.Count == before)
            {
                rows.Add(new BalanceRow(row.Line, date!.Value, name, kind, Unguard(row["owner"]), liquid, unit!.Value, amount!.Value));
            }
        }

        return rows;
    }

    public static (IReadOnlyList<RateRow> Rates, IReadOnlyList<DebtRow> Debts) RatesAndDebts(byte[] file, ICollection<ImportError> errors)
    {
        var rates = new List<RateRow>();
        var debts = new List<DebtRow>();
        foreach (var row in Table(file, true, errors, "date", "type", "unit", "value"))
        {
            void Fail(ImportProblem problem, string detail) => errors.Add(new(true, row.Line, problem, detail));

            var date = Date(row["date"]);
            var unit = Unit(row["unit"]);
            var value = Number(row["value"]);
            var type = row["type"].ToUpperInvariant();
            if (date is null)
            {
                Fail(ImportProblem.BadDate, row["date"]);
            }
            else if (type is not ("RATE" or "DEBT" or "RECEIVABLE"))
            {
                Fail(ImportProblem.BadType, row["type"]);
            }
            else if (unit is not { } u || (type != "RATE" && u.IsMetal))
            {
                Fail(ImportProblem.BadUnit, row["unit"]);
            }
            else if (value is not { } v || v < 0 || (type == "RATE" && v == 0))
            {
                Fail(ImportProblem.BadAmount, row["value"]);
            }
            else if (type == "RATE")
            {
                rates.Add(new RateRow(row.Line, date.Value, u, v, row["flag"] == "by_hand"));
            }
            else
            {
                var name = Unguard(row["name"]);
                var side = type == "DEBT" ? DebtSide.Debt : DebtSide.Receivable;
                if (name.Length == 0)
                {
                    Fail(ImportProblem.MissingName, "");
                }
                else
                {
                    debts.Add(new DebtRow(row.Line, date.Value, side, side == DebtSide.Debt && name == "overdue" ? null : name,
                        new Money(v, u.AsCurrency), row["flag"] == "corrected"));
                }
            }
        }

        return (rates, debts);
    }

    private sealed record TableRow(int Line, string[] Cells, IReadOnlyDictionary<string, int> Columns)
    {
        /// <summary>The trimmed cell of the column; empty when the file has no such column or the row is short.</summary>
        public string this[string column] => Columns.TryGetValue(column, out var i) && i < Cells.Length ? Cells[i].Trim() : "";
    }

    private static TableRow[] Table(byte[] file, bool ratesFile, ICollection<ImportError> errors, params string[] required)
    {
        string text;
        try
        {
            text = new UTF8Encoding(false, true).GetString(file).TrimStart('﻿');
        }
        catch (DecoderFallbackException)
        {
            errors.Add(new(ratesFile, 0, ImportProblem.NotUtf8));
            return [];
        }

        var rows = CsvReader.Rows(text);
        var header = rows.Count > 0 ? rows[0].Cells.Select(c => c.Trim()).ToList() : [];
        var columns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < header.Count; i++)
        {
            columns.TryAdd(header[i], i);
        }

        var missing = required.Where(c => !columns.ContainsKey(c)).ToArray();
        if (missing.Length > 0)
        {
            errors.Add(new(ratesFile, 0, ImportProblem.MissingColumn, string.Join(", ", missing)));
            return [];
        }

        if (rows.Count == 1)
        {
            errors.Add(new(ratesFile, 0, ImportProblem.NoRows));
        }

        return rows.Skip(1).Select(r => new TableRow(r.Line, r.Cells, columns)).ToArray();
    }

    /// <summary>Takes off the quote the export puts before a text a spreadsheet would run as a formula.</summary>
    private static string Unguard(string text) => text.Length > 1 && text[0] == '\'' && text[1] is '=' or '+' or '-' or '@' ? text[1..] : text;

    private static DateOnly? Date(string text) =>
        DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

    private static decimal? Number(string text) =>
        decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)
            ? value : null;

    private static ValuationUnit? Unit(string code)
    {
        try
        {
            return ValuationUnit.Parse(code);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
}
