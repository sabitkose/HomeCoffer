using HomeCoffer.Domain.Monetary;

namespace HomeCoffer.Domain.Tracking;

/// <summary>One actual payment or receipt inside a cell (a shopping trip, a refund as a negative amount).</summary>
public sealed record SubEntry(Money Amount, DateOnly Date);
