using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Monetary;

namespace HomeCoffer.Domain.Snapshots;

public readonly record struct SnapshotId(Guid Value)
{
    public static SnapshotId New() => new(Guid.NewGuid());
}

/// <summary>
/// One account's figure in a snapshot: a balance in the held currency (cash, bank, currency accounts), grams (metal), or
/// an amount in <see cref="Currency"/> (investment, home, car, other — the only kinds that have one).
/// </summary>
public sealed record SnapshotAccountLine(AssetId Account, decimal Amount, Currency? Currency = null);

public enum DebtSide
{
    Debt,
    Receivable,
}

/// <summary>Where a debt or receivable line of a snapshot comes from.</summary>
public enum DebtSource
{
    Loan,
    Card,
    PersonalDebt,

    /// <summary>Overdue expense items, one line per currency.</summary>
    Overdue,
}

/// <summary>
/// A debt or receivable as counted in a snapshot, frozen once saved. Loan, card and personal lines name their source and
/// keep its name; overdue lines have neither. <see cref="Corrected"/> marks a figure typed over the computed one.
/// </summary>
public sealed record SnapshotDebtLine
{
    public SnapshotDebtLine(Guid Id, DebtSide Side, DebtSource Source, Guid? SourceId, string? Name, Money Amount, bool Corrected = false)
    {
        if (Amount.Amount < 0)
        {
            throw new ArgumentException("A debt or receivable cannot be negative.", nameof(Amount));
        }

        var overdue = Source == DebtSource.Overdue;
        if (overdue != (SourceId is null) || overdue != (Name is null))
        {
            throw new ArgumentException("Overdue lines have no source and no name; the others have both.", nameof(Source));
        }

        if (Side == DebtSide.Receivable && Source != DebtSource.PersonalDebt)
        {
            throw new ArgumentException("Only a personal record can be a receivable.", nameof(Side));
        }

        this.Id = Id;
        this.Side = Side;
        this.Source = Source;
        this.SourceId = SourceId;
        this.Name = Name;
        this.Amount = Amount;
        this.Corrected = Corrected;
    }

    public Guid Id { get; init; }

    public DebtSide Side { get; init; }

    public DebtSource Source { get; init; }

    public Guid? SourceId { get; init; }

    public string? Name { get; init; }

    public Money Amount { get; init; }

    public bool Corrected { get; init; }

    /// <summary>The same source on another date: the loan, card or personal record, or the overdue currency.</summary>
    public (DebtSource Source, Guid? SourceId, Currency Currency) Key => (Source, SourceId, Amount.Currency);
}

/// <summary>What the household owned and owed on <see cref="Date"/>, with the rates of that day. Lines keep their entry order.</summary>
public sealed record Snapshot(SnapshotId Id, DateOnly Date, RateTable Rates, IReadOnlyList<SnapshotAccountLine> Accounts,
    IReadOnlyList<SnapshotDebtLine> Lines);
