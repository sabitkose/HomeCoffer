using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Scheduling;

namespace HomeCoffer.Domain.Tracking;

public readonly record struct ItemId(Guid Value)
{
    public static ItemId New() => new(Guid.NewGuid());
}

/// <summary>
/// A row of the payment tracking grid (rent, salary, market...). It has one schedule and one current
/// planned amount; changing the amount affects only entries that are not realized yet.
/// </summary>
public sealed record Item
{
    public Item(ItemId Id, string Name, ItemKind Kind, Currency Currency, Money? PlannedAmount, Schedule Schedule)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(Name);
        ArgumentNullException.ThrowIfNull(Schedule);
        this.Id = Id;
        this.Name = Name;
        this.Kind = Kind;
        this.Currency = Currency;
        this.PlannedAmount = PlannedAmount;
        this.Schedule = Schedule;
    }

    public ItemId Id { get; init; }

    public string Name { get; init; }

    public ItemKind Kind { get; init; }

    public Currency Currency { get; init; }

    /// <summary>Planned amount of one occurrence. Null when unknown in advance (for example repairs).</summary>
    public Money? PlannedAmount
    {
        get;
        init => field = value is { } amount && amount.Currency != Currency
            ? throw new ArgumentException($"Planned amount must be in {Currency}.", nameof(PlannedAmount))
            : value;
    }

    public Schedule Schedule { get; init; }

    /// <summary>The group heading this item sits under, if any.</summary>
    public GroupId? Group { get; init; }
}
