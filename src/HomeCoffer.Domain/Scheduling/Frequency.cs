namespace HomeCoffer.Domain.Scheduling;

/// <summary>How often an item repeats. The frequency belongs to the item; each item has exactly one.</summary>
public enum Frequency
{
    OneTime,
    Weekly,
    Biweekly,
    Monthly,
    EveryTwoMonths,
    Quarterly,
    SemiAnnual,
    Yearly,
}
