using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Data;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Snapshots;

namespace HomeCoffer.App.ViewModels;

/// <summary>The account fields of one subtotal in the snapshot dialog.</summary>
public sealed record SnapshotFieldGroup(string Title, IReadOnlyList<SnapshotAccountFieldViewModel> Fields);

/// <summary>One account's figure: a balance, grams, a quantity of currency, or an amount in a chosen currency.</summary>
public sealed partial class SnapshotAccountFieldViewModel : ObservableObject
{
    private readonly IReadOnlyList<CurrencyOption> _currencies;
    private readonly Action _changed;

    internal SnapshotAccountFieldViewModel(AssetState state, SnapshotAccountLine? line, bool isOptional, IReadOnlyList<CurrencyOption> currencies, Action changed)
    {
        State = state;
        IsOptional = isOptional;
        Hint = isOptional ? Strings.SnapshotEditor_LeftEmpty : null;
        _currencies = currencies;
        _changed = changed;
        var asset = state.Asset;
        Name = asset.Name;
        IsValued = asset.Kind.IsValued();
        UnitText = asset.Kind == AssetKind.Metal ? AssetText.QuantityUnit(asset) : asset.Kind.HoldsCurrency() ? asset.HeldCurrency!.Value.Code : "";
        CurrencyChoices = currencies.Select(c => c.Display).ToArray();
        AmountText = line?.Amount.ToString(CultureInfo.CurrentCulture) ?? "";
        var currency = line?.Currency ?? asset.CostCurrency;
        CurrencyText = currencies.FirstOrDefault(c => c.Currency == currency)?.Display ?? currency.Code;
    }

    internal AssetState State { get; }

    public AssetId Account => State.Asset.Id;

    public string Name { get; }

    /// <summary>An account an edited snapshot did not count: left empty it stays out.</summary>
    internal bool IsOptional { get; }

    /// <summary>"Left empty, not counted" on an optional field; null otherwise.</summary>
    public string? Hint { get; }

    /// <summary>An optional field with nothing typed: it adds no line.</summary>
    internal bool IsSkipped => IsOptional && string.IsNullOrWhiteSpace(AmountText);

    /// <summary>"g", the held currency, or empty for valued kinds (they choose a currency).</summary>
    public string UnitText { get; }

    /// <summary>Investment, home, car or other: an amount in a chosen currency.</summary>
    public bool IsValued { get; }

    public IReadOnlyList<string> CurrencyChoices { get; }

    [ObservableProperty]
    public partial string AmountText { get; set; } = "";

    [ObservableProperty]
    public partial string CurrencyText { get; set; } = "";

    [ObservableProperty]
    public partial string? AmountError { get; private set; }

    [ObservableProperty]
    public partial string? CurrencyError { get; private set; }

    /// <summary>"Purchases and sales say 20 g, this snapshot says 22 g"; null when they agree.</summary>
    [ObservableProperty]
    public partial string? WarningText { get; internal set; }

    /// <summary>The unit of the figure; null while a valued account's currency is unknown.</summary>
    internal ValuationUnit? Unit => IsValued
        ? CurrencyCatalog.Find(_currencies, CurrencyText)?.Currency is { } currency ? ValuationUnit.Of(currency) : null
        : SnapshotRules.UnitOf(State.Asset, new SnapshotAccountLine(Account, 0));

    partial void OnAmountTextChanged(string value) => _changed();

    partial void OnCurrencyTextChanged(string value) => _changed();

    /// <summary>The figure as a line, or null with the errors shown (or none, for a skipped field).</summary>
    internal SnapshotAccountLine? Parse()
    {
        if (IsSkipped)
        {
            AmountError = null;
            CurrencyError = null;
            return null;
        }

        var amount = InputNumber.ParseDecimal(AmountText, out var bad);
        var currency = IsValued ? CurrencyCatalog.Find(_currencies, CurrencyText)?.Currency : null;
        AmountError = bad ? InputNumber.ErrorFor(AmountText, Strings.CardEditor_NotANumber)
            : amount is not { } value ? Strings.CardEditor_Required
            : value < 0 && State.Asset.Kind != AssetKind.BankAccount ? Strings.Snapshot_Negative
            : null;
        CurrencyError = IsValued && currency is null ? Strings.Editor_CurrencyUnknown : null;
        return AmountError is null && CurrencyError is null ? new SnapshotAccountLine(Account, amount!.Value, currency) : null;
    }
}

