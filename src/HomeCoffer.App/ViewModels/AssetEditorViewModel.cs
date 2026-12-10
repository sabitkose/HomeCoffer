using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Data;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Family;
using HomeCoffer.Domain.Monetary;

namespace HomeCoffer.App.ViewModels;

/// <summary>One trade or value record in the asset dialog; <see cref="EditCommand"/> opens its own dialog.</summary>
public sealed record AssetHistoryRowViewModel(string Text, IRelayCommand? EditCommand, string EditLabel, IRelayCommand DeleteCommand, string DeleteLabel)
{
    public bool CanEdit => EditCommand is not null;
}

/// <summary>An owner choice in the asset dialog: a family member, or shared (null).</summary>
public sealed record OwnerOption(FamilyMemberId? Member, string Label)
{
    public override string ToString() => Label;
}

/// <summary>Messages shared by the asset dialogs.</summary>
internal static class AssetMessages
{
    public static string For(AssetField field, AssetProblem problem) => problem switch
    {
        AssetProblem.Required when field == AssetField.Name => Strings.AssetEditor_NameRequired,
        AssetProblem.Required => Strings.CardEditor_Required,
        AssetProblem.MustBePositive when field is AssetField.Quantity or AssetField.StartQuantity => Strings.Asset_QuantityPositive,
        AssetProblem.MustBePositive => Strings.CardEditor_Positive,
        AssetProblem.Negative => Strings.CardEditor_NotNegative,
        AssetProblem.InFuture => Strings.Asset_InFuture,
        AssetProblem.BeforeStart => Strings.Asset_BeforeStart,
        AssetProblem.NoHoldings => Strings.Asset_NoHoldings,
        AssetProblem.Oversold => Strings.Asset_Oversold,
        AssetProblem.AlreadyHeld => Strings.Asset_AlreadyHeld,
        AssetProblem.AfterClose => Strings.Asset_AfterClose,
        AssetProblem.Locked => Strings.AssetEditor_Locked,
        AssetProblem.NotTraded => Strings.Asset_NotTraded,
        AssetProblem.Counted => Strings.Asset_Counted,
        AssetProblem.Invalidates => Strings.Asset_Invalidates,
        AssetProblem.CloseBeforeSnapshot => Strings.Asset_CloseBeforeSnapshot,
        _ => Strings.AssetEditor_DeleteBlocked,
    };

    public static string For(AssetDraftError error) => For(error.Field, error.Problem);

    /// <summary>The reason the store gave for refusing an asset write.</summary>
    public static string For(AssetRefusedException refusal)
    {
        ArgumentNullException.ThrowIfNull(refusal);
        return For(AssetField.Asset, refusal.Problem);
    }
}

/// <summary>
/// Add or edit an asset account. Kind and currencies lock once it has a trade or a snapshot counts it; the start position
/// can change while the stored history stays valid. Cash and bank accounts have only a name and a currency, and are closed
/// (or reopened) instead of deleted once counted. Editing lists the trades and values; each can be edited (in its own dialog, which returns here) or deleted.
/// </summary>
public sealed partial class AssetEditorViewModel : ObservableObject
{
    private readonly BudgetStore _store;
    private readonly AssetsViewModel _screen;
    private readonly AssetId? _id;
    private readonly IReadOnlyList<CurrencyOption> _currencies;
    private readonly Currency _main;
    private readonly MetalSpec? _savedMetal;
    private readonly bool _ready;
    private AssetState? _state;
    private AssetDraft? _draft;

