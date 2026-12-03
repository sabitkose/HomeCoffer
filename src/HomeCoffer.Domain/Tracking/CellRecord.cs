using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;

namespace HomeCoffer.Domain.Tracking;

/// <summary>
/// The realized part of one cell (line × budget month): its sub-entries and the planned amount that was
/// valid when the cell was realized. A cell with no record is either planned (from the schedule) or empty.
/// Undoing a realization deletes the record: a planned cell shows its plan again (actual back to zero,
/// plan unchanged) and an unplanned cell becomes empty.
/// </summary>
public sealed class CellRecord
{
    private readonly List<SubEntry> _subEntries = [];

    private CellRecord(LineId line, Currency currency, BudgetMonth month, Money? plannedAtRealization)
    {
        Line = line;
        Currency = currency;
        Month = month;
        PlannedAtRealization = plannedAtRealization;
    }

    /// <summary>The item or card this cell belongs to.</summary>
    public LineId Line { get; }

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
        return Start(item.Id, item.Currency, month, CellEvaluator.CurrentPlan(item, month, calendar).Planned, first);
    }

    /// <summary>Realizes a cell of any line with its first sub-entry, freezing <paramref name="plannedNow"/>.</summary>
    public static CellRecord Start(LineId line, Currency currency, BudgetMonth month, Money? plannedNow, SubEntry first)
    {
        ArgumentNullException.ThrowIfNull(first);
        if (plannedNow is { } plan && plan.Currency != currency)
        {
            throw new ArgumentException($"The plan must be in {currency}.", nameof(plannedNow));
        }

        var record = new CellRecord(line, currency, month, plannedNow);
        record.AddSubEntry(first);
        return record;
    }

    /// <summary>
    /// Rebuilds a stored record exactly as it was realized. The plan is not recomputed: it is the one frozen
    /// at realization, even if the item's plan has changed since.
    /// </summary>
    public static CellRecord Restore(LineId line, Currency currency, BudgetMonth month, Money? plannedAtRealization,
        IEnumerable<SubEntry> subEntries)
    {
        ArgumentNullException.ThrowIfNull(subEntries);
        if (plannedAtRealization is { } plan && plan.Currency != currency)
        {
            throw new ArgumentException($"The plan must be in {currency}.", nameof(plannedAtRealization));
        }

        var record = new CellRecord(line, currency, month, plannedAtRealization);
        foreach (var entry in subEntries)
        {
            record.AddSubEntry(entry);
        }

        return record._subEntries.Count > 0
            ? record
            : throw new ArgumentException("A realized cell has at least one entry.", nameof(subEntries));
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
