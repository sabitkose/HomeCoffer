using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.App.Setup;
using HomeCoffer.Data;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Family;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Scheduling;
using HomeCoffer.Domain.Snapshots;
using HomeCoffer.Sync;
using HomeCoffer.Sync.Crypto;
using HomeCoffer.Sync.Folder;

namespace HomeCoffer.App.ViewModels;

public enum SetupStep
{
    Basics,
    Period,
    Items,
    Assets,
    Debts,
    Members,
    SyncFolder,
    RecoveryKey,

    // The "join an existing family" path.
    JoinKey,
    JoinMember,
}

/// <summary>A choice in a list: a language code, a day or a month, with its text.</summary>
public sealed record SetupChoice<T>(T Value, string Text)
{
    public override string ToString() => Text;
}

/// <summary>A ready-made item row: tick it, rename it, give an amount and, when not paid monthly, the first month.</summary>
public sealed partial class SetupItemRowViewModel : ObservableObject
{
    internal SetupItemRowViewModel(ItemTemplate template, IReadOnlyList<SetupChoice<int>> months, int currentMonth)
    {
        Template = template;
        Name = template.Name.Text;
        KindText = template.Kind == Domain.Tracking.ItemKind.Income ? Strings.Setup_Income : Strings.Setup_Expense;
        GroupText = template.Group?.Text;
        FrequencyText = DisplayText.Frequency(template.Frequency);
        DetailsText = string.Join(" · ", new[] { KindText, GroupText, FrequencyText }.OfType<string>());
        HasMonth = template.Frequency != Frequency.Monthly;
        Months = months;
        Month = months.FirstOrDefault(m => m.Value == (template.UsualMonth ?? currentMonth));
    }

    internal ItemTemplate Template { get; }

    [ObservableProperty]
    public partial bool IsChecked { get; set; } = true;

    [ObservableProperty]
    public partial string Name { get; set; }

    [ObservableProperty]
    public partial string AmountText { get; set; } = "";

    [ObservableProperty]
    public partial string? Error { get; private set; }

    public string KindText { get; }

    public string? GroupText { get; }

    public string FrequencyText { get; }

    /// <summary>"Expense · Bills · Monthly".</summary>
    public string DetailsText { get; }

    public bool HasMonth { get; }

    public IReadOnlyList<SetupChoice<int>> Months { get; }

    [ObservableProperty]
    public partial SetupChoice<int>? Month { get; set; }

    /// <summary>The row as an item; null when unticked or invalid (then <see cref="Error"/> says why).</summary>
    internal SetupItem? Parse()
    {
        Error = null;
        if (!IsChecked)
        {
            return null;
        }

        var amount = InputNumber.ParseDecimal(AmountText, out var bad);
        Error = string.IsNullOrWhiteSpace(Name) ? Strings.Setup_NameRequired
            : bad ? InputNumber.ErrorFor(AmountText, Strings.CardEditor_NotANumber)
            : amount < 0 ? Strings.Setup_NotNegative
            : null;
        return Error is null
            ? new SetupItem(Name, Template.Kind, Template.Frequency, amount, Template.Group?.Text, HasMonth ? Month?.Value : null)
            : null;
    }
}

/// <summary>A suggested or added asset row: tick it, rename it and give today's balance, quantity or worth.</summary>
public sealed partial class SetupAssetRowViewModel : ObservableObject
{
    internal SetupAssetRowViewModel(string name, AssetKind kind, Currency? held, Currency main, bool isChecked, Action changed,
        Action<SetupAssetRowViewModel>? remove = null)
    {
        Name = name;
        Kind = kind;
        HeldCurrency = held;
        KindText = AssetText.Kind(kind);
        UnitText = kind switch
        {
            AssetKind.Metal => SnapshotText.Unit(ValuationUnit.GoldGram),
            AssetKind.Currency or AssetKind.Cash or AssetKind.BankAccount => (held ?? main).Code,
            _ => main.Code,
        };
        IsChecked = isChecked;
        _changed = changed;
        CanRemove = remove is not null;
        RemoveCommand = new RelayCommand(() => remove?.Invoke(this));
    }