/// <summary>A debt or receivable line; typing marks it corrected, "Back to computed" restores the computed amount.</summary>
public sealed partial class SnapshotLineFieldViewModel : ObservableObject
{
    private readonly Money? _computed;
    private readonly Action _changed;
    private bool _quiet = true;

    internal SnapshotLineFieldViewModel(SnapshotDebtLine line, Money? computed, Action changed)
    {
        Line = line;
        _computed = computed;
        _changed = changed;
        Name = SnapshotText.LineName(line);
        UnitText = line.Amount.Currency.Code;
        AmountText = Text(line.Amount.Amount);
        IsCorrected = line.Corrected;
        _quiet = false;
    }

    internal SnapshotDebtLine Line { get; }

    public string Name { get; }

    public string UnitText { get; }

    [ObservableProperty]
    public partial string AmountText { get; set; } = "";

    [ObservableProperty]
    public partial string? AmountError { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanGoBack))]
    public partial bool IsCorrected { get; private set; }

    /// <summary>Corrected, and the line's source still computes an amount on this date.</summary>
    public bool CanGoBack => IsCorrected && _computed is not null;

    partial void OnAmountTextChanged(string value)
    {
        if (!_quiet)
        {
            IsCorrected = true;
        }

        _changed();
    }

    [RelayCommand]
    private void BackToComputed()
    {
        if (_computed is not { } computed)
        {
            return;
        }

        _quiet = true;
        AmountText = Text(computed.Amount);
        IsCorrected = false;
        _quiet = false;
        _changed();
    }

    /// <summary>The line with the typed amount, or null with the error shown.</summary>
    internal SnapshotDebtLine? Parse()
    {
        var amount = InputNumber.ParseDecimal(AmountText, out var bad);
        AmountError = bad ? InputNumber.ErrorFor(AmountText, Strings.CardEditor_NotANumber)
            : amount is not { } value ? Strings.CardEditor_Required
            : value < 0 ? Strings.CardEditor_NotNegative
            : null;
        return AmountError is null
            ? Line with { Amount = new Money(amount!.Value, Line.Amount.Currency), Corrected = IsCorrected }
            : null;
    }

    private static string Text(decimal amount) => amount.ToString(CultureInfo.CurrentCulture);
}

/// <summary>
/// "1 USD = [40] TRY": one rate, shown in the main currency; a metal's rate is per the household weight unit ("1 oz gold").
/// </summary>
public sealed partial class SnapshotRateFieldViewModel : ObservableObject
{
    private readonly Action _changed;
    private readonly decimal _scale;
    private bool _filling;

    /// <summary>
    /// A field for <paramref name="unit"/> showing <paramref name="shown"/> ("1 unit = x main", per gram for metals; null
    /// leaves it empty) in <paramref name="weight"/> for metals; <paramref name="byHand"/> when the edited snapshot's rate
    /// was typed by hand. <paramref name="changed"/> runs on every change; <paramref name="main"/> is the main currency.
    /// </summary>
    internal SnapshotRateFieldViewModel(ValuationUnit unit, ValuationUnit main, WeightUnit weight, decimal? shown, bool byHand, Action changed)
    {
        Unit = unit;
        _scale = unit.IsMetal ? weight.Grams() : 1m;
        Label = DisplayText.Format(Strings.SnapshotEditor_RateLabel, SnapshotText.Unit(unit, weight));
        MainText = SnapshotText.Unit(main);
        Help = unit.IsMetal ? Strings.SnapshotEditor_MetalPriceHelp : null;
        _changed = changed;
        Fill(shown, null);
        IsByHand = byHand;
    }

    public ValuationUnit Unit { get; }

    public string Label { get; }

    public string MainText { get; }

    /// <summary>For metals: type the buying price.</summary>
    public string? Help { get; }

    [ObservableProperty]
    public partial string Text { get; set; } = "";

