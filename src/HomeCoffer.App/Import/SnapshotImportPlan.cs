using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Family;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Snapshots;

namespace HomeCoffer.App.Import;

/// <summary>An account the file names and the household does not have yet.</summary>
public sealed class NewAccount
{
    internal NewAccount(IReadOnlyList<BalanceRow> rows, AssetKind kind, FamilyMemberId? owner)
    {
        Rows = rows;
        Kind = kind;
        Owner = owner;
        FileLiquid = rows.Select(r => r.Liquid).FirstOrDefault(l => l is not null);
    }

    public AssetId Id { get; } = AssetId.New();

    /// <summary>Its rows, oldest first.</summary>
    public IReadOnlyList<BalanceRow> Rows { get; }

    public string Name => Rows[0].Account;

    public ValuationUnit Unit => Rows[0].Unit;

    public AssetKind Kind { get; set; }

    public FamilyMemberId? Owner { get; set; }

    public bool? FileLiquid { get; }

    /// <summary>Null: as the file says, else the kind's default.</summary>
    public bool? Liquid { get; set; }

    public bool IsLiquid => Liquid ?? FileLiquid ?? Kind.IsLiquidByDefault();

    /// <summary>The row the start position is dated and counted from: for metals and currencies the first with something held.</summary>
    public BalanceRow? StartRow => Kind.IsBalance() ? null
        : Kind is AssetKind.Metal or AssetKind.Currency ? Rows.FirstOrDefault(r => r.Amount > 0) : Rows[0];

    /// <summary>The kinds a file unit allows: grams of a metal are a metal account, a currency is anything else.</summary>
    public IReadOnlyList<AssetKind> AllowedKinds => Unit.IsMetal ? [AssetKind.Metal]
        : Rows.Any(r => r.Unit != Unit) ? [.. Enum.GetValues<AssetKind>().Where(k => k.IsValued())]
        : [.. Enum.GetValues<AssetKind>().Where(k => k != AssetKind.Metal)];
}

/// <summary>A figure of a date, for an account that exists or is about to.</summary>
public sealed record PlannedFigure(AssetId Account, BalanceRow Row);

/// <summary>
/// What importing the files would add: the dates without a snapshot yet, their figures and debts, and the new accounts.
/// Nothing is written here.
/// </summary>
public sealed class SnapshotImportPlan
{
    private SnapshotImportPlan()
    {
    }

    /// <summary>Dates to add, oldest first.</summary>
    public IReadOnlyList<DateOnly> Dates { get; private init; } = [];

    /// <summary>Dates the files have that already have a snapshot.</summary>
    public IReadOnlyList<DateOnly> Skipped { get; private init; } = [];

    public IReadOnlyList<PlannedFigure> Figures { get; private init; } = [];

    public IReadOnlyList<NewAccount> NewAccounts { get; private init; } = [];

    public IReadOnlyList<DebtRow> Debts { get; private init; } = [];

    public IReadOnlyList<RateRow> Rates { get; private init; } = [];