    private readonly Action _changed;

    public AssetKind Kind { get; }

    public Currency? HeldCurrency { get; }

    public string KindText { get; }

    public string UnitText { get; }

    public bool CanRemove { get; }

    public IRelayCommand RemoveCommand { get; }

    [ObservableProperty]
    public partial bool IsChecked { get; set; }

    [ObservableProperty]
    public partial string Name { get; set; }

    [ObservableProperty]
    public partial string AmountText { get; set; } = "";

    [ObservableProperty]
    public partial string? Error { get; private set; }

    partial void OnIsCheckedChanged(bool value) => _changed?.Invoke();

    /// <summary>The row as an asset; null when unticked or invalid (then <see cref="Error"/> says why).</summary>
    internal SetupAsset? Parse()
    {
        Error = null;
        if (!IsChecked)
        {
            return null;
        }

        var amount = InputNumber.ParseDecimal(AmountText, out var bad);
        Error = string.IsNullOrWhiteSpace(Name) ? Strings.Setup_NameRequired
            : bad ? InputNumber.ErrorFor(AmountText, Strings.CardEditor_NotANumber)
            : amount is not { } value ? Strings.Setup_AmountRequired
            : Kind.HasQuantity() && value <= 0 ? Strings.CardEditor_Positive
            : value < 0 && Kind != AssetKind.BankAccount ? Strings.Setup_NotNegative
            : null;
        return Error is null ? new SetupAsset(Name, Kind, HeldCurrency, amount!.Value) : null;
    }
}

/// <summary>A valuation unit to tick; the main currency is always counted.</summary>
public sealed partial class SetupUnitViewModel : ObservableObject
{
    private readonly Action _changed;

    internal SetupUnitViewModel(ValuationUnit unit, bool isMain, bool isChecked, Action changed)
    {
        Unit = unit;
        Text = SnapshotText.Unit(unit);
        IsEnabled = !isMain;
        IsChecked = isChecked;
        _changed = changed;
    }

    public ValuationUnit Unit { get; }

    public string Text { get; }

    public bool IsEnabled { get; }

    [ObservableProperty]
    public partial bool IsChecked { get; set; }

    partial void OnIsCheckedChanged(bool value) => _changed?.Invoke();
}

/// <summary>
/// The first-run setup (path A, steps 1–5): language, country and main currency; period settings; ready-made items;
/// assets with the first snapshot; debts. It works on a staging store that nothing else sees; <see cref="Finish"/>
/// writes the items, assets and snapshot into it and hands it back.
/// </summary>
public sealed partial class SetupWizardViewModel : ObservableObject
{
    private static readonly AssetKind[] AddableKinds =
        [AssetKind.Cash, AssetKind.BankAccount, AssetKind.Currency, AssetKind.Metal, AssetKind.Home, AssetKind.Car, AssetKind.Other];

    private readonly BudgetStore _staging;
    private readonly SetupSyncHost _sync;
    private readonly TimeProvider _time;
    private readonly IRateSource _rateSource;
    private readonly Action<string> _languageChanged;
    private readonly Action _finished;
    private IReadOnlyList<CurrencyOption> _currencies = CurrencyCatalog.Options([]);
    private bool _debtsInOldLanguage;
    private string? _itemsBuiltFor;
    private string? _assetsBuiltFor;
    private IReadOnlyDictionary<ValuationUnit, RateQuote>? _fetched;
    private bool _fetchStarted;