    [ObservableProperty]
    public partial string? Error { get; private set; }

    /// <summary>Where the rate came from when that needs saying: an earlier day, or not found online.</summary>
    [ObservableProperty]
    public partial string? Note { get; private set; }

    /// <summary>The user changed the text; fetched rates no longer replace it.</summary>
    public bool IsTyped { get; private set; }

    /// <summary>The rate was typed by hand (now, or when the snapshot was saved) rather than fetched or carried over.</summary>
    [ObservableProperty]
    public partial bool IsByHand { get; private set; }

    partial void OnTextChanged(string value)
    {
        if (!_filling)
        {
            IsTyped = true;
            IsByHand = true;
            Note = null;
        }

        _changed();
    }

    /// <summary>Sets a rate the user did not type (per gram for metals); null empties the field.</summary>
    internal void Fill(decimal? shown, string? note)
    {
        _filling = true;
        try
        {
            Text = shown is { } rate ? (Math.Round(rate * _scale, 8) / 1.000000000000000000000000000m).ToString(CultureInfo.CurrentCulture) : "";
            Note = note;
            IsByHand = false;
        }
        finally
        {
            _filling = false;
        }
    }

    internal void ClearNote() => Note = null;

    /// <summary>The typed rate as "1 unit = x main" (per gram for metals); null with the error shown.</summary>
    internal decimal? Parse()
    {
        var rate = InputNumber.ParseDecimal(Text, out var bad);
        Error = bad ? InputNumber.ErrorFor(Text, Strings.CardEditor_NotANumber)
            : rate is not { } value ? Strings.Snapshot_RateRequired
            : value <= 0 ? Strings.CardEditor_Positive
            : null;
        return Error is null ? rate / _scale : null;
    }
}

/// <summary>
/// Take or edit a snapshot: the date, a figure for every account held on it, the debt and receivable lines, and the
/// rates. Changing the date recounts the eligible accounts (typed figures stay) and the lines that were not corrected.
/// </summary>
public sealed partial class SnapshotEditorViewModel : ObservableObject
{
    private readonly BudgetStore _store;
    private readonly AssetsViewModel _screen;
    private readonly Snapshot? _existing;
    private readonly SnapshotId _id;
    private readonly IReadOnlyList<AssetState> _states;
    private readonly IReadOnlyDictionary<AssetId, AssetState> _byId;
    private readonly IReadOnlyList<Snapshot> _others;
    private readonly SnapshotSources _sources;
    private readonly Currency _main;
    private readonly ValuationUnit _mainUnit;
    private readonly WeightUnit _weight;
    private readonly IReadOnlyList<ValuationUnit> _units;
    private readonly IReadOnlyList<CurrencyOption> _currencies;
    private readonly IRateSource _rateSource;
    private readonly RateDirection _direction;
    private readonly ValuationUnit _rateBase;
    private bool _ready;
    private int _fetchVersion;
    private DateOnly? _requestedFor;
    private DateOnly? _fetchedFor;
    private IReadOnlyDictionary<ValuationUnit, RateQuote>? _fetched;
    private DateOnly _builtFor;
    private Snapshot? _snapshot;

    private SnapshotEditorViewModel(BudgetStore store, AssetsViewModel screen, Snapshot? existing, IRateSource rateSource)
    {
        _store = store;
        _rateSource = rateSource;
        _screen = screen;
        _existing = existing;
        _id = existing?.Id ?? SnapshotId.New();
        _states = store.LoadAssetStates();
        _byId = _states.ToDictionary(s => s.Asset.Id);
        _others = store.LoadSnapshots().Where(s => s.Id != _id).ToArray();
        _sources = SnapshotData.Sources(store);
        _main = UnitSettings.Main(store);
        _mainUnit = ValuationUnit.Of(_main);
        _units = UnitSettings.Units(store, _main);
        _weight = UnitSettings.Weight(store, _main);
        _direction = UnitSettings.Direction(store, _main);
        _rateBase = _direction.Base(_mainUnit);
        _currencies = CurrencyCatalog.Options(UnitSettings.CurrenciesInUse(store));
        IsNew = existing is null;
        Title = IsNew ? Strings.SnapshotEditor_TitleNew : Strings.SnapshotEditor_TitleEdit;
        _builtFor = existing?.Date ?? screen.Today;
        Date = _builtFor.ToDateTime(TimeOnly.MinValue);
        BuildAccounts();
        BuildLines(existing?.Lines ?? Compute(_builtFor));
        _ready = true;
        Update();
    }