    private AssetEditorViewModel(BudgetStore store, AssetsViewModel screen, AssetState? state, AssetDraft draft)
    {
        _store = store;
        _screen = screen;
        _id = state?.Asset.Id;
        _currencies = CurrencyCatalog.Options(store.LoadItems().Select(i => i.Currency).Concat(store.LoadCards().Select(c => c.Currency))
            .Concat(store.LoadDebts().Select(d => d.Currency)).Concat(store.LoadLoans().Select(l => l.Currency))
            .Concat(store.LoadAssetStates().Select(s => s.Asset.CostCurrency)));
        IsNew = state is null;
        Title = IsNew ? Strings.AssetEditor_TitleNew : Strings.AssetEditor_TitleEdit;
        CurrencyChoices = _currencies.Select(c => c.Display).ToArray();
        _main = UnitSettings.Main(store);
        _savedMetal = state?.Asset.Metal;
        var metal = draft.Metal ?? new MetalSpec(Metal.Gold, MetalForm.Pure, UnitSettings.Weight(store, _main));
        MetalOptions = Enum.GetValues<Metal>().Select(m => new MetalOption(m, AssetText.MetalChoice(m))).ToArray();
        WeightOptions = Enum.GetValues<WeightUnit>().Select(u => new WeightUnitOption(u, AssetText.WeightChoice(u))).ToArray();
        SelectedMetal = MetalOptions.Single(o => o.Metal == metal.Metal);
        RefreshForms(metal.Form);
        SelectedWeight = WeightOptions.Single(o => o.Unit == (metal.Weight ?? UnitSettings.Weight(store, _main)));
        FinenessText = metal.Form == MetalForm.Custom ? Text(Math.Round(metal.Fineness * FinenessScale(metal.Metal), 6) / 1.000000m) : "";
        KindOptions = Enum.GetValues<AssetKind>().OrderBy(k => k.IsBalance() ? 0 : 1)
            .Select(k => new AssetKindOption(k, AssetText.Kind(k))).ToArray();
        NameText = draft.Name;
        SelectedKind = KindOptions.Single(o => o.Kind == draft.Kind);
        OwnerOptions = [new OwnerOption(null, Strings.Owner_Shared), .. store.LoadFamilyMembers().Select(m => new OwnerOption(m.Id, m.Name))];
        SelectedOwner = OwnerOptions.FirstOrDefault(o => o.Member == draft.Owner) ?? OwnerOptions[0];
        IsLiquid = draft.IsLiquid ?? draft.Kind.IsLiquidByDefault();
        HeldCurrencyText = draft.HeldCurrency is { } held ? Display(held) : "";
        CostCurrencyText = Display(draft.CostCurrency);
        StartQuantityText = Text(draft.StartQuantity);
        StartValueText = Text(draft.StartValue);
        StartDate = draft.StartDate?.ToDateTime(TimeOnly.MinValue);
        RefreshHistory();
        _ready = true;
        Update();
    }

    public static AssetEditorViewModel ForNew(BudgetStore store, AssetsViewModel screen, FamilyMemberId? owner = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(screen);
        var draft = AssetDraft.New(CurrencyCatalog.DefaultFor(store.LoadItems().Select(i => i.Currency), store.MainCurrency));
        return new AssetEditorViewModel(store, screen, null, draft with { Owner = owner });
    }

