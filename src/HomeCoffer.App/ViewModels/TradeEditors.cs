using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Data;
using HomeCoffer.Domain.Assets;

namespace HomeCoffer.App.ViewModels;

/// <summary>
/// Add or edit a purchase or sale: date (today suggested), quantity (not for home, car and other) and amount in the
/// cost currency. The account's whole history is checked as the user types. Editing an existing trade is reached from
/// the asset dialog and returns to it.
/// </summary>
public sealed partial class TradeEditorViewModel : ObservableObject
{
    private readonly BudgetStore _store;
    private readonly AssetsViewModel _screen;
    private readonly AssetState _state;
    private readonly TradeKind _kind;
    private readonly AssetTrade? _existing;
    private readonly Guid _id;
    private readonly bool _ready;
    private AssetTrade? _trade;

    private TradeEditorViewModel(BudgetStore store, AssetsViewModel screen, AssetState state, TradeKind kind, AssetTrade? existing)
    {
        _store = store;
        _screen = screen;
        _state = state;
        _kind = kind;
        _existing = existing;
        _id = existing?.Id ?? Guid.NewGuid();
        var asset = state.Asset;
        HasQuantity = asset.Kind.HasQuantity();
        var title = (existing is null, kind) switch
        {
            (true, TradeKind.Buy) => Strings.TradeEditor_TitleBuy,
            (true, _) => Strings.TradeEditor_TitleSell,
            (false, TradeKind.Buy) => Strings.TradeEditor_TitleEditBuy,
            _ => Strings.TradeEditor_TitleEditSell,
        };
        Title = DisplayText.Format(title, asset.Name);
        HeldText = HasQuantity
            ? DisplayText.Format(Strings.TradeEditor_Held, AssetText.Quantity(asset, AssetLedger.Position(state).Quantity))
            : null;
        ShowsSellsAll = !HasQuantity && kind == TradeKind.Sell;
        AmountLabel = DisplayText.Format(Strings.TradeEditor_Amount, asset.CostCurrency.Code);
        QuantityText = HasQuantity && existing is not null ? existing.Quantity.ToString(CultureInfo.CurrentCulture) : "";
        AmountText = existing?.Amount.Amount.ToString(CultureInfo.CurrentCulture) ?? "";
        Date = (existing?.Date ?? screen.Today).ToDateTime(TimeOnly.MinValue);
        _ready = true;
        Validate();
    }