    public static SnapshotEditorViewModel ForNew(BudgetStore store, AssetsViewModel screen, IRateSource? rateSource = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(screen);
        return new SnapshotEditorViewModel(store, screen, null, rateSource ?? NoRateSource.Instance);
    }

    /// <exception cref="InvalidOperationException">No snapshot has this id.</exception>
    public static SnapshotEditorViewModel ForExisting(BudgetStore store, AssetsViewModel screen, SnapshotId id,
        IRateSource? rateSource = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(screen);
        return new SnapshotEditorViewModel(store, screen, store.LoadSnapshots().Single(s => s.Id == id),
            rateSource ?? NoRateSource.Instance);
    }

    /// <summary>True while the rates of the picked date are being fetched.</summary>
    [ObservableProperty]
    public partial bool IsFetchingRates { get; private set; }

    /// <summary>The fetch started last; tests await it.</summary>
    internal Task RatesFetched { get; private set; } = Task.CompletedTask;

    public string Title { get; }

    public bool IsNew { get; }

    public ObservableCollection<SnapshotFieldGroup> Groups { get; } = [];

    public ObservableCollection<SnapshotLineFieldViewModel> Debts { get; } = [];

    public ObservableCollection<SnapshotLineFieldViewModel> Receivables { get; } = [];

    public ObservableCollection<SnapshotRateFieldViewModel> Rates { get; } = [];

    [ObservableProperty]
    public partial DateTime? Date { get; set; }

    [ObservableProperty]
    public partial string? DateError { get; private set; }

    [ObservableProperty]
    public partial bool HasNoDebts { get; private set; }

    [ObservableProperty]
    public partial bool HasNoReceivables { get; private set; }

    /// <summary>"Net worth: 56,000 TRY · 1,400 USD · 18.67 g gold" while the form is valid.</summary>
    [ObservableProperty]
    public partial string? PreviewText { get; private set; }

    [ObservableProperty]
    public partial string? SaveError { get; private set; }

    [ObservableProperty]
    public partial bool CanSave { get; private set; }

    partial void OnDateChanged(DateTime? value) => Update();

    [RelayCommand]
    private void Save()
    {
        Update();
        if (!CanSave || _snapshot is not { } snapshot)
        {
            return;
        }

        try
        {
            if (!UnitSettings.IsSaved(_store))
            {
                _store.SaveUnitSettings(_main, _units, _weight, _direction);
            }

            if (_existing is null)
            {
                _store.AddSnapshot(snapshot);
            }
            else
            {
                _store.UpdateSnapshot(snapshot);
            }

            _screen.CloseDialog(changed: true);
        }
        catch (SnapshotRefusedException refusal)
        {
            SaveError = SnapshotText.Problem(refusal.Problem);
        }
        catch (Exception error) when (error is InvalidOperationException or ArgumentException or KeyNotFoundException)
        {
            SaveError = Strings.Editor_SaveFailed;
        }
    }

    [RelayCommand]
    private void Cancel() => _screen.CloseDialog();

    private IReadOnlyList<SnapshotDebtLine> Compute(DateOnly date) => SnapshotDebts.Compute(_sources, date, _store.Calendar);

    /// <summary>
    /// One field per account held on the date; a field already shown keeps what was typed. Editing a snapshot shows the
    /// accounts it counts with their figures and the other eligible accounts empty and optional.
    /// </summary>
    private void BuildAccounts()
    {
        var kept = Groups.SelectMany(g => g.Fields).ToDictionary(f => f.Account);
        var fields = _states.Where(s => SnapshotRules.IsEligible(s, _builtFor))
            .Select(s => kept.GetValueOrDefault(s.Asset.Id) ?? NewField(s))
            .ToArray();
        Groups.Clear();
        foreach (var group in fields.GroupBy(f => SnapshotRules.SubtotalOf(f.State.Asset.Kind)).OrderBy(g => g.Key))
        {
            Groups.Add(new SnapshotFieldGroup(SnapshotText.SubtotalName(group.Key), group.ToArray()));
        }
    }

