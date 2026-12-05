using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Data;
using HomeCoffer.Domain.Assets;

namespace HomeCoffer.App.ViewModels;

/// <summary>Closes a cash or bank account on a date; it then moves to the closed list. Returns to the screen.</summary>
public sealed partial class CloseAssetViewModel : ObservableObject
{
    private readonly BudgetStore _store;
    private readonly AssetsViewModel _screen;
    private readonly AssetId _id;
    private readonly DateOnly? _lastCount;

    public CloseAssetViewModel(BudgetStore store, AssetsViewModel screen, AssetId id)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _screen = screen ?? throw new ArgumentNullException(nameof(screen));
        _id = id;
        Title = DisplayText.Format(Strings.CloseAsset_Title, store.LoadAssetState(id).Asset.Name);
        var dates = store.CountDates(id);
        _lastCount = dates.Count > 0 ? dates[^1] : null;
        Hint = _lastCount is { } last ? DisplayText.Format(Strings.CloseAsset_Hint, DisplayText.Date(last)) : null;
        Date = screen.Today.ToDateTime(TimeOnly.MinValue);
    }

    public string Title { get; }

    /// <summary>"Last counted on 01.06.2026."; null when no snapshot counts the account.</summary>
    public string? Hint { get; }

    [ObservableProperty]
    public partial DateTime? Date { get; set; }

    [ObservableProperty]
    public partial string? DateError { get; private set; }

    [ObservableProperty]
    public partial string? SaveError { get; private set; }

    [ObservableProperty]
    public partial bool CanSave { get; private set; }

    partial void OnDateChanged(DateTime? value) => Update();

    [RelayCommand]
    private void Save()
    {
        Update();
        if (!CanSave || Date is not { } date)
        {
            return;
        }

        try
        {
            _store.CloseAsset(_id, DateOnly.FromDateTime(date));
            _screen.CloseDialog(changed: true);
        }
        catch (AssetRefusedException refusal)
        {
            SaveError = AssetMessages.For(refusal);
        }
        catch (InvalidOperationException)
        {
            SaveError = Strings.Editor_SaveFailed;
        }
    }

    [RelayCommand]
    private void Cancel() => _screen.CloseDialog();

    private void Update()
    {
        SaveError = null;
        var date = Date is { } d ? DateOnly.FromDateTime(d) : (DateOnly?)null;
        DateError = date is not { } day ? Strings.CardEditor_Required
            : day > _screen.Today ? Strings.Asset_InFuture
            : _lastCount is { } last && day <= last ? Strings.Asset_CloseBeforeSnapshot
            : null;
        CanSave = DateError is null;
    }
}