    public static TradeEditorViewModel ForNew(BudgetStore store, AssetsViewModel screen, AssetId asset, TradeKind kind)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(screen);
        return new TradeEditorViewModel(store, screen, store.LoadAssetState(asset), kind, null);
    }

    /// <exception cref="KeyNotFoundException">The asset has no trade with this id.</exception>
    public static TradeEditorViewModel ForExisting(BudgetStore store, AssetsViewModel screen, AssetId asset, Guid tradeId)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(screen);
        var state = store.LoadAssetState(asset);
        var trade = state.Trades.SingleOrDefault(t => t.Id == tradeId) ?? throw new KeyNotFoundException($"No trade with id {tradeId}.");
        return new TradeEditorViewModel(store, screen, state, trade.Kind, trade);
    }

    public string Title { get; }

    public bool HasQuantity { get; }

    /// <summary>"Held: 25 g"; null for home, car and other.</summary>
    public string? HeldText { get; }

    /// <summary>A home, car or other sale: it sells the whole asset.</summary>
    public bool ShowsSellsAll { get; }

    /// <summary>"Amount (TRY)".</summary>
    public string AmountLabel { get; }

    [ObservableProperty]
    public partial string QuantityText { get; set; } = "";

    [ObservableProperty]
    public partial string AmountText { get; set; } = "";

    [ObservableProperty]
    public partial DateTime? Date { get; set; }

    [ObservableProperty]
    public partial string? QuantityError { get; private set; }

    [ObservableProperty]
    public partial string? AmountError { get; private set; }

    [ObservableProperty]
    public partial string? DateError { get; private set; }

    [ObservableProperty]
    public partial string? SaveError { get; private set; }

    [ObservableProperty]
    public partial bool CanSave { get; private set; }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (_ready && e.PropertyName is nameof(QuantityText) or nameof(AmountText) or nameof(Date))
        {
            Validate();
        }
    }

    [RelayCommand]
    private void Save()
    {
        if (!Validate() || _trade is not { } trade)
        {
            return;
        }

        try
        {
            if (_existing is null)
            {
                _store.AddTrade(trade);
            }
            else
            {
                _store.UpdateTrade(trade);
            }

            Done(changed: true);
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
    private void Cancel() => Done(changed: false);

    private void Done(bool changed)
    {
        if (_existing is null)
        {
            _screen.CloseDialog(changed);
        }
        else
        {
            _screen.ReturnToAsset(_state.Asset.Id, changed);
        }
    }

    private bool Validate()
    {
        SaveError = null;
        var quantity = InputNumber.ParseDecimal(QuantityText, out var quantityBad);
        var amount = InputNumber.ParseDecimal(AmountText, out var amountBad);
        quantityBad &= HasQuantity;
        var draft = new TradeDraft
        {
            Kind = _kind,
            HasQuantity = HasQuantity,
            Quantity = quantity,
            Amount = amount,
            Date = Date is { } date ? DateOnly.FromDateTime(date) : null,
        };
        var errors = draft.Validate(_screen.Today);

        // A pristine new dialog shows no "required" errors until the user has typed something.
        var pristine = _existing is null && QuantityText.Length == 0 && AmountText.Length == 0;
        string? ErrorOf(AssetField field) =>
            errors.Where(e => e.Field == field && !(pristine && e.Problem == AssetProblem.Required)).Select(AssetMessages.For).FirstOrDefault();
        QuantityError = quantityBad ? InputNumber.ErrorFor(QuantityText, Strings.CardEditor_NotANumber) : ErrorOf(AssetField.Quantity);
        AmountError = amountBad ? InputNumber.ErrorFor(AmountText, Strings.CardEditor_NotANumber) : ErrorOf(AssetField.Amount);
        DateError = ErrorOf(AssetField.Date);
        _trade = null;
        if (errors.Count == 0 && !quantityBad && !amountBad)
        {
            var trade = draft.ToTrade(_id, _state.Asset);
            var trades = _state.Trades.Where(t => t.Id != _id).Append(trade);
            if (AssetLedger.Problem(AssetState.Of(_state.Asset, trades, _state.Values), _screen.Today) is { } problem)
            {
                if (HasQuantity && problem == AssetProblem.Oversold)
                {
                    QuantityError = AssetMessages.For(AssetField.Quantity, problem);
                }
                else
                {
                    DateError = AssetMessages.For(AssetField.Date, problem);
                }
            }
            else
            {
                _trade = trade;
            }
        }

        CanSave = _trade is not null;
        return CanSave;
    }
}

/// <summary>
/// Add or edit a value record: amount (zero or more), currency (the cost currency suggested) and date (today
/// suggested). Editing an existing record is reached from the asset dialog and returns to it.
/// </summary>
public sealed partial class ValueEditorViewModel : ObservableObject
{
    private readonly BudgetStore _store;
    private readonly AssetsViewModel _screen;
    private readonly AssetState _state;
    private readonly AssetValue? _existing;
    private readonly Guid _id;
    private readonly IReadOnlyList<CurrencyOption> _currencies;
    private readonly bool _ready;
    private AssetValue? _value;

    private ValueEditorViewModel(BudgetStore store, AssetsViewModel screen, AssetState state, AssetValue? existing)
    {
        _store = store;
        _screen = screen;
        _state = state;
        _existing = existing;
        _id = existing?.Id ?? Guid.NewGuid();
        var asset = state.Asset;
        _currencies = CurrencyCatalog.Options(store.LoadItems().Select(i => i.Currency)
            .Concat(store.LoadAssetStates().Select(s => s.Asset.CostCurrency)));
        Title = DisplayText.Format(existing is null ? Strings.ValueEditor_Title : Strings.ValueEditor_TitleEdit, asset.Name);
        CurrencyChoices = _currencies.Select(c => c.Display).ToArray();
        var currency = existing?.Amount.Currency ?? asset.CostCurrency;
        CurrencyText = _currencies.FirstOrDefault(c => c.Currency == currency)?.Display ?? currency.Code;
        AmountText = existing?.Amount.Amount.ToString(CultureInfo.CurrentCulture) ?? "";
        Date = (existing?.Date ?? screen.Today).ToDateTime(TimeOnly.MinValue);
        _ready = true;
        Validate();
    }

    public static ValueEditorViewModel ForNew(BudgetStore store, AssetsViewModel screen, AssetId asset)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(screen);
        return new ValueEditorViewModel(store, screen, store.LoadAssetState(asset), null);
    }

    /// <exception cref="KeyNotFoundException">The asset has no value record with this id.</exception>
    public static ValueEditorViewModel ForExisting(BudgetStore store, AssetsViewModel screen, AssetId asset, Guid valueId)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(screen);
        var state = store.LoadAssetState(asset);
        var value = state.Values.SingleOrDefault(v => v.Id == valueId) ?? throw new KeyNotFoundException($"No value record with id {valueId}.");
        return new ValueEditorViewModel(store, screen, state, value);
    }

    public string Title { get; }

    public IReadOnlyList<string> CurrencyChoices { get; }

    [ObservableProperty]
    public partial string AmountText { get; set; } = "";

    [ObservableProperty]
    public partial string CurrencyText { get; set; } = "";

    [ObservableProperty]
    public partial DateTime? Date { get; set; }

    [ObservableProperty]
    public partial string? AmountError { get; private set; }

    [ObservableProperty]
    public partial string? CurrencyError { get; private set; }

    [ObservableProperty]
    public partial string? DateError { get; private set; }

    [ObservableProperty]
    public partial string? SaveError { get; private set; }

    [ObservableProperty]
    public partial bool CanSave { get; private set; }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (_ready && e.PropertyName is nameof(AmountText) or nameof(CurrencyText) or nameof(Date))
        {
            Validate();
        }
    }

    [RelayCommand]
    private void Save()
    {
        if (!Validate() || _value is not { } value)
        {
            return;
        }

        try
        {
            if (_existing is null)
            {
                _store.AddAssetValue(value);
            }
            else
            {
                _store.UpdateAssetValue(value);
            }

            Done(changed: true);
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
    private void Cancel() => Done(changed: false);

    private void Done(bool changed)
    {
        if (_existing is null)
        {
            _screen.CloseDialog(changed);
        }
        else
        {
            _screen.ReturnToAsset(_state.Asset.Id, changed);
        }
    }

    private bool Validate()
    {
        SaveError = null;
        var currency = CurrencyCatalog.Find(_currencies, CurrencyText)?.Currency;
        CurrencyError = currency is null ? Strings.Editor_CurrencyUnknown : null;
        var amount = InputNumber.ParseDecimal(AmountText, out var amountBad);
        var draft = new ValueDraft
        {
            Amount = amount,
            Currency = currency ?? _state.Asset.CostCurrency,
            Date = Date is { } date ? DateOnly.FromDateTime(date) : null,
        };
        var errors = draft.Validate(_screen.Today);
        var pristine = _existing is null && AmountText.Length == 0;
        string? ErrorOf(AssetField field) =>
            errors.Where(e => e.Field == field && !(pristine && e.Problem == AssetProblem.Required)).Select(AssetMessages.For).FirstOrDefault();
        AmountError = amountBad ? InputNumber.ErrorFor(AmountText, Strings.CardEditor_NotANumber) : ErrorOf(AssetField.Amount);
        DateError = ErrorOf(AssetField.Date);
        _value = null;
        if (errors.Count == 0 && !amountBad && currency is not null)
        {
            var value = draft.ToValue(_id, _state.Asset.Id);
            var values = _state.Values.Where(v => v.Id != _id).Append(value);
            if (AssetLedger.Problem(AssetState.Of(_state.Asset, _state.Trades, values), _screen.Today) is { } problem)
            {
                DateError = AssetMessages.For(AssetField.Date, problem);
            }
            else
            {
                _value = value;
            }
        }

        CanSave = _value is not null;
        return CanSave;
    }
}
