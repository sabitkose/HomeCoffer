using HomeCoffer.App.ViewModels;
using HomeCoffer.Data;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Scheduling;
using HomeCoffer.Domain.Snapshots;
using HomeCoffer.Domain.Tracking;
using HomeCoffer.Platform.Secrets;
using HomeCoffer.Sync;

namespace HomeCoffer.App.Setup;

/// <summary>A checked item row: <see cref="Month"/> is the picked month of year (1–12) for items not paid monthly.</summary>
public sealed record SetupItem(string Name, ItemKind Kind, Frequency Frequency, decimal? Amount, string? Group = null, int? Month = null);

/// <summary>
/// A checked asset row and today's figure: the balance (cash, bank), the quantity held (currency, gold grams) or the
/// worth in the main currency (home, car, other). <see cref="HeldCurrency"/> is null for cash and bank accounts in the
/// main currency and for kinds that hold no currency.
/// </summary>
public sealed record SetupAsset(string Name, AssetKind Kind, Currency? HeldCurrency, decimal Amount);

/// <summary>Writes the wizard's choices into the staging store.</summary>
public static class SetupWriter
{
    /// <summary>Saves the household settings, skipping the ones already stored with these values (no extra change-log rows).</summary>
    public static void SaveSettings(BudgetStore store, string country, Currency main, PeriodSettings period, IReadOnlyList<ValuationUnit> units)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(period);
        ArgumentNullException.ThrowIfNull(units);
        if (store.Country != country)
        {
            store.SaveCountry(country);
        }

        if (store.LoadPeriodSettings() != period)
        {
            store.SavePeriodSettings(period);
        }