    public static SnapshotImportPlan Build(IReadOnlyList<BalanceRow> balances, IReadOnlyList<RateRow> rates, IReadOnlyList<DebtRow> debts,
        IReadOnlyList<Snapshot> existing, IReadOnlyList<AssetState> states, IReadOnlyList<FamilyMember> family,
        Currency main, DateOnly today, ICollection<ImportError> errors)
    {
        var taken = existing.Select(s => s.Date).ToHashSet();
        foreach (var row in balances.Where(r => r.Date > today))
        {
            errors.Add(new(false, row.Line, ImportProblem.FutureDate));
        }

        foreach (var row in debts.Where(r => r.Date > today))
        {
            errors.Add(new(true, row.Line, ImportProblem.FutureDate));
        }

        foreach (var twice in debts.GroupBy(d => (d.Date, d.Side, d.Name, d.Amount.Currency)).SelectMany(g => g.Skip(1)))
        {
            errors.Add(new(true, twice.Line, ImportProblem.Duplicate, twice.Name ?? "overdue"));
        }

        foreach (var twice in rates.GroupBy(r => (r.Date, r.Unit)).SelectMany(g => g.Skip(1)))
        {
            errors.Add(new(true, twice.Line, ImportProblem.Duplicate, twice.Unit.Code));
        }

        var figures = new List<PlannedFigure>();
        var added = new List<NewAccount>();
        var counted = new HashSet<(AssetId, DateOnly)>();
        var groups = balances.GroupBy(r => (Name: r.Account.ToUpperInvariant(), Owner: r.Owner.ToUpperInvariant()));
        foreach (var group in groups)
        {
            var rows = group.OrderBy(r => r.Date).ThenBy(r => r.Line).ToArray();
            var first = rows[0];
            FamilyMemberId? owner = family.FirstOrDefault(m => string.Equals(m.Name, first.Owner, StringComparison.OrdinalIgnoreCase))?.Id;
            var named = states.Where(s => string.Equals(s.Asset.Name, first.Account, StringComparison.OrdinalIgnoreCase)
                && (first.Owner.Length == 0 || (owner is not null && s.Asset.Owner == owner))).ToArray();
            if (named.Length > 0)
            {
                var fitting = named.Where(s => rows.All(r => Fits(s.Asset, r.Unit))).ToArray();
                if (fitting.Length > 1 && fitting.Count(s => s.Asset.Owner is null) == 1)
                {
                    fitting = fitting.Where(s => s.Asset.Owner is null).ToArray();
                }

                if (fitting.Length != 1)
                {
                    errors.Add(new(false, first.Line, fitting.Length == 0 ? ImportProblem.UnitMismatch : ImportProblem.SameName, first.Account));
                    continue;
                }

                AddFigures(fitting[0], rows);
                continue;
            }

            var kind = rows.Select(r => r.Kind).FirstOrDefault(k => k is not null)
                ?? (first.Unit.IsMetal ? AssetKind.Metal : first.Unit == ValuationUnit.Of(main) ? AssetKind.BankAccount : AssetKind.Currency);
            var account = new NewAccount(rows, kind, owner);
            var oneUnit = rows.All(r => r.Unit == first.Unit);
            if (!oneUnit && (!kind.IsValued() || rows.Any(r => r.Unit.IsMetal)))
            {
                errors.Add(new(false, rows.First(r => r.Unit != first.Unit).Line, ImportProblem.TwoUnits, first.Account));
                continue;
            }

            if (!account.AllowedKinds.Contains(kind))
            {
                errors.Add(new(false, first.Line, ImportProblem.UnitMismatch, first.Account));
                continue;
            }

            foreach (var twice in rows.GroupBy(r => r.Date).SelectMany(g => g.Skip(1)))
            {
                errors.Add(new(false, twice.Line, ImportProblem.Duplicate, twice.Account));
            }

            var wanted = rows.Where(r => !taken.Contains(r.Date)).ToArray();
            if (wanted.Length == 0)
            {
                continue; // only dates that are skipped: no account to open
            }

            account = new NewAccount(wanted, kind, owner);
            added.Add(account);
            figures.AddRange(wanted.Select(r => new PlannedFigure(account.Id, r)));
        }

        var dates = balances.Select(r => r.Date).Concat(debts.Select(d => d.Date)).Distinct().Order().ToArray();
        return new SnapshotImportPlan
        {
            Dates = dates.Where(d => !taken.Contains(d)).ToArray(),
            Skipped = dates.Where(taken.Contains).ToArray(),
            Figures = figures,
            NewAccounts = added,
            Debts = debts.Where(d => !taken.Contains(d.Date)).ToArray(),
            Rates = rates,
        };

        void AddFigures(AssetState state, IEnumerable<BalanceRow> rows)
        {
            foreach (var row in rows)
            {
                if (!counted.Add((state.Asset.Id, row.Date)))
                {
                    errors.Add(new(false, row.Line, ImportProblem.Duplicate, row.Account));
                }
                else if (taken.Contains(row.Date))
                {
                    continue;
                }
                else if (!SnapshotRules.IsEligible(state, row.Date))
                {
                    if (row.Amount != 0)
                    {
                        errors.Add(new(false, row.Line, ImportProblem.NotHeld, row.Account));
                    }
                }
                else if (row.Amount < 0 && state.Asset.Kind != AssetKind.BankAccount)
                {
                    errors.Add(new(false, row.Line, ImportProblem.Negative, row.Account));
                }
                else
                {
                    figures.Add(new PlannedFigure(state.Asset.Id, row));
                }
            }
        }
    }

    private static bool Fits(Asset asset, ValuationUnit unit) =>
        asset.Metal is { } metal ? unit == ValuationUnit.MetalGram(metal.Metal)
        : asset.Kind.HoldsCurrency() ? unit == ValuationUnit.Of(asset.HeldCurrency!.Value)
        : !unit.IsMetal;

    /// <summary>The account to open, with <paramref name="cost"/> as what its start position was bought for.</summary>
    public static Asset ToAsset(NewAccount account, decimal cost, Currency main)
    {
        ArgumentNullException.ThrowIfNull(account);
        var kind = account.Kind;
        var held = kind.HoldsCurrency() ? account.Unit.AsCurrency : (Currency?)null;
        var costCurrency = kind.IsBalance() ? held!.Value : kind.IsValued() ? (account.StartRow ?? account.Rows[0]).Unit.AsCurrency : main;
        var start = account.StartRow is { } row
            ? new StartPosition(kind is AssetKind.Metal or AssetKind.Currency ? row.Amount : 1m, cost, row.Date)
            : null;
        return new Asset(account.Id, account.Name, kind, held, costCurrency, start)
        {
            Metal = account.Unit.Metal is { } metal ? new MetalSpec(metal, MetalForm.Pure, WeightUnit.Gram) : null,
            Owner = account.Owner,
            IsLiquid = account.IsLiquid,
        };
    }
}
