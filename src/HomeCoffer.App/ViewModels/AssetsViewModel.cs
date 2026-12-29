using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Export;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Data;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Family;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Snapshots;

namespace HomeCoffer.App.ViewModels;

/// <summary>A valuation unit in the "Show totals in" choice.</summary>
public sealed record UnitChoice(ValuationUnit Unit, string Label)
{
    public override string ToString() => Label;
}

/// <summary>A choice of the owner filter: everyone, a family member, or shared accounts (<see cref="Member"/> null).</summary>
public sealed record OwnerFilterOption(bool Everyone, FamilyMemberId? Member, string Label)
{
    public bool Keeps(Asset asset) => Everyone || asset.Owner == Member;

    public override string ToString() => Label;
}

/// <summary>The Net worth history screen: snapshots, totals per currency, open accounts grouped by kind, and the closed ones.</summary>
public sealed partial class AssetsViewModel : ObservableObject
{
    private readonly BudgetStore _store;
    private readonly TimeProvider _time;
    private readonly IRateSource _rates;
    private readonly FamilyMemberId? _member; // this device's member, the default owner of a new asset
    private bool _refreshing;

    public AssetsViewModel(BudgetStore store, TimeProvider time, IRateSource? rates = null, FamilyMemberId? member = null)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _time = time ?? throw new ArgumentNullException(nameof(time));
        _rates = rates ?? NoRateSource.Instance;
        _member = member;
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

