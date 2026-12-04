using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Data;
using HomeCoffer.Domain.Assets;

namespace HomeCoffer.App.ViewModels;

/// <summary>The Assets screen: totals per currency, open accounts grouped by kind, and the closed ones.</summary>
public sealed partial class AssetsViewModel : ObservableObject
{
    private readonly BudgetStore _store;
    private readonly TimeProvider _time;

    public AssetsViewModel(BudgetStore store, TimeProvider time)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _time = time ?? throw new ArgumentNullException(nameof(time));
        Refresh();
    }

    internal DateOnly Today => DateOnly.FromDateTime(_time.GetLocalNow().DateTime);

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
        var positions = new List<AssetPosition>();
        var open = new List<AssetBoxViewModel>();
        foreach (var state in _store.LoadAssetStates())
        {
            var position = AssetLedger.Position(state);
            positions.Add(position);
            if (position.IsClosed)
            {
                ClosedAssets.Add(new ClosedAssetRowViewModel(state, position, this));
            }
            else
            {
                open.Add(new AssetBoxViewModel(state, position, this));
            }
        }

        // Home and car share a group; groups follow the kind order, boxes the order added.
        foreach (var group in open.GroupBy(b => b.Kind == AssetKind.Car ? AssetKind.Home : b.Kind).OrderBy(g => g.Key))
        {
            Groups.Add(new AssetGroupViewModel(AssetText.Group(group.Key), group.ToArray()));
        }

        var totals = AssetLedger.Totals(positions);
        TotalText = totals.Count > 0
            ? DisplayText.Format(Strings.Assets_Total, string.Join(" · ", totals.Select(DisplayText.AmountWithCurrency)))
            : null;
        HasNoAssets = open.Count == 0;
        HasClosedAssets = ClosedAssets.Count > 0;
        ClosedAssetsText = DisplayText.Format(Strings.Assets_Closed, ClosedAssets.Count);
    }
}
