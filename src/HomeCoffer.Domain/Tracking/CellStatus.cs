namespace HomeCoffer.Domain.Tracking;

public enum CellStatus
{
    /// <summary>No plan and no entry.</summary>
    Empty,

    /// <summary>Planned and not yet due.</summary>
    Planned,

    /// <summary>Planned, not realized, and its month or a due date has passed.</summary>
    Overdue,

    /// <summary>At least one actual entry exists.</summary>
    Realized,
}