        foreach (var row in _allRows)
        {
            row.ShowTotalsIn(value.Unit);
        }
    }

    /// <summary>Whether sold-off and closed accounts keep their columns in the table; not saved.</summary>
    [ObservableProperty]
    public partial bool ShowClosedColumns { get; set; }

    partial void OnShowClosedColumnsChanged(bool value) => Refresh();

    /// <summary>True when some counted account is closed, so there is something for the check box to show.</summary>
    [ObservableProperty]
    public partial bool HasClosedColumns { get; private set; }

    /// <summary>How many snapshot rows the table starts with, and how many each "show more" adds.</summary>
    private const int SnapshotPageSize = 5;

    private readonly List<SnapshotRowViewModel> _allRows = [];
    private int _rowLimit = SnapshotPageSize;

    /// <summary>The listed rows, newest first; older ones are added on request.</summary>
    public ObservableCollection<SnapshotRowViewModel> SnapshotRows { get; } = [];

    /// <summary>True while older snapshots are not listed yet.</summary>
    [ObservableProperty]
    public partial bool HasMoreSnapshots { get; private set; }

    [RelayCommand]
    private void ShowMoreSnapshots()
    {
        _rowLimit += SnapshotPageSize;
        ListRows();
    }

    /// <summary>Appends rows up to the limit, so the ones already listed stay open.</summary>
    private void ListRows()
    {
        foreach (var row in _allRows.Take(_rowLimit).Skip(SnapshotRows.Count))
        {
            SnapshotRows.Add(row);
        }

        HasMoreSnapshots = SnapshotRows.Count < _allRows.Count;
    }

    [ObservableProperty]
    public partial bool HasNoSnapshots { get; private set; }

    /// <summary>Everyone, each family member, then shared; offered once the household has family members.</summary>
    public ObservableCollection<OwnerFilterOption> OwnerFilters { get; } = [];

    [ObservableProperty]
    public partial bool HasOwnerFilter { get; private set; }

    /// <summary>The owner whose accounts the screen shows; not saved.</summary>
    [ObservableProperty]
    public partial OwnerFilterOption? OwnerFilter { get; set; }

    partial void OnOwnerFilterChanged(OwnerFilterOption? value)
    {
        if (!_refreshing)
        {
            Refresh();
        }
    }

    /// <summary>"Owner: Mum. Only these assets are shown; …"; null without a filter.</summary>
    [ObservableProperty]
    public partial string? FilterBannerText { get; private set; }

    /// <summary>Asks the person where to save a file; set by the view. Null while no window can ask.</summary>
    public IFileSaver? FileSaver { get; set; }

    /// <summary>"Saved net-worth-balances.csv." or why saving failed; null before the first export.</summary>
    [ObservableProperty]
    public partial string? ExportMessage { get; private set; }

    /// <summary>Asks the person for a file to read; set by the view.</summary>
    public Func<Task<PickedFile?>>? PickFile { get; set; }

    [RelayCommand]
    private void ImportSnapshots()
    {
        ExportMessage = null;
        Dialog = new SnapshotImportViewModel(_store, this, _rates);
    }

    internal void ReportImport(int count) => ExportMessage = DisplayText.Format(Strings.Import_Done, count);

    [RelayCommand]
    private Task ExportBalances() => ExportAsync("homecoffer-balances.csv", "csv",
        stream => FileExport.WriteCsv(stream, SnapshotExport.BalancesCsv(Snapshots, AllAssets(), _store.LoadFamilyMembers())));

    [RelayCommand]
    private Task ExportRatesAndDebts() => ExportAsync("homecoffer-rates-debts.csv", "csv",
        stream => FileExport.WriteCsv(stream, SnapshotExport.RatesAndDebtsCsv(Snapshots)));

    [RelayCommand]
    private Task ExportExcel() => ExportAsync("homecoffer-net-worth.xlsx", "xlsx", stream =>
    {
        var weight = UnitSettings.Weight(_store, MainUnit.AsCurrency);
        var assets = AllAssets();
        var sheet = SnapshotExport.Table(Snapshots, assets, MainUnit, Units, c => SnapshotText.Header(c, assets, weight),
            u => SnapshotText.Unit(u, weight),
            (Strings.Snapshots_Date, Strings.Snapshot_TotalAssets, Strings.Snapshot_TotalDebt, Strings.Snapshot_NetWorth));
        XlsxWriter.Write(stream, sheet, Strings.Export_SheetName);
    });

    private Dictionary<AssetId, Asset> AllAssets() => _store.LoadAssetStates().ToDictionary(s => s.Asset.Id, s => s.Asset);

    internal async Task ExportAsync(string suggestedName, string extension, Action<Stream> write) =>
        ExportMessage = await FileExport.SaveAsync(FileSaver, suggestedName, extension, write) ?? ExportMessage;

    [RelayCommand]
    private void ClearFilter() => OwnerFilter = OwnerFilters.FirstOrDefault();

    internal IReadOnlyList<SnapshotRevision> HistoryOf(SnapshotId id) => _store.LoadSnapshotHistory(id);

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
    private void AddAsset() => Dialog = AssetEditorViewModel.ForNew(_store, this, _member);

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
        _refreshing = true;
        try
        {
            RefreshOwnerFilters();
        }
        finally
        {
            _refreshing = false;
        }

        var filter = OwnerFilter is { Everyone: false } chosen ? chosen : null;
        FilterBannerText = filter is null ? null : DisplayText.Format(Strings.Assets_FilterBanner, filter.Label);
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
            if (filter is not null && !filter.Keeps(asset))
            {
                continue;
            }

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
        // An owner filter narrows each snapshot to that owner's accounts: debts, receivables and net worth have no owner and are hidden.
        var shownSnapshots = filter is null ? Snapshots
            : Snapshots.Select(s => SnapshotTable.AccountsOnly(s, assets, filter.Keeps)).OfType<Snapshot>().ToArray();
        var columns = SnapshotTable.Columns(shownSnapshots, assets, MainUnit);
        var closed = positions.Zip(states.Where(s => filter is null || filter.Keeps(s.Asset)))
            .Where(p => p.First.IsClosed)
            .Select(p => p.Second.Asset.Id)
            .ToHashSet();
        bool IsClosedColumn(SnapshotColumn column) => column.Account is { } account && closed.Contains(account);
        HasClosedColumns = columns.Any(IsClosedColumn);
        if (!ShowClosedColumns)
        {
            // Only the columns go: the figures stay in the snapshots, so the totals do not change.
            columns = [.. columns.Where(c => !IsClosedColumn(c))];
        }

        ColumnHeaders.Clear();
        string[] totalHeaders = filter is null
            ? [Strings.Snapshot_TotalAssets, Strings.Snapshot_TotalDebt, Strings.Snapshot_NetWorth]
            : [Strings.Snapshot_TotalAssets];
        foreach (var header in columns.Select(c => SnapshotText.Header(c, assets, weight)).Concat(totalHeaders))
        {
            ColumnHeaders.Add(header);
        }

        // Rows are rebuilt before the choice is reset, so OnShownUnitChanged only touches the new rows.
        var shown = Units.Contains(ShownUnit?.Unit ?? MainUnit) ? ShownUnit?.Unit ?? MainUnit : MainUnit;
        SnapshotRows.Clear();
        _allRows.Clear();
        foreach (var snapshot in shownSnapshots.OrderByDescending(s => s.Date))
        {
            _allRows.Add(new SnapshotRowViewModel(snapshot, columns, Units, UnitSettings.Direction(_store, main).Base(MainUnit), shown, byId, this, weight, assetsOnly: filter is not null));
        }

        ListRows();
        UnitChoices.Clear();
        foreach (var unit in Units)
        {
            UnitChoices.Add(new UnitChoice(unit, SnapshotText.Unit(unit, weight)));
        }

        ShownUnit = UnitChoices.FirstOrDefault(c => c.Unit == shown);
        HasNoSnapshots = shownSnapshots.Count == 0;
    }

    /// <summary>Opens the details of the snapshot <paramref name="id"/> in the table, with the owner filter cleared so its row is there.</summary>
    internal void OpenSnapshot(SnapshotId id)
    {
        Refresh();
        ClearFilter();
        var index = _allRows.FindIndex(r => r.Id == id);
        if (index >= _rowLimit)
        {
            _rowLimit = (index / SnapshotPageSize + 1) * SnapshotPageSize;
            ListRows();
        }

        if (index >= 0 && _allRows[index] is { IsOpen: false } row)
        {
            row.ToggleCommand.Execute(null);
        }
    }

    /// <summary>Rebuilds the owner choices from the family list and keeps the chosen one while it still exists.</summary>
    private void RefreshOwnerFilters()
    {
        var members = _store.LoadFamilyMembers();
        var kept = OwnerFilter;
        OwnerFilters.Clear();
        OwnerFilters.Add(new OwnerFilterOption(true, null, Strings.Assets_AllOwners));
        foreach (var member in members)
        {
            OwnerFilters.Add(new OwnerFilterOption(false, member.Id, member.Name));
        }

        OwnerFilters.Add(new OwnerFilterOption(false, null, Strings.Owner_Shared));
        HasOwnerFilter = members.Count > 0;
        OwnerFilter = HasOwnerFilter
            ? OwnerFilters.FirstOrDefault(o => o.Everyone == kept?.Everyone && o.Member == kept?.Member) ?? OwnerFilters[0]
            : OwnerFilters[0];
    }
}
