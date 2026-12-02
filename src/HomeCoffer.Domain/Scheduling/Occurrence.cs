using HomeCoffer.Domain.Periods;

namespace HomeCoffer.Domain.Scheduling;

/// <summary>One planned repetition of an item: the budget month it falls in and, if the item has one, its due date.</summary>
public readonly record struct Occurrence(BudgetMonth Month, DateOnly? DueDate);
