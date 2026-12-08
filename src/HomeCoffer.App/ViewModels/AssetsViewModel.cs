using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Data;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Snapshots;

namespace HomeCoffer.App.ViewModels;

/// <summary>A valuation unit in the "Show totals in" choice.</summary>
public sealed record UnitChoice(ValuationUnit Unit, string Label)
{
    public override string ToString() => Label;
}

/// <summary>The Net worth history screen: snapshots, totals per currency, open accounts grouped by kind, and the closed ones.</summary>
public sealed partial class AssetsViewModel : ObservableObject
{
    private readonly BudgetStore _store;
    private readonly TimeProvider _time;
    private readonly IRateSource _rates;

    public AssetsViewModel(BudgetStore store, TimeProvider time, IRateSource? rates = null)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _time = time ?? throw new ArgumentNullException(nameof(time));
        _rates = rates ?? NoRateSource.Instance;
        Refresh();
    }

    internal DateOnly Today => DateOnly.FromDateTime(_time.GetLocalNow().DateTime);

    /// <summary>Every snapshot by date, as loaded by the last <see cref="Refresh"/>.</summary>
    public IReadOnlyList<Snapshot> Snapshots { get; private set; } = [];

    /// <summary>The main currency as a unit; rates are shown in it.</summary>
    public ValuationUnit MainUnit { get; private set; } = ValuationUnit.Usd;

    /// <summary>The valuation units, main currency first.</summary>
    public IReadOnlyList<ValuationUnit> Units { get; private set; } = [];

    /// <summary>The table's headers after the Date column: accounts, lines, money totals, then the three totals.</summary>
    public ObservableCollection<string> ColumnHeaders { get; } = [];

    /// <summary>The "Show totals in" choices: the valuation units, main currency first.</summary>
    public ObservableCollection<UnitChoice> UnitChoices { get; } = [];

    /// <summary>The unit of the table's three total columns; not saved.</summary>
    [ObservableProperty]
    public partial UnitChoice? ShownUnit { get; set; }

    partial void OnShownUnitChanged(UnitChoice? value)
    {
        if (value is null)
        {
            return;
        }

        foreach (var row in SnapshotRows)
        {
            row.ShowTotalsIn(value.Unit);
        }
    }

    /// <summary>Newest first.</summary>
    public ObservableCollection<SnapshotRowViewModel> SnapshotRows { get; } = [];

    [ObservableProperty]
    public partial bool HasNoSnapshots { get; private set; }

    internal void DeleteSnapshot(SnapshotId id)
    {
        try
        {
            _store.DeleteSnapshot(id);
        }
        catch (KeyNotFoundException)
        {
            // Already gone: the refresh below shows the table as stored.
        }

        Refresh();
    }

    internal void CloseAsset(AssetId asset) => Dialog = new CloseAssetViewModel(_store, this, asset);

    public string TodayText => DisplayText.Format(Strings.PaymentTracking_Today, DisplayText.LongDate(Today));

    public ObservableCollection<AssetGroupViewModel> Groups { get; } = [];

    public ObservableCollection<ClosedAssetRowViewModel> ClosedAssets { get; } = [];

    /// <summary>"Total: 7,850,000 TRY · 1,200 USD"; null without an open, started account.</summary>
    [ObservableProperty]
    public partial string? TotalText { get; private set; }

    [ObservableProperty]
    public partial bool HasNoAssets { get; private set; }

    [ObservableProperty]
    public partial bool HasClosedAssets { get; private set; }

    [ObservableProperty]
    public partial string ClosedAssetsText { get; private set; } = "";

    /// <summary>The "Closed assets (n)" list is expanded.</summary>
    [ObservableProperty]
    public partial bool ShowsClosedAssets { get; set; }

    /// <summary>The open dialog: add / edit asset, purchase, sale or value.</summary>
    [ObservableProperty]
    public partial ObservableObject? Dialog { get; set; }

    public bool IsDialogOpen => Dialog is not null;

    partial void OnDialogChanged(ObservableObject? value) => OnPropertyChanged(nameof(IsDialogOpen));

    [RelayCommand]
    private void ToggleClosedAssets() => ShowsClosedAssets = !ShowsClosedAssets;

    [RelayCommand]
    private void AddAsset() => Dialog = AssetEditorViewModel.ForNew(_store, this);

    [RelayCommand]
    private void EditUnits() => Dialog = new UnitsEditorViewModel(_store, this);

    [RelayCommand]
    private void NewSnapshot() => Dialog = SnapshotEditorViewModel.ForNew(_store, this, _rates);

    internal void EditSnapshot(SnapshotId snapshot) => Dialog = SnapshotEditorViewModel.ForExisting(_store, this, snapshot, _rates);

    internal void EditAsset(AssetId asset) => Dialog = AssetEditorViewModel.ForExisting(_store, this, asset);

    internal void AddPurchase(AssetId asset) => Dialog = TradeEditorViewModel.ForNew(_store, this, asset, TradeKind.Buy);

    internal void AddSale(AssetId asset) => Dialog = TradeEditorViewModel.ForNew(_store, this, asset, TradeKind.Sell);

    internal void UpdateValue(AssetId asset) => Dialog = ValueEditorViewModel.ForNew(_store, this, asset);

    internal void EditTrade(AssetId asset, Guid trade) => Dialog = TradeEditorViewModel.ForExisting(_store, this, asset, trade);

    internal void EditValue(AssetId asset, Guid value) => Dialog = ValueEditorViewModel.ForExisting(_store, this, asset, value);

    /// <summary>Back from a trade or value dialog opened in the asset dialog: reopens that asset's dialog.</summary>
    internal void ReturnToAsset(AssetId asset, bool changed)
    {
        if (changed)
        {
            Refresh();
        }

        Dialog = AssetEditorViewModel.ForExisting(_store, this, asset);
    }

    /// <summary>Closes the dialog; after a change, redraws the screen.</summary>
    internal void CloseDialog(bool changed = false)
    {
        Dialog = null;
        if (changed)
        {
            Refresh();
        }
    }

    internal void Refresh()
    {
        Groups.Clear();
        ClosedAssets.Clear();
        Snapshots = _store.LoadSnapshots();
        var positions = new List<AssetPosition>();
        var balances = new List<Money>();
        var open = new List<AssetBoxViewModel>();
        var states = _store.LoadAssetStates();
        foreach (var stored in states)
        {
            // Snapshot figures of valued accounts count as value records; on the same date the snapshot wins (it comes last).
            var asset = stored.Asset;
            var state = AssetState.Of(asset, stored.Trades, [.. stored.Values, .. SnapshotRules.ValuesOf(asset, Snapshots)]);
            var position = AssetLedger.Position(state);
            positions.Add(position);
            if (position.IsClosed)
            {
                ClosedAssets.Add(new ClosedAssetRowViewModel(state, position, this));
                continue;
            }

            var balance = SnapshotRules.LatestBalance(asset, Snapshots);
            if (balance is { } b)
            {
                balances.Add(b.Balance);
            }

            open.Add(new AssetBoxViewModel(state, position, balance, this));
        }

        // Groups in their rank order; home and car share a group; boxes keep the order added.
        foreach (var group in open.GroupBy(b => b.Kind switch { AssetKind.Car => AssetKind.Home, AssetKind.BankAccount => AssetKind.Cash, var k => k })
                     .OrderBy(g => g.Key.GroupRank()))
        {
            Groups.Add(new AssetGroupViewModel(AssetText.Group(group.Key), group.ToArray()));
        }

        var totals = AssetLedger.Totals(positions, balances);
        TotalText = totals.Count > 0
            ? DisplayText.Format(Strings.Assets_Total, string.Join(" · ", totals.Select(DisplayText.AmountWithCurrency)))
            : null;
        HasNoAssets = open.Count == 0;
        HasClosedAssets = ClosedAssets.Count > 0;
        ClosedAssetsText = DisplayText.Format(Strings.Assets_Closed, ClosedAssets.Count);

        var main = UnitSettings.Main(_store);
        MainUnit = ValuationUnit.Of(main);
        var units = UnitSettings.Units(_store, main);
        var weight = UnitSettings.Weight(_store, main);
        Units = [.. units.Where(u => u == MainUnit), .. units.Where(u => u != MainUnit)];

        var byId = states.ToDictionary(s => s.Asset.Id);
        var assets = states.ToDictionary(s => s.Asset.Id, s => s.Asset);
        var columns = SnapshotTable.Columns(Snapshots, assets, MainUnit);
        ColumnHeaders.Clear();
        foreach (var header in columns.Select(c => SnapshotText.Header(c, assets, weight))
                     .Concat([Strings.Snapshot_TotalAssets, Strings.Snapshot_TotalDebt, Strings.Snapshot_NetWorth]))
        {
            ColumnHeaders.Add(header);
        }

        // Rows are rebuilt before the choice is reset, so OnShownUnitChanged only touches the new rows.
        var shown = Units.Contains(ShownUnit?.Unit ?? MainUnit) ? ShownUnit?.Unit ?? MainUnit : MainUnit;
        SnapshotRows.Clear();
        foreach (var snapshot in Snapshots.OrderByDescending(s => s.Date))
        {
            SnapshotRows.Add(new SnapshotRowViewModel(snapshot, columns, Units, MainUnit, shown, byId, this, weight));
        }

        UnitChoices.Clear();
        foreach (var unit in Units)
        {
            UnitChoices.Add(new UnitChoice(unit, SnapshotText.Unit(unit, weight)));
        }

        ShownUnit = UnitChoices.FirstOrDefault(c => c.Unit == shown);
        HasNoSnapshots = Snapshots.Count == 0;
    }
}
