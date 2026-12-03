using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;

namespace HomeCoffer.Domain.Tracking;

/// <summary>
/// The payment tracking grid of one budget year: income and expense sections with nested groups,
/// twelve cells and an annual total per row, and totals per month and for the year (per currency).
/// </summary>
public sealed class PaymentGrid
{
    private PaymentGrid(IReadOnlyList<GridRow> incomeRows, IReadOnlyList<GridRow> expenseRows,
        IReadOnlyList<MonthTotals> monthTotals, MonthTotals annualTotals)
    {
        IncomeRows = incomeRows;
        ExpenseRows = expenseRows;
        MonthTotals = monthTotals;
        AnnualTotals = annualTotals;
    }

    public IReadOnlyList<GridRow> IncomeRows { get; }

    public IReadOnlyList<GridRow> ExpenseRows { get; }

    /// <summary>Twelve entries, in the order of the budget year's months.</summary>
    public IReadOnlyList<MonthTotals> MonthTotals { get; }

    public MonthTotals AnnualTotals { get; }

    /// <summary>
    /// Builds the grid. Within each level, groups come first in the given group order, then items in the
    /// given item order. Rows with nothing planned or realized in the year are hidden unless
    /// <paramref name="showAll"/> is set; a group with no visible rows is hidden too.
    /// </summary>
    public static PaymentGrid Build(BudgetYear year, IReadOnlyList<Item> items, IReadOnlyList<Group> groups,
        IReadOnlyCollection<CellRecord> records, DateOnly today, PeriodCalendar calendar, bool showAll = false)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(groups);
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(calendar);
        var groupsById = groups.ToDictionary(g => g.Id);
        Validate(items, groupsById);

        var recordsByCell = records.ToDictionary(r => (r.Line, r.Month));
        var months = year.Months;
        var itemCells = items.ToDictionary(
            i => i.Id,
            i => (IReadOnlyList<CellView>)months
                .Select(m => CellEvaluator.Evaluate(i, m, recordsByCell.GetValueOrDefault(((LineId)i.Id, m)), today, calendar))
                .ToArray());

        var builder = new RowBuilder(items, groups, itemCells, showAll);
        var monthTotals = months
            .Select((_, index) => Tracking.MonthTotals.From(items.Select(i => itemCells[i.Id][index])))
            .ToArray();
        var annualTotals = Tracking.MonthTotals.From(items.SelectMany(i => itemCells[i.Id]));

        return new PaymentGrid(builder.RowsOf(ItemKind.Income), builder.RowsOf(ItemKind.Expense), monthTotals, annualTotals);
    }

    private static void Validate(IReadOnlyList<Item> items, Dictionary<GroupId, Group> groups)
    {
        foreach (var group in groups.Values)
        {
            var seen = new HashSet<GroupId> { group.Id };
            for (var current = group; current.Parent is { } parentId; current = groups[parentId])
            {
                if (!groups.TryGetValue(parentId, out var parent))
                {
                    throw new InvalidOperationException($"Group '{current.Name}' has an unknown parent.");
                }

                if (!seen.Add(parentId))
                {
                    throw new InvalidOperationException($"Group '{group.Name}' is part of a cycle.");
                }

                EnsureMatches(current.Name, current.Kind, current.Currency, parent);
            }
        }

        foreach (var item in items.Where(i => i.Group is not null))
        {
            if (!groups.TryGetValue(item.Group!.Value, out var group))
            {
                throw new InvalidOperationException($"Item '{item.Name}' is in an unknown group.");
            }

            EnsureMatches(item.Name, item.Kind, item.Currency, group);
        }
    }

    private static void EnsureMatches(string name, ItemKind kind, Currency currency, Group group)
    {
        if (kind != group.Kind || currency != group.Currency)
        {
            throw new InvalidOperationException(
                $"'{name}' ({kind}, {currency}) cannot be in group '{group.Name}' ({group.Kind}, {group.Currency}).");
        }
    }

    private sealed class RowBuilder(
        IReadOnlyList<Item> items,
        IReadOnlyList<Group> groups,
        Dictionary<ItemId, IReadOnlyList<CellView>> itemCells,
        bool showAll)
    {
        public List<GridRow> RowsOf(ItemKind kind) => Children(parent: null, kind, depth: 0);

        private List<GridRow> Children(GroupId? parent, ItemKind kind, int depth)
        {
            var rows = new List<GridRow>();
            foreach (var group in groups.Where(g => g.Parent == parent && g.Kind == kind))
            {
                var children = Children(group.Id, kind, depth + 1);
                if (children.Count > 0 || showAll)
                {
                    rows.Add(GroupRowOf(group, children, depth));
                }
            }

            foreach (var item in items.Where(i => i.Group == parent && i.Kind == kind))
            {
                var cells = itemCells[item.Id];
                if (showAll || cells.Any(c => c.Status != CellStatus.Empty))
                {
                    rows.Add(new ItemRow(item, cells, depth, Money.Sum(cells.Select(c => c.Effective), item.Currency)));
                }
            }

            return rows;
        }

        private static GroupRow GroupRowOf(Group group, IReadOnlyList<GridRow> children, int depth)
        {
            var cells = Enumerable.Range(0, 12).Select(month =>
            {
                var childCells = children.Select(child => child switch
                {
                    ItemRow item => (item.Cells[month].Effective, item.Cells[month].Status),
                    GroupRow sub => (sub.Cells[month].Total, sub.Cells[month].Status),
                    _ => throw new InvalidOperationException("Unknown row type."),
                }).ToArray();
                return new GroupCell(Money.Sum(childCells.Select(c => c.Item1), group.Currency), StatusOf(childCells.Select(c => c.Item2)));
            }).ToArray();
            return new GroupRow(group, cells, children, depth, Money.Sum(cells.Select(c => c.Total), group.Currency));
        }

        private static CellStatus StatusOf(IEnumerable<CellStatus> statuses)
        {
            var set = statuses.ToHashSet();
            return set.Contains(CellStatus.Overdue) ? CellStatus.Overdue
                : set.Contains(CellStatus.Planned) ? CellStatus.Planned
                : set.Contains(CellStatus.Realized) ? CellStatus.Realized
                : CellStatus.Empty;
        }
    }
}