    private SnapshotAccountFieldViewModel NewField(AssetState state)
    {
        if (_existing is null)
        {
            return new SnapshotAccountFieldViewModel(state, SnapshotPrefill.Account(state, _builtFor, _others), false, _currencies, Update);
        }

        var counted = _existing.Accounts.FirstOrDefault(l => l.Account == state.Asset.Id);
        return new SnapshotAccountFieldViewModel(state, counted, counted is null, _currencies, Update);
    }

    private void BuildLines(IReadOnlyList<SnapshotDebtLine> lines)
    {
        var computed = Compute(_builtFor).ToDictionary(l => l.Key);
        Debts.Clear();
        Receivables.Clear();
        foreach (var line in lines)
        {
            var field = new SnapshotLineFieldViewModel(line, computed.GetValueOrDefault(line.Key)?.Amount, Update);
            (line.Side == DebtSide.Debt ? Debts : Receivables).Add(field);
        }

        HasNoDebts = Debts.Count == 0;
        HasNoReceivables = Receivables.Count == 0;
    }

    /// <summary>
    /// A rate field per unit the dialog needs. Fields already shown stay as they are; a new one starts from the fetched
    /// rate if there is one, else from the snapshot's own or the last known rate.
    /// </summary>
    private void BuildRates(IEnumerable<SnapshotAccountFieldViewModel> fields, IEnumerable<SnapshotLineFieldViewModel> lines)
    {
        var figureUnits = fields.Select(f => f.Unit).Where(u => u is not null).Select(u => u!.Value)
            .Concat(lines.Select(l => ValuationUnit.Of(l.Line.Amount.Currency)));
        var wanted = SnapshotRules.ShownUnits(_mainUnit, _units, figureUnits, _direction);
        if (wanted.SequenceEqual(Rates.Select(r => r.Unit)))
        {
            return;
        }

        var shown = Rates.ToDictionary(r => r.Unit);
        Rates.Clear();
        foreach (var unit in wanted)
        {
            if (!shown.TryGetValue(unit, out var field))
            {
                field = new SnapshotRateFieldViewModel(unit, _rateBase, _weight, _existing?.Rates.ShownIn(unit, _rateBase) ?? LastKnown(unit),
                    _existing?.Rates.IsByHand(unit) == true, Update);
                if (_fetchedFor == _builtFor && _fetched is not null)
                {
                    ApplyFetched(field, _fetched);
                }
            }

            Rates.Add(field);
        }
    }

    /// <summary>Fetches the rates of <paramref name="date"/> and fills the fields the user has not typed.</summary>
    private void FetchRates(DateOnly date)
    {
        var version = ++_fetchVersion;
        _requestedFor = date;
        _fetched = null;
        _fetchedFor = null;
        IsFetchingRates = true;
        foreach (var field in Rates.Where(NeedsFetch))
        {
            field.ClearNote();
        }

        RatesFetched = Run();

        async Task Run()
        {
            var quotes = await _rateSource.FetchAsync(date, CancellationToken.None).ConfigureAwait(true);
            if (version != _fetchVersion)
            {
                return;
            }

            _fetched = quotes;
            _fetchedFor = date;
            IsFetchingRates = false;
            _ready = false;
            try
            {
                foreach (var field in Rates)
                {
                    ApplyFetched(field, quotes);
                }
            }
            finally
            {
                _ready = true;
            }

            Update();
        }
    }

    private bool NeedsFetch(SnapshotRateFieldViewModel field) => !field.IsTyped && _existing?.Rates.Has(field.Unit) != true;

