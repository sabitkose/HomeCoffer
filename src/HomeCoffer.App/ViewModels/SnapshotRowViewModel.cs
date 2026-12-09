using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Snapshots;

namespace HomeCoffer.App.ViewModels;

/// <summary>One snapshot in the table: a cell per column; opened, what the table does not show.</summary>
public sealed partial class SnapshotRowViewModel : ObservableObject
{
    private readonly AssetsViewModel _screen;
    private readonly Snapshot _snapshot;
    private readonly IReadOnlyList<SnapshotColumn> _columns;
    private readonly Dictionary<AssetId, Asset> _assets;
    private readonly string[] _columnCells;
    private readonly WeightUnit _weight;
    private readonly bool _assetsOnly;
    private readonly ValuationUnit _main;
    private IReadOnlyList<string>? _history;

    public SnapshotRowViewModel(Snapshot snapshot, IReadOnlyList<SnapshotColumn> columns, IReadOnlyList<ValuationUnit> units, ValuationUnit main,
        ValuationUnit shown, IReadOnlyDictionary<AssetId, AssetState> states, AssetsViewModel screen, WeightUnit weight = WeightUnit.Gram,
        bool assetsOnly = false)
    {
        _weight = weight;
        _main = main;
        _assetsOnly = assetsOnly;
        ArgumentNullException.ThrowIfNull(units);
        ArgumentNullException.ThrowIfNull(states);
        _snapshot = snapshot ?? throw new ArgumentNullException(nameof(snapshot));
        _columns = columns ?? throw new ArgumentNullException(nameof(columns));
        _screen = screen ?? throw new ArgumentNullException(nameof(screen));
        _assets = states.ToDictionary(p => p.Key, p => p.Value.Asset);
        Id = snapshot.Id;
        DateText = DisplayText.Date(snapshot.Date);
        OpenLabel = DisplayText.Format(Strings.Snapshot_OpenLabel, DateText);
        _columnCells = _columns.Select(c => SnapshotText.Cell(_snapshot, c, _assets, weight)).ToArray();
        UnitTotalLines = units.Select(u => (Unit: u, Totals: SnapshotValuation.In(snapshot, u, _assets)))
            .Select(t => assetsOnly
                ? DisplayText.Format(Strings.Snapshot_UnitAssets, SnapshotText.Unit(t.Unit, weight), Total(t.Totals, x => x.TotalAssets))
                : DisplayText.Format(Strings.Snapshot_UnitTotals, SnapshotText.Unit(t.Unit, weight),
                    Total(t.Totals, x => x.TotalAssets), Total(t.Totals, x => x.TotalDebt), Total(t.Totals, x => x.NetWorth)))
            .ToArray();
        CorrectedLines = snapshot.Lines.Where(l => l.Corrected)
            .Select(l => DisplayText.Format(Strings.Snapshot_Line, SnapshotText.LineName(l), SnapshotText.LineAmount(l)))
            .ToArray();
        RateLines = snapshot.Rates.UsdPerUnit.Keys.Append(ValuationUnit.Usd)
            .Where(u => u != main && (u != ValuationUnit.Usd || snapshot.Rates.Has(main)))
            .OrderBy(u => u.Code, StringComparer.Ordinal)
            .Select(u => SnapshotText.Rate(u, main, snapshot.Rates, weight))
            .ToArray();
        WarningLines = SnapshotRules.Warnings(snapshot.Date, snapshot.Accounts, states)
            .Select(w => DisplayText.Format(Strings.Snapshot_Warning, _assets[w.Account].Name,
                AssetText.Quantity(_assets[w.Account], w.Held), AssetText.Quantity(_assets[w.Account], w.Counted)))
            .ToArray();
        ShowTotalsIn(shown);
    }

    public SnapshotId Id { get; }

    public string DateText { get; }

    public string OpenLabel { get; }

    /// <summary>A text per column of <see cref="AssetsViewModel.ColumnHeaders"/>: accounts, lines, money totals, then the three totals.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<string> Cells { get; private set; } = [];

    /// <summary>"TRY: Total assets … · Total debt … · Net worth …", one per valuation unit.</summary>
    public IReadOnlyList<string> UnitTotalLines { get; }

    public IReadOnlyList<string> CorrectedLines { get; }

    public bool HasCorrected => CorrectedLines.Count > 0;

    public IReadOnlyList<string> RateLines { get; }

    public IReadOnlyList<string> WarningLines { get; }

    public bool HasWarnings => WarningLines.Count > 0;

    /// <summary>The snapshot's saved versions, newest first; read from the change log when first asked.</summary>
    public IReadOnlyList<string> HistoryLines => !IsOpen ? [] : _history ??= SnapshotHistoryText.Entries(_screen.HistoryOf(Id), _assets, _main, _weight);

    [ObservableProperty]
    public partial bool IsOpen { get; private set; }

    [ObservableProperty]
    public partial bool ConfirmingDelete { get; private set; }

    /// <summary>
    /// Sets the cells to the column cells (computed once, they do not depend on the unit) plus the three totals in <paramref name="unit"/>;
    /// a snapshot narrowed to an owner's accounts shows only total assets.
    /// </summary>
    internal void ShowTotalsIn(ValuationUnit unit)
    {
        var totals = SnapshotValuation.In(_snapshot, unit, _assets);
        Cells = _assetsOnly
            ? [.. _columnCells, Total(totals, t => t.TotalAssets)]
            : [.. _columnCells, Total(totals, t => t.TotalAssets), Total(totals, t => t.TotalDebt), Total(totals, t => t.NetWorth)];
    }

    [RelayCommand]
    private void Toggle()
    {
        IsOpen = !IsOpen;
        OnPropertyChanged(nameof(HistoryLines));
    }

    [RelayCommand]
    private void Delete() => ConfirmingDelete = true;

    [RelayCommand]
    private void CancelDelete() => ConfirmingDelete = false;

    [RelayCommand]
    private void Edit() => _screen.EditSnapshot(Id);

    [RelayCommand]
    private void ConfirmDelete() => _screen.DeleteSnapshot(Id);

    private string Total(SnapshotTotals? totals, Func<SnapshotTotals, decimal> figure) =>
        totals is null ? Strings.Snapshots_Missing : SnapshotText.Amount(figure(totals), totals.Unit, _weight);
}