    /// <param name="staging">An in-memory store that becomes the real one when the wizard finishes.</param>
    /// <param name="time">The clock.</param>
    /// <param name="rateSource">Today's rates for the first snapshot; null fetches nothing.</param>
    /// <param name="language">The UI language in use.</param>
    /// <param name="languageChanged">Applies and saves a picked UI language; the view is then rebuilt.</param>
    /// <param name="sync">The staging database and the folder picker the sync steps and the join path need.</param>
    /// <param name="finished">Called after <see cref="Finish"/> wrote everything into the staging store; <see cref="Outcome"/> is then set.</param>
    public SetupWizardViewModel(BudgetStore staging, TimeProvider time, IRateSource? rateSource, string language,
        Action<string> languageChanged, Action finished, SetupSyncHost sync)
    {
        _sync = sync ?? throw new ArgumentNullException(nameof(sync));
        Members = CreateMembers();
        _staging = staging ?? throw new ArgumentNullException(nameof(staging));
        _time = time ?? throw new ArgumentNullException(nameof(time));
        _rateSource = rateSource ?? NoRateSource.Instance;
        _languageChanged = languageChanged ?? throw new ArgumentNullException(nameof(languageChanged));
        _finished = finished ?? throw new ArgumentNullException(nameof(finished));
        Languages = [new("en", "English"), new("tr", "Türkçe")];
        Language = Languages.FirstOrDefault(l => l.Value == language) ?? Languages[0];
        CurrencyChoices = _currencies.Select(c => c.Display).ToArray();
        MonthStartDays = Enumerable.Range(1, 31).Select(d => new SetupChoice<int>(d, d.ToString(CultureInfo.CurrentCulture))).ToArray();
        MonthStartDay = MonthStartDays[0];
        Localize();
        var country = CountryCatalog.DefaultCode(CultureInfo.CurrentCulture);
        Country = Countries.FirstOrDefault(c => c.Code == country) ?? Countries.FirstOrDefault(c => c.Code == "US");
        YearStartMonth = Months[0];
    }

    public DateOnly Today => DateOnly.FromDateTime(_time.GetLocalNow().DateTime);

