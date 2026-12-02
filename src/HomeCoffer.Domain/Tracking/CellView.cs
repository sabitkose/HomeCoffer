using HomeCoffer.Domain.Monetary;

namespace HomeCoffer.Domain.Tracking;

/// <summary>Everything the grid needs to show one cell.</summary>
/// <param name="ItemId">The row.</param>
/// <param name="Kind">Income or expense, for totals.</param>
/// <param name="Currency">The item currency; every amount of the cell is in it.</param>
/// <param name="Status">Empty, planned, overdue or realized.</param>
/// <param name="Planned">The plan: the current one, or the one frozen at realization. Null when unplanned.</param>
/// <param name="Actual">Sum of actual entries; null while not realized.</param>
/// <param name="Effective">What counts in totals: the actual amount if realized, else the plan, else zero.</param>
/// <param name="Potential">Plan not yet reached in a month that has not ended; added to totals.</param>
/// <param name="AdverseDeviation">Over plan for expenses; under plan for income once the month has ended.</param>
/// <param name="Deviation">Actual minus plan, when both exist.</param>
public sealed record CellView(
    ItemId ItemId,
    ItemKind Kind,
    Currency Currency,
    CellStatus Status,
    Money? Planned,
    Money? Actual,
    Money Effective,
    Money Potential,
    bool AdverseDeviation,
    Money? Deviation);
