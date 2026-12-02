using HomeCoffer.Domain.Monetary;

namespace HomeCoffer.Domain.Tracking;

/// <summary>A row of the payment grid: an item or a group heading, at a nesting depth (0 = top level).</summary>
public abstract record GridRow(int Depth, Money AnnualTotal);

public sealed record ItemRow(Item Item, IReadOnlyList<CellView> Cells, int Depth, Money AnnualTotal)
    : GridRow(Depth, AnnualTotal);

public sealed record GroupRow(Group Group, IReadOnlyList<GroupCell> Cells, IReadOnlyList<GridRow> Children, int Depth, Money AnnualTotal)
    : GridRow(Depth, AnnualTotal);

/// <summary>
/// A group's cell: the sum of its children and a status by priority, so a collapsed group still shows
/// trouble: overdue if any child is, else planned if any is, else realized if any is, else empty.
/// </summary>
public sealed record GroupCell(Money Total, CellStatus Status);