    // ---- Steps ----

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBasics), nameof(IsPeriod), nameof(IsItems), nameof(IsAssets), nameof(IsDebts),
        nameof(IsMembers), nameof(IsSyncFolder), nameof(IsRecoveryKey), nameof(IsJoinKey), nameof(IsJoinMember),
        nameof(CanGoBack), nameof(IsLast), nameof(StepText), nameof(StepTitle), nameof(CanSkip), nameof(CanJoin))]
    public partial SetupStep Step { get; private set; }

    public bool IsBasics => Step == SetupStep.Basics;

    public bool IsPeriod => Step == SetupStep.Period;

    public bool IsItems => Step == SetupStep.Items;

    public bool IsAssets => Step == SetupStep.Assets;

    public bool IsDebts => Step == SetupStep.Debts;

    public bool IsMembers => Step == SetupStep.Members;

    public bool IsSyncFolder => Step == SetupStep.SyncFolder;

    public bool IsRecoveryKey => Step == SetupStep.RecoveryKey;

    public bool IsJoinKey => Step == SetupStep.JoinKey;

    public bool IsJoinMember => Step == SetupStep.JoinMember;

    /// <summary>The joined data is already in the staging store, so the last join step cannot be undone.</summary>
    public bool CanGoBack => Step is not (SetupStep.Basics or SetupStep.JoinMember);

    public bool IsLast => Step is SetupStep.RecoveryKey or SetupStep.JoinMember
        || (Step == SetupStep.SyncFolder && Folder is null);

    public bool CanSkip => Step is not (SetupStep.Debts or SetupStep.RecoveryKey or SetupStep.JoinKey);

    /// <summary>"Step 2 of 8".</summary>
    public string StepText => Joining
        ? DisplayText.Format(Strings.Setup_StepOf, Step switch { SetupStep.Basics => 1, SetupStep.JoinKey => 2, _ => 3 }, 3)
        : DisplayText.Format(Strings.Setup_StepOf, (int)Step + 1, 8);

    public string StepTitle => Step switch
    {
        SetupStep.Basics => Strings.Setup_BasicsTitle,
        SetupStep.Period => Strings.Setup_PeriodTitle,
        SetupStep.Items => Strings.Setup_ItemsTitle,
        SetupStep.Assets => Strings.Setup_AssetsTitle,
        SetupStep.Debts => Strings.Setup_DebtsTitle,
        SetupStep.Members => Strings.Setup_MembersTitle,
        SetupStep.SyncFolder => Strings.Setup_SyncTitle,
        SetupStep.RecoveryKey => Strings.Setup_KeyTitle,
        SetupStep.JoinKey => Restoring ? Strings.Backup_Restore : Strings.Setup_JoinTitle,
        _ => Strings.Setup_JoinMemberTitle,
    };

    private static SetupStep NextOf(SetupStep step, bool joining) => step switch
    {
        SetupStep.Basics when joining => SetupStep.JoinKey,
        SetupStep.JoinKey => SetupStep.JoinMember,
        _ => step + 1,
    };

    private static SetupStep PreviousOf(SetupStep step) => step == SetupStep.JoinKey ? SetupStep.Basics : step - 1;

    [ObservableProperty]
    public partial string? Error { get; private set; }

    [RelayCommand]
    private void Back()
    {
        if (CanGoBack && !IsDialogOpen)
        {
            Error = null;
            if (Step == SetupStep.JoinKey)
            {
                Joining = false;
                Restoring = false;
            }

            Go(PreviousOf(Step));
        }
    }

    [RelayCommand]
    private void Next()
    {
        if (IsDialogOpen || IsLast || !Validate())
        {
            return;
        }

        Go(NextOf(Step, Joining));
    }

    /// <summary>Leaves the step out: steps 1–2 go back to their defaults, items and assets are unticked.</summary>
    [RelayCommand]
    private void Skip()
    {
        if (IsDialogOpen || !CanSkip)
        {
            return;
        }

        switch (Step)
        {
            case SetupStep.Basics:
                var country = CountryCatalog.DefaultCode(CultureInfo.CurrentCulture);
                Country = Countries.FirstOrDefault(c => c.Code == country) ?? Countries.FirstOrDefault(c => c.Code == "US");
                OnCountryChanged(Country); // also undoes a typed currency when the country stays the same
                break;
            case SetupStep.Period:
                MonthStartDay = MonthStartDays[0];
                YearStartMonth = Months[0];
                break;
            case SetupStep.Items:
                foreach (var row in Items)
                {
                    row.IsChecked = false;
                }

                break;
            case SetupStep.Assets:
                foreach (var row in Assets)
                {
                    row.IsChecked = false;
                }

                break;
            case SetupStep.Members:
                Members.Clear();
                ThisDevice = null;
                break;
            case SetupStep.SyncFolder:
                Folder = null;
                break;
            case SetupStep.JoinMember:
                JoinMember = null;
                break;
        }

        if (IsLast)
        {
            Finish();
        }
        else
        {
            Next();
        }
    }

    private void Go(SetupStep step)
    {
        Error = null;
        if (step == SetupStep.Items)
        {
            BuildItems();
        }

        if (step == SetupStep.Assets)
        {
            BuildAssets();
            StartFetch();
            UpdateRates();
        }

        if (step == SetupStep.RecoveryKey && _pendingKey is null)
        {
            _pendingKey = FamilyKey.Generate();
            RecoveryKey = _pendingKey.ToRecoveryKey();
            ConfirmText = string.Empty;
        }

        if (step == SetupStep.Debts)
        {
            SetupWriter.SaveSettings(_staging, Country!.Code, MainCurrency!.Value, Period, CheckedUnits());
            if (Debts is null || _debtsInOldLanguage)
            {
                _debtsInOldLanguage = false;
                Debts = new DebtsViewModel(_staging, _time);
                Debts.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName == nameof(DebtsViewModel.IsDialogOpen))
                    {
                        OnPropertyChanged(nameof(IsDialogOpen));
                    }
                };
            }
            else
            {
                Debts.Refresh(); // the main currency or period settings may have changed
            }
        }

        Step = step;
    }

    private bool Validate() => Step switch
    {
        SetupStep.Basics => ValidateBasics(),
        SetupStep.Items => ValidateItems(),
        SetupStep.Assets => ValidateAssets(),
        SetupStep.Debts => ValidateRates(),
        SetupStep.Members => ValidateMembers(),
        SetupStep.JoinKey => Restoring ? TryRestore() : TryJoin(),
        _ => true,
    };

    private bool Fail(string error)
    {
        Error = error;
        return false;
    }

    // ---- Step 1: language, country, main currency ----

    public IReadOnlyList<SetupChoice<string>> Languages { get; }

    [ObservableProperty]
    public partial SetupChoice<string> Language { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<CountryOption> Countries { get; private set; } = [];

    [ObservableProperty]
    public partial CountryOption? Country { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<string> CurrencyChoices { get; private set; }

    [ObservableProperty]
    public partial string CurrencyText { get; set; } = "";

    [ObservableProperty]
    public partial string? CurrencyError { get; private set; }

    [ObservableProperty]
    public partial string? CountryError { get; private set; }

    /// <summary>The picked main currency; null while the text names none.</summary>
    public Currency? MainCurrency => CurrencyCatalog.Find(_currencies, CurrencyText)?.Currency;

    /// <summary>True when the country has its own ready-made lists.</summary>
    public bool HasCountryTemplates => Country is { } country && SetupTemplates.Countries.Contains(country.Code);

    partial void OnLanguageChanged(SetupChoice<string> value)
    {
        if (value is null || value.Value == CultureInfo.CurrentUICulture.TwoLetterISOLanguageName)
        {
            return;
        }

        _languageChanged(value.Value);
        _debtsInOldLanguage = Debts is not null; // its texts were made in the old language
        Localize();
        OnPropertyChanged(nameof(StepText));
        OnPropertyChanged(nameof(StepTitle));
    }

    partial void OnCountryChanged(CountryOption? value)
    {
        CountryError = null;
        OnPropertyChanged(nameof(HasCountryTemplates));
        if (value?.Currency is { } currency)
        {
            CurrencyText = _currencies.FirstOrDefault(c => c.Currency == currency)?.Display ?? currency.Code;
        }
    }

    partial void OnCurrencyTextChanged(string value)
    {
        CurrencyError = null;
        OnPropertyChanged(nameof(MainCurrency));
    }

    private bool ValidateBasics()
    {
        CountryError = Country is null ? Strings.CardEditor_Required : null;
        CurrencyError = string.IsNullOrWhiteSpace(CurrencyText) ? Strings.CardEditor_Required
            : MainCurrency is null ? Strings.Editor_CurrencyUnknown
            : null;
        return CountryError is null && CurrencyError is null;
    }

    /// <summary>Texts that follow the UI language: country names and month names.</summary>
    private void Localize()
    {
        var code = Country?.Code;
        var main = MainCurrency;
        var typed = CurrencyText;
        _currencies = CurrencyCatalog.Options([]);
        CurrencyChoices = _currencies.Select(c => c.Display).ToArray();
        Countries = CountryCatalog.All();
        if (code is not null)
        {
            Country = Countries.FirstOrDefault(c => c.Code == code);
        }

        CurrencyText = _currencies.FirstOrDefault(c => c.Currency == main)?.Display ?? typed;

        var month = YearStartMonth?.Value ?? 1;
        Months = Enumerable.Range(1, 12)
            .Select(m => new SetupChoice<int>(m, CultureInfo.CurrentUICulture.DateTimeFormat.GetMonthName(m)))
            .ToArray();
        YearStartMonth = Months[month - 1];
    }

    // ---- Step 2: period settings ----

    public IReadOnlyList<SetupChoice<int>> MonthStartDays { get; }

    [ObservableProperty]
    public partial SetupChoice<int> MonthStartDay { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<SetupChoice<int>> Months { get; private set; } = [];

    [ObservableProperty]
    public partial SetupChoice<int>? YearStartMonth { get; set; }

    private PeriodSettings Period => new(MonthStartDay?.Value ?? 1, YearStartMonth?.Value ?? 1);

    // ---- Step 3: ready-made items ----

    public ObservableCollection<SetupItemRowViewModel> Items { get; } = [];

    /// <summary>Lists the country's items again when the country or the language changed since the last time.</summary>
    private void BuildItems()
    {
        var key = $"{Country!.Code}/{CultureInfo.CurrentUICulture.TwoLetterISOLanguageName}";
        if (_itemsBuiltFor == key)
        {
            return;
        }

        _itemsBuiltFor = key;
        StartYear ??= new PeriodCalendar(Period).YearOf(Today).StartYear;
        var current = new PeriodCalendar(Period).MonthOf(Today).Month;
        Items.Clear();
        foreach (var template in SetupTemplates.Items(Country.Code))
        {
            Items.Add(new SetupItemRowViewModel(template, Months, current));
        }
    }

    /// <summary>The first tracking year to create (the current year is suggested); created when at least one item is ticked.</summary>
    [ObservableProperty]
    public partial decimal? StartYear { get; set; }

    private bool ValidateItems()
    {
        foreach (var row in Items)
        {
            row.Parse();
        }

        return Items.All(r => r.Error is null) || Fail(Strings.Setup_FixRows);
    }

    // ---- Step 4: assets, valuation units, rates ----

    public ObservableCollection<SetupAssetRowViewModel> Assets { get; } = [];

    public ObservableCollection<SetupUnitViewModel> Units { get; } = [];

    public ObservableCollection<SnapshotRateFieldViewModel> Rates { get; } = [];

    /// <summary>"1 USD = x TRY" fields show once a row is ticked (the rows make a snapshot).</summary>
    [ObservableProperty]
    public partial bool HasRates { get; private set; }

    [ObservableProperty]
    public partial bool IsFetchingRates { get; private set; }

    /// <summary>The fetch started last; tests await it.</summary>
    internal Task RatesFetched { get; private set; } = Task.CompletedTask;

    public IReadOnlyList<SetupChoice<AssetKind>> AddKinds { get; private set; } = [];

    [ObservableProperty]
    public partial SetupChoice<AssetKind>? AddKind { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AddNeedsCurrency))]
    public partial string AddCurrencyText { get; set; } = "";

    [ObservableProperty]
    public partial string? AddError { get; private set; }

    public bool AddNeedsCurrency => AddKind?.Value == AssetKind.Currency;

    partial void OnAddKindChanged(SetupChoice<AssetKind>? value)
    {
        AddError = null;
        OnPropertyChanged(nameof(AddNeedsCurrency));
    }

    [RelayCommand]
    private void AddAsset()
    {
        AddError = null;
        if (AddKind is not { } kind)
        {
            AddError = Strings.CardEditor_Required;
            return;
        }

        var main = MainCurrency!.Value;
        Currency? held = null;
        if (kind.Value == AssetKind.Currency)
        {
            held = CurrencyCatalog.Find(_currencies, AddCurrencyText)?.Currency;
            if (held is null || held == main)
            {
                AddError = held is null ? Strings.Editor_CurrencyUnknown : Strings.Setup_NotMainCurrency;
                return;
            }
        }

        var name = held is { } h ? h.Code : kind.Text;
        Assets.Add(new SetupAssetRowViewModel(name, kind.Value, held, main, true, UpdateRates, row => Assets.Remove(row)));
        AddCurrencyText = "";
        UpdateRates();
    }

    /// <summary>Lists the suggested assets and units again when the main currency or the language changed.</summary>
    private void BuildAssets()
    {
        var main = MainCurrency!.Value;
        var key = $"{main.Code}/{CultureInfo.CurrentUICulture.TwoLetterISOLanguageName}";
        if (_assetsBuiltFor == key)
        {
            return;
        }

        _assetsBuiltFor = key;
        AddKinds = AddableKinds.Select(k => new SetupChoice<AssetKind>(k, AssetText.Kind(k))).ToArray();
        OnPropertyChanged(nameof(AddKinds));
        AddKind = AddKinds[0];
        Assets.Clear();
        foreach (var template in SetupTemplates.Assets(main))
        {
            Assets.Add(new SetupAssetRowViewModel(template.Name.Text, template.Kind, template.HeldCurrency, main, false, UpdateRates));
        }

        var mainUnit = ValuationUnit.Of(main);
        ValuationUnit[] offered = [mainUnit, ValuationUnit.Usd, ValuationUnit.Of(Currency.Parse("EUR")), ValuationUnit.Of(Currency.Parse("GBP")), ValuationUnit.GoldGram];
        Units.Clear();
        foreach (var unit in offered.Distinct())
        {
            Units.Add(new SetupUnitViewModel(unit, unit == mainUnit, unit == mainUnit || unit == ValuationUnit.Usd || unit.IsGoldGram, UpdateRates));
        }
    }

    private ValuationUnit[] CheckedUnits() =>
        Units.Count == 0
            ? new[] { ValuationUnit.Of(MainCurrency!.Value), ValuationUnit.Usd, ValuationUnit.GoldGram }.Distinct().ToArray()
            : Units.Where(u => u.IsChecked).Select(u => u.Unit).ToArray();

    private SetupAsset[] CheckedAssetUnits() =>
        Assets.Where(a => a.IsChecked).Select(a => new SetupAsset(a.Name, a.Kind, a.HeldCurrency, 0)).ToArray();

    /// <summary>One rate field per unit the snapshot needs; fields already shown keep their text.</summary>
    private void UpdateRates()
    {
        if (MainCurrency is not { } main)
        {
            return;
        }

        var mainUnit = ValuationUnit.Of(main);
        var wanted = SetupWriter.RateUnits(_staging, main, CheckedUnits(), CheckedAssetUnits(), Today);
        HasRates = Assets.Any(a => a.IsChecked);
        if (wanted.SequenceEqual(Rates.Select(r => r.Unit)) && Rates.All(r => r.MainText == SnapshotText.Unit(mainUnit)))
        {
            return;
        }

        var shown = Rates.Where(r => r.MainText == SnapshotText.Unit(mainUnit)).ToDictionary(r => r.Unit);
        Rates.Clear();
        foreach (var unit in wanted)
        {
            if (!shown.TryGetValue(unit, out var field))
            {
                field = new SnapshotRateFieldViewModel(unit, mainUnit, WeightUnits.DefaultFor(main), null, false, () => { });
                if (_fetched is not null)
                {
                    ApplyFetched(field, _fetched, main);
                }
            }

            Rates.Add(field);
        }
    }

    private void StartFetch()
    {
        if (_fetchStarted)
        {
            return;
        }

        _fetchStarted = true;
        IsFetchingRates = true;
        RatesFetched = Run();

        async Task Run()
        {
            var quotes = await _rateSource.FetchAsync(Today, CancellationToken.None).ConfigureAwait(true);
            _fetched = quotes;
            IsFetchingRates = false;
            if (MainCurrency is { } main)
            {
                foreach (var field in Rates)
                {
                    ApplyFetched(field, quotes, main);
                }
            }
        }
    }

    private void ApplyFetched(SnapshotRateFieldViewModel field, IReadOnlyDictionary<ValuationUnit, RateQuote> quotes, Currency main)
    {
        if (field.IsTyped)
        {
            return;
        }

        if (RateQuotes.Shown(quotes, field.Unit, ValuationUnit.Of(main)) is { } found)
        {
            field.Fill(found.Rate,
                found.Date == Today ? null : DisplayText.Format(Strings.SnapshotEditor_RateFrom, DisplayText.LongDate(found.Date)));
        }
        else
        {
            field.Fill(null, Strings.SnapshotEditor_RateNotFound);
        }
    }

    private bool ValidateAssets()
    {
        var rows = Assets.Select(r => r.Parse()).ToArray();
        if (Assets.Any(r => r.Error is not null))
        {
            return Fail(Strings.Setup_FixRows);
        }

        UpdateRates();
        if (rows.Any(r => r is not null) && Rates.Select(r => r.Parse()).ToArray().Any(r => r is null))
        {
            return Fail(Strings.Setup_FixRates);
        }

        return true;
    }

    // ---- Step 5: debts ----

    /// <summary>The Debts screen on the staging store; made when step 5 first opens.</summary>
    [ObservableProperty]
    public partial DebtsViewModel? Debts { get; private set; }

    public bool IsDialogOpen => Debts?.IsDialogOpen == true;

    /// <summary>The debts brought in a currency with no rate yet: the rate fields show on step 5 too.</summary>
    [ObservableProperty]
    public partial bool ShowsRatesOnDebts { get; private set; }

    /// <summary>Whether the first snapshot has every rate it needs; otherwise the rate fields show on step 5.</summary>
    private bool ValidateRates()
    {
        UpdateRates();
        if (Assets.Any(r => r.Parse() is not null) && Rates.Any(r => r.Parse() is null))
        {
            ShowsRatesOnDebts = true;
            return Fail(Strings.Setup_FixRates);
        }

        return true;
    }

    private void Undo(BudgetDatabase before)
    {
        _sync.Staging.ReplaceWith(before);
        _staging.Reload();
    }

    /// <summary>Writes the ticked items, the assets, the family and the first snapshot into the staging store, then hands it back.</summary>
    [RelayCommand]
    private void Finish()
    {
        if (IsDialogOpen || !IsLast)
        {
            return;
        }

        Error = null;
        if (Joining)
        {
            Outcome = Restoring
                ? new SetupOutcome(null, JoinMember?.Id, _joinKey)
                : new SetupOutcome(new SetupSync(_joinFolder!, _joinKey!), JoinMember?.Id);
            _finished();
            return;
        }

        if (Step == SetupStep.RecoveryKey && !ConfirmedKey())
        {
            return;
        }

        var main = MainCurrency!.Value;
        var items = Items.Select(r => r.Parse()).OfType<SetupItem>().ToArray();
        var assets = Assets.Select(r => r.Parse()).OfType<SetupAsset>().ToArray();
        if (!ValidateRates())
        {
            return;
        }

        var rates = Rates.Select(r => (r.Unit, Rate: r.Parse())).ToArray();
        using var before = _sync.Staging.Copy(); // a failed finish leaves nothing behind, so retrying writes once
        try
        {
            SetupWriter.SaveSettings(_staging, Country!.Code, main, Period, CheckedUnits());
            SetupWriter.AddAssetsAndSnapshot(_staging, assets, main, rates.Where(r => r.Rate is not null).ToDictionary(r => r.Unit, r => r.Rate!.Value), Today,
                Rates.Where(r => r.IsByHand).Select(r => r.Unit));
            SetupWriter.AddItems(_staging, items, main, Today);
            if (items.Length > 0 && StartYear is { } startYear)
            {
                _staging.AddYear((int)startYear);
            }

            if (Members.Count > 0)
            {
                _staging.SaveFamilyMembers(Members.Select(m => new FamilyMember(m.Id, m.Name.Trim())).ToArray());
            }
        }
        catch (Exception error) when (error is InvalidOperationException or ArgumentException)
        {
            Undo(before);
            Error = Strings.Editor_SaveFailed;
            return;
        }

        if (Folder is not null && _pendingKey is not null)
        {
            try
            {
                FolderSync.CreateFamily(new DirectorySyncFolder(Folder), _pendingKey, _time);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Undo(before);
                Error = DisplayText.Format(Strings.Sync_FolderUnreadable, error.Message);
                return;
            }

            Outcome = new SetupOutcome(new SetupSync(Folder, _pendingKey), ThisDevice?.Id);
        }
        else
        {
            Outcome = new SetupOutcome(null, ThisDevice?.Id);
        }

        _finished();
    }
}