    /// <summary>
    /// Puts a fetched rate in a field the user has not typed. An edited snapshot keeps its frozen rates; only a unit it
    /// has no rate for is filled.
    /// </summary>
    private void ApplyFetched(SnapshotRateFieldViewModel field, IReadOnlyDictionary<ValuationUnit, RateQuote> quotes)
    {
        if (!NeedsFetch(field))
        {
            return;
        }

        if (RateQuotes.Shown(quotes, field.Unit, _rateBase) is { } found)
        {
            field.Fill(found.Rate,
                found.Date == _builtFor ? null : DisplayText.Format(Strings.SnapshotEditor_RateFrom, DisplayText.LongDate(found.Date)));
        }
        else
        {
            var last = LastKnown(field.Unit);
            field.Fill(last, last is null ? Strings.SnapshotEditor_RateNotFound : Strings.SnapshotEditor_RateNotFoundKept);
        }
    }

    /// <summary>The unit's rate in the latest snapshot before the date that has one; empty when none has.</summary>
    private decimal? LastKnown(ValuationUnit unit) =>
        new RateTable(SnapshotPrefill.Rates(_builtFor, _others)).ShownIn(unit, _rateBase);

    private void Update()
    {
        if (!_ready)
        {
            return;
        }

        // Rebuilding sets field texts, which call back here: hold those calls until this pass ends.
        _ready = false;
        try
        {
            Validate();
        }
        finally
        {
            _ready = true;
        }
    }

    private void Validate()
    {
        SaveError = null;
        PreviewText = null;
        _snapshot = null;
        CanSave = false;
        if (Date is not { } picked)
        {
            DateError = Strings.CardEditor_Required;
            return;
        }

        var date = DateOnly.FromDateTime(picked);
        if (date != _builtFor)
        {
            var current = Debts.Concat(Receivables).Select(f => f.Parse() ?? f.Line).ToArray();
            _builtFor = date;
            BuildAccounts();
            BuildLines(SnapshotDebts.Merge(current, Compute(date)));
        }

        DateError = date > _screen.Today ? Strings.Asset_InFuture
            : _others.Any(s => s.Date == date) ? Strings.Snapshot_DateTaken
            : null;
        var fields = Groups.SelectMany(g => g.Fields).ToArray();
        var parsed = fields.Select(f => f.Parse()).ToArray();
        var accounts = new List<SnapshotAccountLine?>();
        for (var i = 0; i < fields.Length; i++)
        {
            fields[i].WarningText = parsed[i] is { } line && SnapshotRules.Warnings(date, [line], _byId) is [var warning]
                ? DisplayText.Format(Strings.SnapshotEditor_Warning, AssetText.Quantity(fields[i].State.Asset, warning.Held),
                    AssetText.Quantity(fields[i].State.Asset, warning.Counted))
                : null;
            if (!fields[i].IsSkipped)
            {
                accounts.Add(parsed[i]);
            }
        }

        var lineFields = Debts.Concat(Receivables).ToArray();
        var lines = lineFields.Select(f => f.Parse()).ToArray();
        BuildRates(fields.Where(f => !f.IsSkipped), lineFields);
        if (DateError is null && _requestedFor != date && Rates.Any(NeedsFetch))
        {
            FetchRates(date);
        }

        var shown = Rates.Select(r => (r.Unit, Rate: r.Parse())).ToArray();
        if (DateError is not null || accounts.Any(a => a is null) || lines.Any(l => l is null) || shown.Any(r => r.Rate is null))
        {
            return;
        }

        var snapshot = new Snapshot(_id, date, RateTable.FromShown(_rateBase, shown.ToDictionary(r => r.Unit, r => r.Rate!.Value),
                Rates.Where(r => r.IsByHand).Select(r => r.Unit)),
            accounts.Select(a => a!).ToArray(), lines.Select(l => l!).ToArray());
        if (SnapshotChecks.Problem(snapshot, _screen.Today, _others.Select(s => s.Date), _byId) is { } problem)
        {
            SaveError = SnapshotText.Problem(problem);
            return;
        }

        var assets = _byId.ToDictionary(p => p.Key, p => p.Value.Asset);
        PreviewText = DisplayText.Format(Strings.SnapshotEditor_Preview,
            SnapshotText.Totals(_units.Select(u => SnapshotValuation.In(snapshot, u, assets)), t => t.NetWorth, _weight));
        _snapshot = snapshot;
        CanSave = true;
    }
}
