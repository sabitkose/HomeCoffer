using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Snapshots;

namespace HomeCoffer.App.ViewModels;

/// <summary>A label and its value in every valuation unit.</summary>
public sealed record SnapshotTotalLine(string Label, string Values);

/// <summary>One snapshot in the table: its net worth per unit; opened, everything it counted.</summary>
public sealed partial class SnapshotRowViewModel : ObservableObject
{
    private readonly AssetsViewModel _screen;

    public SnapshotRowViewModel(Snapshot snapshot, IReadOnlyList<ValuationUnit> units, ValuationUnit main,
        IReadOnlyDictionary<AssetId, AssetState> states, AssetsViewModel screen)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(units);
        ArgumentNullException.ThrowIfNull(states);
        _screen = screen ?? throw new ArgumentNullException(nameof(screen));
        Id = snapshot.Id;
        DateText = DisplayText.Date(snapshot.Date);
        OpenLabel = DisplayText.Format(Strings.Snapshot_OpenLabel, DateText);
        var assets = states.ToDictionary(p => p.Key, p => p.Value.Asset);
        var totals = units.Select(u => SnapshotValuation.In(snapshot, u, assets)).ToArray();
        Cells = totals.Select(t => t is null ? Strings.Snapshots_Missing : SnapshotText.Amount(t.NetWorth, t.Unit)).ToArray();
        TotalLines =
        [
            new(Strings.Snapshot_TotalAssets, SnapshotText.Totals(totals, t => t.TotalAssets)),
            new(SnapshotText.SubtotalName(Subtotal.MoneyAssets), SnapshotText.Totals(totals, t => t.MoneyAssets)),
            new(SnapshotText.SubtotalName(Subtotal.Investments), SnapshotText.Totals(totals, t => t.Investments)),
            new(SnapshotText.SubtotalName(Subtotal.Valuables), SnapshotText.Totals(totals, t => t.Valuables)),
            new(SnapshotText.SubtotalName(Subtotal.Receivables), SnapshotText.Totals(totals, t => t.Receivables)),
            new(Strings.Snapshot_TotalDebt, SnapshotText.Totals(totals, t => t.TotalDebt)),
            new(Strings.Snapshot_NetWorth, SnapshotText.Totals(totals, t => t.NetWorth)),
        ];
        AccountLines = snapshot.Accounts
            .Select(l => DisplayText.Format(Strings.Snapshot_Line, assets[l.Account].Name, SnapshotText.Figure(assets[l.Account], l)))
            .ToArray();
        DebtLines = Lines(snapshot, DebtSide.Debt);
        ReceivableLines = Lines(snapshot, DebtSide.Receivable);
        RateLines = snapshot.Rates.UsdPerUnit.Keys.Append(ValuationUnit.Usd)
            .Where(u => u != main && (u != ValuationUnit.Usd || snapshot.Rates.Has(main)))
            .OrderBy(u => u.Code, StringComparer.Ordinal)
            .Select(u => SnapshotText.Rate(u, main, snapshot.Rates))
            .ToArray();
        WarningLines = SnapshotRules.Warnings(snapshot.Date, snapshot.Accounts, states)
            .Select(w => DisplayText.Format(Strings.Snapshot_Warning, assets[w.Account].Name,
                AssetText.Quantity(assets[w.Account], w.Held), AssetText.Quantity(assets[w.Account], w.Counted)))
            .ToArray();
    }

    public SnapshotId Id { get; }

    public string DateText { get; }

    public string OpenLabel { get; }

    /// <summary>The net worth in each valuation unit, in the table's column order.</summary>
    public IReadOnlyList<string> Cells { get; }

    public IReadOnlyList<SnapshotTotalLine> TotalLines { get; }

    public IReadOnlyList<string> AccountLines { get; }

    public IReadOnlyList<string> DebtLines { get; }

    public IReadOnlyList<string> ReceivableLines { get; }

    public IReadOnlyList<string> RateLines { get; }

    public IReadOnlyList<string> WarningLines { get; }

    public bool HasWarnings => WarningLines.Count > 0;

    [ObservableProperty]
    public partial bool IsOpen { get; private set; }

    [ObservableProperty]
    public partial bool ConfirmingDelete { get; private set; }

    [RelayCommand]
    private void Toggle() => IsOpen = !IsOpen;

    [RelayCommand]
    private void Delete() => ConfirmingDelete = true;

    [RelayCommand]
    private void CancelDelete() => ConfirmingDelete = false;

    [RelayCommand]
    private void Edit() => _screen.EditSnapshot(Id);

    [RelayCommand]
    private void ConfirmDelete() => _screen.DeleteSnapshot(Id);

    private static string[] Lines(Snapshot snapshot, DebtSide side) => snapshot.Lines.Where(l => l.Side == side)
        .Select(l =>
        {
            var text = DisplayText.Format(Strings.Snapshot_Line, SnapshotText.LineName(l), SnapshotText.Amount(l.Amount.Amount, ValuationUnit.Of(l.Amount.Currency)));
            return l.Corrected ? DisplayText.Format(Strings.Snapshot_Corrected, text) : text;
        })
        .ToArray();
}