        if (store.MainCurrency != main || store.ValuationUnits is not { } saved || !saved.SequenceEqual(units))
        {
            store.SaveUnitSettings(main, units);
        }
    }

    /// <summary>The first month of an item: this budget month, or for a picked month of year the first such month from now on.</summary>
    public static BudgetMonth StartMonth(SetupItem item, BudgetMonth current)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item.Frequency == Frequency.Monthly || item.Month is not { } month)
        {
            return current;
        }

        return new BudgetMonth(month >= current.Month ? current.Year : current.Year + 1, month);
    }

    /// <summary>Adds the items in the main currency, with one expense or income group per group name.</summary>
    public static void AddItems(BudgetStore store, IReadOnlyList<SetupItem> items, Currency main, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(items);
        var current = store.Calendar.MonthOf(today);
        var groups = new Dictionary<(string, ItemKind), GroupId>();
        foreach (var item in items)
        {
            GroupId? groupId = null;
            if (!string.IsNullOrWhiteSpace(item.Group))
            {
                var key = (item.Group.Trim(), item.Kind);
                if (!groups.TryGetValue(key, out var id))
                {
                    id = GroupId.New();
                    store.AddGroup(new Group(id, key.Item1, item.Kind, main, Parent: null));
                    groups[key] = id;
                }

                groupId = id;
            }

            var planned = item.Amount is { } amount ? new Money(amount, main) : (Money?)null;
            var schedule = Schedule.MonthBased(item.Frequency, StartMonth(item, current), dueDay: null, ScheduleEnd.Never);
            store.AddItem(new Item(ItemId.New(), item.Name.Trim(), item.Kind, main, planned, schedule) { Group = groupId });
        }
    }

    /// <summary>The unit an asset row is counted in.</summary>
    public static ValuationUnit UnitOf(SetupAsset asset, Currency main)
    {
        ArgumentNullException.ThrowIfNull(asset);
        return asset.Kind switch
        {
            AssetKind.Metal => ValuationUnit.GoldGram,
            AssetKind.Currency or AssetKind.Cash or AssetKind.BankAccount => ValuationUnit.Of(asset.HeldCurrency ?? main),
            _ => ValuationUnit.Of(main),
        };
    }

    /// <summary>
    /// The units the first snapshot shows a rate for (main currency first, without a rate field): the valuation units,
    /// the rows' units and the currencies of the debts already in the store.
    /// </summary>
    public static IReadOnlyList<ValuationUnit> RateUnits(BudgetStore store, Currency main, IReadOnlyList<ValuationUnit> units,
        IReadOnlyList<SetupAsset> assets, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(assets);
        var debts = SnapshotDebts.Compute(SnapshotData.Sources(store), today, store.Calendar);
        var figures = assets.Select(a => UnitOf(a, main)).Concat(debts.Select(l => ValuationUnit.Of(l.Amount.Currency)));
        var shown = SnapshotRules.ShownUnits(ValuationUnit.Of(main), units, figures).Where(u => u != ValuationUnit.Of(main)).ToList();
        if (main != Currency.Parse("USD") && !shown.Contains(ValuationUnit.Usd))
        {
            shown.Add(ValuationUnit.Usd); // rates are stored per US dollar
        }

        return shown;
    }

    /// <summary>
    /// Opens the asset accounts and counts them, with the store's debts, in a snapshot dated today. Accounts other than
    /// cash and bank accounts start today at today's worth (the "start value" rule). <paramref name="shownRates"/> are
    /// "1 unit = x main currency" for every unit of <see cref="RateUnits"/> (per gram for metals); <paramref name="byHand"/>
    /// names those typed by hand.
    /// </summary>
    /// <exception cref="SnapshotRefusedException">A rate is missing.</exception>
    public static void AddAssetsAndSnapshot(BudgetStore store, IReadOnlyList<SetupAsset> assets, Currency main,
        IReadOnlyDictionary<ValuationUnit, decimal> shownRates, DateOnly today, IEnumerable<ValuationUnit>? byHand = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(assets);
        ArgumentNullException.ThrowIfNull(shownRates);
        if (assets.Count == 0)
        {
            return;
        }

        var mainUnit = ValuationUnit.Of(main);
        var debts = SnapshotDebts.Compute(SnapshotData.Sources(store), today, store.Calendar);
        var needed = assets.Select(a => UnitOf(a, main)).Concat(debts.Select(l => ValuationUnit.Of(l.Amount.Currency))).Append(ValuationUnit.Usd);
        if (needed.FirstOrDefault(u => u != mainUnit && !shownRates.ContainsKey(u)) is { Code: not null } missing)
        {
            throw new SnapshotRefusedException(SnapshotProblem.RateMissing, $"No rate for {missing}.");
        }

        var rates = RateTable.FromShown(mainUnit, shownRates, byHand);

        var lines = new List<SnapshotAccountLine>();
        var opened = new List<Asset>();
        foreach (var row in assets)
        {
            var asset = Open(row, main, rates, today);
            opened.Add(asset);
            lines.Add(new SnapshotAccountLine(asset.Id, row.Amount, asset.Kind.IsValued() ? main : null));
        }

        foreach (var asset in opened)
        {
            store.AddAsset(asset);
        }

        store.AddSnapshot(new Snapshot(SnapshotId.New(), today, rates, lines, debts));
    }

    private static Asset Open(SetupAsset row, Currency main, RateTable rates, DateOnly today)
    {
        var id = AssetId.New();
        var name = row.Name.Trim();
        if (row.Kind.IsBalance())
        {
            var held = row.HeldCurrency ?? main;
            return new Asset(id, name, row.Kind, held, held);
        }

        var quantity = row.Kind.HasQuantity() ? row.Amount : 1m;
        var worth = row.Kind.IsValued() ? row.Amount : rates.Convert(row.Amount, UnitOf(row, main), ValuationUnit.Of(main));
        var start = new StartPosition(quantity, decimal.Round(worth, 2), today);
        return new Asset(id, name, row.Kind, row.Kind.HoldsCurrency() ? row.HeldCurrency : null, main, start);
    }

    /// <summary>
    /// Saves what stays on this device once the wizard finished: the family key and sync folder (sync then starts with
    /// the window) and the family member this device belongs to.
    /// </summary>
    public static void SaveDevice(SetupOutcome outcome, string syncSettingsPath, ISecretStore secrets, string deviceSettingsPath)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        ArgumentNullException.ThrowIfNull(secrets);
        if (outcome.Sync is { } sync)
        {
            secrets.Save(SyncViewModel.KeyName, sync.Key.ToBytes());
            new SyncSettings(true, sync.FolderPath, null, null).Save(syncSettingsPath);
        }

        if (outcome.BackupKey is { } backupKey) // restored: later backups use the same key
        {
            secrets.Save(SyncViewModel.KeyName, backupKey.ToBytes());
        }

        DeviceSettings.SaveMember(deviceSettingsPath, outcome.DeviceMember);
    }
}
