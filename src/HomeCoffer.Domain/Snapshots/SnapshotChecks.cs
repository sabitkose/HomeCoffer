using HomeCoffer.Domain.Assets;

namespace HomeCoffer.Domain.Snapshots;

public enum SnapshotProblem
{
    /// <summary>Dated after today.</summary>
    InFuture,

    /// <summary>Another snapshot has this date.</summary>
    DateTaken,

    UnknownAccount,

    /// <summary>An account appears twice.</summary>
    DuplicateAccount,

    /// <summary>The account had not started or was closed on the snapshot date.</summary>
    NotEligible,

    /// <summary>A figure below zero on an account other than a bank account.</summary>
    Negative,

    /// <summary>A valued account without a currency, or another account with one.</summary>
    CurrencyMismatch,

    /// <summary>A unit used by a figure or a line has no rate.</summary>
    RateMissing,
}

/// <summary>The rules every saved snapshot keeps; the dialog and the store both run them.</summary>
public static class SnapshotChecks
{
    /// <summary>The first rule the snapshot breaks, or null. <paramref name="otherDates"/> are the dates of the other snapshots.</summary>
    public static SnapshotProblem? Problem(Snapshot snapshot, DateOnly today, IEnumerable<DateOnly> otherDates,
        IReadOnlyDictionary<AssetId, AssetState> accounts)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(otherDates);
        ArgumentNullException.ThrowIfNull(accounts);
        if (snapshot.Date > today)
        {
            return SnapshotProblem.InFuture;
        }

        if (otherDates.Contains(snapshot.Date))
        {
            return SnapshotProblem.DateTaken;
        }

        var seen = new HashSet<AssetId>();
        foreach (var line in snapshot.Accounts)
        {
            if (!accounts.TryGetValue(line.Account, out var state))
            {
                return SnapshotProblem.UnknownAccount;
            }

            if (!seen.Add(line.Account))
            {
                return SnapshotProblem.DuplicateAccount;
            }

            if (!SnapshotRules.IsEligible(state, snapshot.Date))
            {
                return SnapshotProblem.NotEligible;
            }

            var kind = state.Asset.Kind;
            if (line.Amount < 0 && kind != AssetKind.BankAccount)
            {
                return SnapshotProblem.Negative;
            }

            if (kind.IsValued() != (line.Currency is not null))
            {
                return SnapshotProblem.CurrencyMismatch;
            }
        }

        var assets = accounts.ToDictionary(p => p.Key, p => p.Value.Asset);
        return SnapshotRules.FigureUnits(assets, snapshot.Accounts, snapshot.Lines).Any(u => !snapshot.Rates.Has(u))
            ? SnapshotProblem.RateMissing
            : null;
    }
}

/// <summary>The store refuses a snapshot write; <see cref="Problem"/> says why, so the dialog can show the reason.</summary>
public sealed class SnapshotRefusedException : InvalidOperationException
{
    public SnapshotRefusedException()
    {
    }

    public SnapshotRefusedException(string message)
        : base(message)
    {
    }

    public SnapshotRefusedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public SnapshotRefusedException(SnapshotProblem problem, string message)
        : base(message) => Problem = problem;

    public SnapshotProblem Problem { get; }
}
