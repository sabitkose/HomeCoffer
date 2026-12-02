using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;

namespace HomeCoffer.Domain.Tracking;

/// <summary>
/// The realized part of one cell (item × budget month): its sub-entries and the planned amount that was
/// valid when the cell was realized. A cell with no record is either planned (from the schedule) or empty.
/// Undoing a realization deletes the record: a planned cell shows its plan again (actual back to zero,
/// plan unchanged) and an unplanned cell becomes empty.
/// </summary>
public sealed class CellRecord
{
    private readonly List<SubEntry> _subEntries = [];

    private CellRecord(Item item, BudgetMonth month, Money? plannedAtRealization)
    {
        ItemId = item.Id;
        Currency = item.Currency;
        Month = month;
        PlannedAtRealization = plannedAtRealization;
    }

    public ItemId ItemId { get; }

    public Currency Currency { get; }

    public BudgetMonth Month { get; }

    /// <summary>The plan frozen at realization; null for an unplanned entry.</summary>
    public Money? PlannedAtRealization { get; }

    public IReadOnlyList<SubEntry> SubEntries => _subEntries;

    public Money Actual => Money.Sum(_subEntries.Select(e => e.Amount), Currency);

    /// <summary>Realizes a cell with a single amount (the planned amount, or what was actually paid).</summary>
    public static CellRecord Realized(Item item, BudgetMonth month, Money amount, DateOnly date, PeriodCalendar calendar) =>
        WithSubEntry(item, month, new SubEntry(amount, date), calendar);

    /// <summary>Realizes a cell with its first sub-entry; the cell counts as realized from now on.</summary>
    public static CellRecord WithSubEntry(Item item, BudgetMonth month, SubEntry first, PeriodCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(first);
        var record = new CellRecord(item, month, CellEvaluator.CurrentPlan(item, month, calendar).Planned);
        record.AddSubEntry(first);
        return record;
    }

    public void AddSubEntry(SubEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.Amount.Currency != Currency)
        {
            throw new ArgumentException($"Entries of this item must be in {Currency}.", nameof(entry));
        }

        _subEntries.Add(entry);
    }
}
