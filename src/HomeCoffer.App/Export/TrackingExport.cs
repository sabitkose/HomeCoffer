using HomeCoffer.App.Resources;
using HomeCoffer.App.ViewModels;
using HomeCoffer.Data;
using HomeCoffer.Domain.Debts;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.App.Export;

/// <summary>Payment tracking as files: one budget year as a spreadsheet, and every realized record as a CSV.</summary>
internal static class TrackingExport
{
    /// <summary>
    /// The grid: item, currency, twelve months, annual; then the totals. A cell keeps its status as a style (fill, and italic
    /// for planned or bold for overdue, so it does not rest on colour); the legend row below names them.
    /// </summary>
    public static XlsxSheet Sheet(TrackingTable table)
    {
        var rows = new List<IReadOnlyList<object?>>
        {
            new List<object?> { Strings.Column_Item, Strings.Export_Currency }
                .Concat(table.MonthHeaders).Append(Strings.Column_Annual).ToList(),
        };

        foreach (var row in table.Rows)
        {
            switch (row)
            {
                case SectionRowViewModel section:
                    rows.Add([Bold(section.Title)]);
                    break;
                case NoteSectionRowViewModel note:
                    rows.Add([Bold($"{note.Title} ({note.Note})")]);
                    break;
                case SubheadingRowViewModel heading:
                    rows.Add([Bold(heading.Title)]);
                    break;
                case LineRowViewModel line:
                    var cells = new List<object?>
                    {
                        new string(' ', line.Depth * 3) + line.Label,
                        line.Annual.Currency.Code,
                    };
                    cells.AddRange(line.Cells.Select(c => c.Value is { } value ? new XlsxCell(value.Amount, StyleOf(c.Status)) : (object?)null));
                    cells.Add(line.Annual.Amount);
                    rows.Add(cells);
                    break;
            }
        }

        rows.Add([]);
        foreach (var total in table.Totals)
        {
            var cells = new List<object?> { Bold(total.Label), total.Annual.Currency.Code };
            cells.AddRange(total.Cells.Select(c => (object?)c.Value.Amount));
            cells.Add(total.Annual.Amount);
            rows.Add(cells);
        }

        rows.Add([]);
        rows.Add(
        [
            new XlsxCell(Strings.Legend_Planned, XlsxStyle.Planned),
            new XlsxCell(Strings.Legend_Realized, XlsxStyle.Realized),
            new XlsxCell(Strings.Legend_Overdue, XlsxStyle.Overdue),
        ]);
        return new XlsxSheet(rows) { FirstColumnWidth = 32 };
    }

    private static XlsxCell Bold(string text) => new(text, XlsxStyle.Bold);

    private static XlsxStyle StyleOf(CellStatus status) => status switch
    {
        CellStatus.Planned => XlsxStyle.Planned,
        CellStatus.Realized => XlsxStyle.Realized,
        CellStatus.Overdue => XlsxStyle.Overdue,
        _ => XlsxStyle.Default,
    };

    /// <summary>
    /// One row per record of every year, in a fixed English layout: type, name, group, currency, month (budget month),
    /// date, amount, planned (the cell's plan frozen at realization) and quantity (asset trades).
    /// </summary>
    public static string RecordsCsv(BudgetStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        var calendar = store.Calendar;
        var groups = store.LoadGroups().ToDictionary(g => g.Id);
        string GroupPath(GroupId? id) => id is { } key && groups.TryGetValue(key, out var group)
            ? (group.Parent is null ? group.Name : GroupPath(group.Parent) + " / " + group.Name)
            : "";

        var lines = new Dictionary<Guid, (string Type, string Name, string Group)>();
        foreach (var item in store.LoadItems())
        {
            lines[item.Id.Value] = (item.Kind == ItemKind.Income ? "income" : "expense", item.Name, GroupPath(item.Group));
        }

        foreach (var card in store.LoadCards())
        {
            lines[card.Id.Value] = ("card_payment", card.Name, "");
        }

        foreach (var debt in store.LoadDebts())
        {
            lines[debt.Id.Value] = (debt.Direction == DebtDirection.Debt ? "debt_payment" : "receivable_collection", debt.Counterparty, "");
        }

        var loans = store.LoadLoanStates();
        foreach (var state in loans)
        {
            lines[state.Loan.Id.Value] = ("loan_instalment", state.Loan.Name, "");
        }

        var rows = new List<(DateOnly Date, string Type, string Name, string Group, BudgetMonth Month, Money Amount, Money? Planned, decimal? Quantity)>();
        foreach (var record in store.LoadAllRecords())
        {
            var (type, name, group) = lines[record.Line.Value];
            rows.AddRange(record.SubEntries.Select(e =>
                (e.Date, type, name, group, record.Month, e.Amount, record.PlannedAtRealization, (decimal?)null)));
        }

        foreach (var state in loans)
        {
            rows.AddRange(state.Payments.Select(p => (p.Date, "loan_" + p.Kind.ToString().ToLowerInvariant(), state.Loan.Name, "",
                calendar.MonthOf(p.Date), p.Amount, (Money?)null, (decimal?)null)));
        }

        foreach (var state in store.LoadAssetStates())
        {
            rows.AddRange(state.Trades.Select(t => (t.Date, "asset_" + t.Kind.ToString().ToLowerInvariant(), state.Asset.Name, "",
                calendar.MonthOf(t.Date), t.Amount, (Money?)null, (decimal?)t.Quantity)));
        }

        var csv = new CsvBuilder().Row("type", "name", "group", "currency", "month", "date", "amount", "planned", "quantity");
        foreach (var row in rows.OrderBy(r => r.Date).ThenBy(r => r.Name, StringComparer.Ordinal))
        {
            csv.Row(row.Type, CsvBuilder.Text(row.Name), CsvBuilder.Text(row.Group), row.Amount.Currency.Code,
                string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{row.Month.Year:0000}-{row.Month.Month:00}"),
                CsvBuilder.Date(row.Date), CsvBuilder.Number(row.Amount.Amount),
                row.Planned is { } planned ? CsvBuilder.Number(planned.Amount) : "",
                row.Quantity is { } quantity ? CsvBuilder.Number(quantity) : "");
        }

        return csv.ToString();
    }
}