    public static AssetEditorViewModel ForExisting(BudgetStore store, AssetsViewModel screen, AssetId id)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(screen);
        var state = store.LoadAssetState(id);
        return new AssetEditorViewModel(store, screen, state, AssetDraft.FromAsset(state.Asset));
    }

    public string Title { get; }

    public bool IsNew { get; }

    public bool HasHistory => !IsNew;

    public IReadOnlyList<string> CurrencyChoices { get; }

    public IReadOnlyList<AssetKindOption> KindOptions { get; }

    /// <summary>Shared, then the family members.</summary>
    public IReadOnlyList<OwnerOption> OwnerOptions { get; }

    /// <summary>The owner choice is shown once the household has family members.</summary>
    public bool HasOwners => OwnerOptions.Count > 1;

    [ObservableProperty]
    public partial OwnerOption SelectedOwner { get; set; } = null!; // set in the constructor

    /// <summary>Starts at the kind's default and follows it when the kind changes.</summary>
    [ObservableProperty]
    public partial bool IsLiquid { get; set; }

    /// <summary>The kind holds one currency (currency, cash and bank accounts).</summary>
    public bool HasHeldCurrency => SelectedKind.Kind.HoldsCurrency();

    /// <summary>A cash or bank account: only name and currency.</summary>
    public bool IsBalanceKind => SelectedKind.Kind.IsBalance();

    /// <summary>The kind has a cost currency, a start position, trades and values.</summary>
    public bool IsTradedKind => !IsBalanceKind;

    /// <summary>The kind counts a quantity (metal, currency, investment).</summary>
    public bool HasQuantity => SelectedKind.Kind.HasQuantity();

    /// <summary>A metal account: metal, type, weight unit and (custom) fineness.</summary>
    public bool IsMetal => SelectedKind?.Kind == AssetKind.Metal;

    /// <summary>A weighed metal (not a coin): it has a weight unit.</summary>
    public bool HasWeight => IsMetal && SelectedForm?.Form.IsCoin() == false;

    /// <summary>A custom metal: the fineness is typed.</summary>
    public bool HasFineness => IsMetal && SelectedForm?.Form == MetalForm.Custom;

    /// <summary>"Karat (1–24)" for gold, "Fineness (‰)" for other metals.</summary>
    public string FinenessLabel => SelectedMetal.Metal == Metal.Gold ? Strings.AssetEditor_Karat : Strings.AssetEditor_Millesimal;

    public IReadOnlyList<MetalOption> MetalOptions { get; }

    /// <summary>The types offered for the chosen metal and the main currency, plus the saved one.</summary>
    public ObservableCollection<MetalFormOption> FormOptions { get; } = [];

    public IReadOnlyList<WeightUnitOption> WeightOptions { get; }

    [ObservableProperty]
    public partial MetalOption SelectedMetal { get; set; }

    [ObservableProperty]
    public partial MetalFormOption? SelectedForm { get; set; }

    [ObservableProperty]
    public partial WeightUnitOption SelectedWeight { get; set; }

    [ObservableProperty]
    public partial string FinenessText { get; set; } = "";

    [ObservableProperty]
    public partial string? FinenessError { get; private set; }

    public ObservableCollection<AssetHistoryRowViewModel> Trades { get; } = [];

    public ObservableCollection<AssetHistoryRowViewModel> Values { get; } = [];

    /// <summary>The account has a trade or is counted by a snapshot: kind and currencies cannot change and it cannot be deleted.</summary>
    [ObservableProperty]
    public partial bool IsLocked { get; private set; }

    /// <summary>A snapshot counts the account.</summary>
    [ObservableProperty]
    public partial bool IsCounted { get; private set; }

    [ObservableProperty]
    public partial string LockedText { get; private set; } = "";

    [ObservableProperty]
    public partial string DeleteBlockedText { get; private set; } = "";

    /// <summary>An open, counted cash or bank account: Close replaces Delete.</summary>
    [ObservableProperty]
    public partial bool ShowsClose { get; private set; }

    /// <summary>A closed cash or bank account.</summary>
    [ObservableProperty]
    public partial bool ShowsReopen { get; private set; }

    [ObservableProperty]
    public partial bool CanDelete { get; private set; }

    [ObservableProperty]
    public partial bool ShowsDeleteBlocked { get; private set; }

    [ObservableProperty]
    public partial string NameText { get; set; } = "";

    [ObservableProperty]
    public partial AssetKindOption SelectedKind { get; set; } = null!; // set in the constructor

    [ObservableProperty]
    public partial string HeldCurrencyText { get; set; } = "";

    [ObservableProperty]
    public partial string CostCurrencyText { get; set; } = "";

    [ObservableProperty]
    public partial string StartQuantityText { get; set; } = "";

    [ObservableProperty]
    public partial string StartValueText { get; set; } = "";

    [ObservableProperty]
    public partial DateTime? StartDate { get; set; }

    [ObservableProperty]
    public partial string? NameError { get; private set; }

    [ObservableProperty]
    public partial string? HeldCurrencyError { get; private set; }

    [ObservableProperty]
    public partial string? CostCurrencyError { get; private set; }

    [ObservableProperty]
    public partial string? StartQuantityError { get; private set; }

    [ObservableProperty]
    public partial string? StartValueError { get; private set; }

    [ObservableProperty]
    public partial string? StartDateError { get; private set; }

    [ObservableProperty]
    public partial string? SaveError { get; private set; }

    [ObservableProperty]
    public partial bool CanSave { get; private set; }

    [ObservableProperty]
    public partial bool ConfirmingDelete { get; private set; }

    [ObservableProperty]
    public partial bool ShowsDeleteButton { get; private set; }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName == nameof(SelectedKind))
        {
            if (_ready)
            {
                IsLiquid = SelectedKind.Kind.IsLiquidByDefault();
            }

            OnPropertyChanged(nameof(HasHeldCurrency));
            OnPropertyChanged(nameof(IsBalanceKind));
            OnPropertyChanged(nameof(IsTradedKind));
            OnPropertyChanged(nameof(HasQuantity));
            OnPropertyChanged(nameof(IsMetal));
        }

        if (e.PropertyName == nameof(SelectedMetal) && _ready)
        {
            RefreshForms(SelectedForm?.Form ?? MetalForm.Pure);
            OnPropertyChanged(nameof(FinenessLabel));
        }

        if (e.PropertyName is nameof(SelectedKind) or nameof(SelectedMetal) or nameof(SelectedForm))
        {
            OnPropertyChanged(nameof(HasWeight));
            OnPropertyChanged(nameof(HasFineness));
        }

        if (e.PropertyName is nameof(CanDelete) or nameof(ConfirmingDelete))
        {
            ShowsDeleteButton = CanDelete && !ConfirmingDelete;
        }

        if (e.PropertyName is nameof(NameText) or nameof(SelectedKind) or nameof(HeldCurrencyText) or nameof(CostCurrencyText)
            or nameof(StartQuantityText) or nameof(StartValueText) or nameof(StartDate) or nameof(SelectedMetal) or nameof(SelectedForm)
            or nameof(SelectedWeight) or nameof(FinenessText) or nameof(SelectedOwner) or nameof(IsLiquid))
        {
            Update();
        }
    }

    [RelayCommand]
    private void Save()
    {
        Update();
        if (!CanSave || _draft is not { } draft)
        {
            return;
        }

        try
        {
            if (_id is { } id)
            {
                _store.UpdateAsset(draft.ToAsset(id));
            }
            else
            {
                _store.AddAsset(draft.ToAsset(AssetId.New()));
            }

            _screen.CloseDialog(changed: true);
        }
        catch (AssetRefusedException refusal)
        {
            SaveError = AssetMessages.For(refusal);
        }
        catch (Exception error) when (error is InvalidOperationException or ArgumentException)
        {
            SaveError = Strings.Editor_SaveFailed;
        }
    }

    [RelayCommand]
    private void Cancel() => _screen.CloseDialog();

    [RelayCommand]
    private void Close()
    {
        if (_id is { } id)
        {
            _screen.CloseAsset(id);
        }
    }

    [RelayCommand]
    private void Reopen()
    {
        if (_id is not { } id)
        {
            return;
        }

        try
        {
            _store.ReopenAsset(id);
            _screen.CloseDialog(changed: true);
        }
        catch (Exception error) when (error is InvalidOperationException or ArgumentException or KeyNotFoundException)
        {
            SaveError = Strings.Editor_SaveFailed;
        }
    }

    [RelayCommand]
    private void Delete() => ConfirmingDelete = true;

    [RelayCommand]
    private void CancelDelete() => ConfirmingDelete = false;

    [RelayCommand]
    private void ConfirmDelete()
    {
        if (_id is not { } id || !CanDelete)
        {
            return;
        }

        try
        {
            _store.DeleteAsset(id);
            _screen.CloseDialog(changed: true);
        }
        catch (AssetRefusedException refusal)
        {
            SaveError = AssetMessages.For(refusal);
        }
        catch (InvalidOperationException)
        {
            SaveError = Strings.Editor_DeleteFailed;
        }
    }

    private void DeleteRow(Action delete)
    {
        try
        {
            delete();
            RefreshHistory();
            _screen.Refresh();
            Update();
        }
        catch (AssetRefusedException refusal)
        {
            SaveError = AssetMessages.For(refusal);
        }
        catch (InvalidOperationException)
        {
            SaveError = Strings.Editor_DeleteFailed;
        }
    }

    /// <summary>Reloads the trades and values, and the locks that follow from them.</summary>
    private void RefreshHistory()
    {
        Trades.Clear();
        Values.Clear();
        if (_id is not { } id)
        {
            return;
        }

        var state = _store.LoadAssetState(id);
        _state = state;
        var asset = state.Asset;
        IsCounted = _store.IsCounted(id);
        IsLocked = state.HasTrades || IsCounted;
        LockedText = state.HasTrades ? Strings.AssetEditor_Locked : Strings.AssetEditor_CountedLocked;
        CanDelete = !IsLocked;
        DeleteBlockedText = state.HasTrades ? Strings.AssetEditor_DeleteBlocked : Strings.AssetEditor_CountedDeleteBlocked;
        ShowsDeleteBlocked = !CanDelete && !asset.Kind.IsBalance();
        ShowsClose = asset.Kind.IsBalance() && asset.CloseDate is null && IsCounted;
        ShowsReopen = asset.Kind.IsBalance() && asset.CloseDate is not null;
        foreach (var trade in state.Trades)
        {
            var text = AssetText.Trade(state.Asset, trade);
            Trades.Add(new AssetHistoryRowViewModel(text, new RelayCommand(() => _screen.EditTrade(id, trade.Id)),
                DisplayText.Format(Strings.AssetEditor_EditRowLabel, text),
                new RelayCommand(() => DeleteRow(() => _store.DeleteTrade(trade.Id))), DisplayText.Format(Strings.LoanEditor_DeleteRowLabel, text)));
        }

        foreach (var value in state.Values)
        {
            var text = AssetText.Value(value);
            Values.Add(new AssetHistoryRowViewModel(text, new RelayCommand(() => _screen.EditValue(id, value.Id)),
                DisplayText.Format(Strings.AssetEditor_EditRowLabel, text),
                new RelayCommand(() => DeleteRow(() => _store.DeleteAssetValue(value.Id))), DisplayText.Format(Strings.LoanEditor_DeleteRowLabel, text)));
        }
    }

    private void Update()
    {
        if (!_ready)
        {
            return;
        }

        SaveError = null;
        var held = CurrencyCatalog.Find(_currencies, HeldCurrencyText)?.Currency;
        var cost = CurrencyCatalog.Find(_currencies, CostCurrencyText)?.Currency;
        var quantity = InputNumber.ParseDecimal(StartQuantityText, out var quantityBad);
        var value = InputNumber.ParseDecimal(StartValueText, out var valueBad);
        var balance = IsBalanceKind;
        quantityBad &= HasQuantity;
        valueBad &= !balance;
        var draft = new AssetDraft
        {
            Name = NameText,
            Kind = SelectedKind.Kind,
            HeldCurrency = HasHeldCurrency ? held : null,
            CostCurrency = (balance ? held : cost) ?? CurrencyCatalog.DefaultFor([]),
            StartQuantity = HasQuantity ? quantity : null,
            StartValue = balance ? null : value,
            StartDate = !balance && StartDate is { } date ? DateOnly.FromDateTime(date) : null,
            Metal = IsMetal ? ParseMetal() : null,
            Owner = SelectedOwner?.Member,
            IsLiquid = IsLiquid,
        };
        var errors = draft.Validate(_screen.Today);

        // A pristine new dialog shows no "required" errors until the user has typed a name.
        var pristine = IsNew && NameText.Length == 0;
        string? ErrorOf(AssetField field) =>
            errors.Where(e => e.Field == field && !(pristine && e.Problem == AssetProblem.Required)).Select(AssetMessages.For).FirstOrDefault();
        NameError = ErrorOf(AssetField.Name);
        HeldCurrencyError = HasHeldCurrency && held is null && !string.IsNullOrWhiteSpace(HeldCurrencyText)
            ? Strings.Editor_CurrencyUnknown
            : ErrorOf(AssetField.HeldCurrency);
        CostCurrencyError = !balance && cost is null ? Strings.Editor_CurrencyUnknown : null;
        StartQuantityError = quantityBad ? InputNumber.ErrorFor(StartQuantityText, Strings.CardEditor_NotANumber) : ErrorOf(AssetField.StartQuantity);
        StartValueError = valueBad ? InputNumber.ErrorFor(StartValueText, Strings.CardEditor_NotANumber) : ErrorOf(AssetField.StartValue);
        StartDateError = ErrorOf(AssetField.StartDate);
        var valid = errors.Count == 0 && (balance || cost is not null) && !quantityBad && !valueBad && (!IsMetal || draft.Metal is not null);
        if (valid && _state is { } state && HistoryProblem(draft, state) is { } problem)
        {
            // The new start would break the stored trades or values: say so under the start fields.
            if (HasQuantity && problem is AssetProblem.Oversold or AssetProblem.AlreadyHeld)
            {
                StartQuantityError = AssetMessages.For(AssetField.StartQuantity, problem);
            }
            else
            {
                StartDateError = AssetMessages.For(AssetField.StartDate, problem);
            }

            valid = false;
        }

        _draft = valid ? draft : null;
        CanSave = _draft is not null;
    }

    private AssetProblem? HistoryProblem(AssetDraft draft, AssetState state)
    {
        var kindOrHeldChanged = draft.Kind != state.Asset.Kind || draft.HeldCurrency != state.Asset.HeldCurrency
            || (draft.Kind == AssetKind.Metal && draft.Metal != state.Asset.Metal);
        if ((state.HasTrades && (kindOrHeldChanged || draft.CostCurrency != state.Asset.CostCurrency)) || (IsCounted && kindOrHeldChanged))
        {
            return AssetProblem.Locked;
        }

        var asset = draft.ToAsset(state.Asset.Id);
        asset = asset.Kind.IsBalance() ? asset with { CloseDate = state.Asset.CloseDate } : asset;
        return AssetLedger.Problem(AssetState.Of(asset, state.Trades, state.Values), _screen.Today);
    }

    /// <summary>The metal as chosen; null with the fineness error shown when a custom fineness is missing or out of range.</summary>
    private MetalSpec? ParseMetal()
    {
        FinenessError = null;
        if (SelectedForm is not { } form)
        {
            return null;
        }

        var metal = SelectedMetal.Metal;
        var weight = form.Form.IsCoin() ? (WeightUnit?)null : SelectedWeight.Unit;
        if (form.Form != MetalForm.Custom)
        {
            return new MetalSpec(metal, form.Form, weight);
        }

        var scale = FinenessScale(metal);
        var typed = InputNumber.ParseDecimal(FinenessText, out var bad);
        if (bad || typed is not { } value || value <= 0 || value > scale)
        {
            FinenessError = FinenessText.Length == 0 && typed is null && !bad ? Strings.CardEditor_Required
                : metal == Metal.Gold ? Strings.AssetEditor_KaratRange : Strings.AssetEditor_MillesimalRange;
            return null;
        }

        return new MetalSpec(metal, MetalForm.Custom, weight, value / scale);
    }

    /// <summary>Karats out of 24 for gold, thousandths for other metals.</summary>
    private static decimal FinenessScale(Metal metal) => metal == Metal.Gold ? 24m : 1000m;

    /// <summary>Offers the chosen metal's types and keeps <paramref name="keep"/> when it fits, else the pure form.</summary>
    private void RefreshForms(MetalForm keep)
    {
        var metal = SelectedMetal.Metal;
        var offered = MetalForms.Offered(metal, _main).ToList();
        if (_savedMetal is { } saved && saved.Metal == metal && !offered.Contains(saved.Form))
        {
            offered.Add(saved.Form);
        }

        FormOptions.Clear();
        foreach (var form in offered)
        {
            FormOptions.Add(new MetalFormOption(form, AssetText.Form(metal, form)));
        }

        SelectedForm = FormOptions.FirstOrDefault(o => o.Form == keep) ?? FormOptions[0];
    }

    private string Display(Currency currency) => _currencies.FirstOrDefault(c => c.Currency == currency)?.Display ?? currency.Code;

    private static string Text(decimal? value) => value?.ToString(CultureInfo.CurrentCulture) ?? "";
}
