using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Import;
using HomeCoffer.App.Resources;
using HomeCoffer.Data;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Snapshots;

namespace HomeCoffer.App.ViewModels;

/// <summary>A file the person chose to import.</summary>
public sealed record PickedFile(string Name, byte[] Content);

/// <summary>A new account on the review page: kind, owner, liquid and what it was bought for.</summary>
public sealed partial class ImportAccountViewModel : ObservableObject
{
    private readonly SnapshotImportViewModel _dialog;
    private bool _filling;

    internal ImportAccountViewModel(SnapshotImportViewModel dialog, NewAccount account, IReadOnlyList<OwnerOption> owners)
    {
        _dialog = dialog;
        Account = account;
        KindOptions = account.AllowedKinds.Select(k => new AssetKindOption(k, AssetText.Kind(k))).ToArray();
        OwnerOptions = owners;
        _filling = true;
        SelectedKind = KindOptions.Single(o => o.Kind == account.Kind);
        SelectedOwner = owners.FirstOrDefault(o => o.Member == account.Owner) ?? owners[0];
        IsLiquid = account.IsLiquid;
        _filling = false;
    }

    internal NewAccount Account { get; }

    public string Name => Account.Name;

    public IReadOnlyList<AssetKindOption> KindOptions { get; }

    public IReadOnlyList<OwnerOption> OwnerOptions { get; }

    public bool HasOwners => OwnerOptions.Count > 1;

    [ObservableProperty]
    public partial AssetKindOption SelectedKind { get; set; }

    [ObservableProperty]
    public partial OwnerOption SelectedOwner { get; set; }

    [ObservableProperty]
    public partial bool IsLiquid { get; set; }

    /// <summary>It has a start position, so a purchase amount is asked.</summary>
    [ObservableProperty]
    public partial bool HasCost { get; private set; }

    [ObservableProperty]
    public partial string CostLabel { get; private set; } = "";

    [ObservableProperty]
    public partial string CostText { get; set; } = "";

    internal bool CostTyped { get; private set; }

    internal decimal? Cost => InputNumber.ParseDecimal(CostText, out var invalid) is { } value && !invalid && value >= 0 ? value : null;

    /// <summary>Shows the purchase field for the current kind and, unless typed over, the computed amount.</summary>
    internal void ShowCost(decimal? computed, Currency currency)
    {
        HasCost = Account.StartRow is not null;
        CostLabel = Account.StartRow is { } row
            ? DisplayText.Format(Strings.Import_Cost, currency.Code, DisplayText.LongDate(row.Date))
            : "";
        if (!CostTyped)
        {
            _filling = true;
            CostText = computed?.ToString("0.##", System.Globalization.CultureInfo.CurrentCulture) ?? "";
            _filling = false;
        }
    }

    partial void OnSelectedKindChanged(AssetKindOption value)
    {
        if (_filling || value is null)
        {
            return;
        }

        Account.Kind = value.Kind;
        CostTyped = false;
        _filling = true;
        IsLiquid = Account.IsLiquid;
        _filling = false;
        _dialog.Update();
    }

    partial void OnSelectedOwnerChanged(OwnerOption value)
    {
        if (!_filling && value is not null)
        {
            Account.Owner = value.Member;
        }
    }

    partial void OnIsLiquidChanged(bool value)
    {
        if (!_filling)
        {
            Account.Liquid = value;
        }
    }

    partial void OnCostTextChanged(string value)
    {
        if (!_filling)
        {
            CostTyped = true;
            _dialog.Update();
        }
    }
}

/// <summary>A rate neither the file nor the internet had: "1 unit = x main" on a date, typed by hand.</summary>
public sealed partial class ImportRateViewModel(SnapshotImportViewModel dialog, DateOnly date, ValuationUnit unit, string label) : ObservableObject
{
    public DateOnly Date => date;

    public ValuationUnit Unit => unit;

    public string Label => label;

    [ObservableProperty]
    public partial string Text { get; set; } = "";

    internal decimal? Rate => InputNumber.ParseDecimal(Text, out var invalid) is { } value && !invalid && value > 0 ? value : null;

    partial void OnTextChanged(string value) => dialog.Update();
}

/// <summary>Import of snapshots: choose the files, then review the new accounts and missing rates before anything is written.</summary>
public sealed partial class SnapshotImportViewModel : ObservableObject
{
    private readonly BudgetStore _store;
    private readonly AssetsViewModel _screen;
    private readonly IRateSource _rateSource;
    private bool _isClosed;
    private readonly Dictionary<DateOnly, IReadOnlyDictionary<ValuationUnit, RateQuote>> _fetched = [];
    private PickedFile? _balances;
    private PickedFile? _rates;
    private SnapshotImportPlan? _plan;
    private Currency _main;
    private List<Asset> _assets = [];
    private List<Snapshot> _snapshots = [];

    internal SnapshotImportViewModel(BudgetStore store, AssetsViewModel screen, IRateSource rateSource)
    {
        _store = store;
        _screen = screen;
        _rateSource = rateSource;
    }

    [ObservableProperty]
    public partial string BalancesName { get; private set; } = Strings.Import_NoFile;

    [ObservableProperty]
    public partial string RatesName { get; private set; } = Strings.Import_NoFile;

    public ObservableCollection<string> Errors { get; } = [];

    [ObservableProperty]
    public partial bool HasErrors { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsChoosing))]
    public partial bool IsReviewing { get; private set; }

    public bool IsChoosing => !IsReviewing;

    [ObservableProperty]
    public partial bool CanContinue { get; private set; }

    [ObservableProperty]
    public partial bool IsFetchingRates { get; private set; }

    public ObservableCollection<ImportAccountViewModel> Accounts { get; } = [];

    public ObservableCollection<ImportRateViewModel> MissingRates { get; } = [];

    [ObservableProperty]
    public partial bool HasAccounts { get; private set; }

    [ObservableProperty]
    public partial bool HasMissingRates { get; private set; }

    [ObservableProperty]
    public partial string SummaryText { get; private set; } = "";

    [ObservableProperty]
    public partial string? SkippedText { get; private set; }

    /// <summary>What still stands in the way of importing; null when nothing does.</summary>
    [ObservableProperty]
    public partial string? Problem { get; private set; }

    [ObservableProperty]
    public partial bool CanImport { get; private set; }

    /// <summary>The rate lookup of the last <see cref="ContinueCommand"/>.</summary>
    internal Task RatesFetched { get; private set; } = Task.CompletedTask;

    /// <summary>"Saved homecoffer-sample-balances.csv." or why saving failed.</summary>
    [ObservableProperty]
    public partial string? SampleMessage { get; private set; }

    [RelayCommand]
    private Task SaveBalancesSample() => SaveSample("homecoffer-sample-balances.csv", SnapshotSamples.Balances);

    [RelayCommand]
    private Task SaveRatesSample() => SaveSample("homecoffer-sample-rates-debts.csv", SnapshotSamples.RatesAndDebts);

    private async Task SaveSample(string name, Func<Currency, string> sample)
    {
        await _screen.ExportAsync(name, "csv", stream => Export.FileExport.WriteCsv(stream, sample(UnitSettings.Main(_store))));
        SampleMessage = _screen.ExportMessage;
    }

    [RelayCommand]
    private async Task ChooseBalances()
    {
        if (await Pick() is { } file)
        {
            SetBalances(file);
        }
    }

    [RelayCommand]
    private async Task ChooseRates()
    {
        if (await Pick() is { } file)
        {
            SetRates(file);
        }
    }

    internal void SetBalances(PickedFile file)
    {
        _balances = file;
        BalancesName = file.Name;
        CanContinue = true;
        ShowErrors([]);
    }

    internal void SetRates(PickedFile file)
    {
        _rates = file;
        RatesName = file.Name;
        ShowErrors([]);
    }

    private async Task<PickedFile?> Pick()
    {
        try
        {
            return _screen.PickFile is { } pick ? await pick() : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Errors.Clear();
            Errors.Add(e.Message);
            HasErrors = true;
            return null;
        }
    }

    [RelayCommand]
    private void Continue()
    {
        if (_balances is null)
        {
            return;
        }

        var errors = new List<ImportError>();
        var balances = SnapshotFiles.Balances(_balances.Content, errors);
        var (rates, debts) = _rates is null ? ([], []) : SnapshotFiles.RatesAndDebts(_rates.Content, errors);
        _main = UnitSettings.Main(_store);
        _snapshots = [.. _store.LoadSnapshots()];
        var states = _store.LoadAssetStates();
        _assets = [.. states.Select(s => s.Asset)];

        var plan = errors.Count > 0 ? null : SnapshotImportPlan.Build(balances, rates, debts, _snapshots, states,
            _store.LoadFamilyMembers(), _main, _screen.Today, errors);
        ShowErrors(errors);
        if (errors.Count > 0 || plan is null)
        {
            return;
        }

        _plan = plan;
        OwnerOption[] owners = [new OwnerOption(null, Strings.Owner_Shared), .. _store.LoadFamilyMembers().Select(m => new OwnerOption(m.Id, m.Name))];
        Accounts.Clear();
        foreach (var account in plan.NewAccounts)
        {
            Accounts.Add(new ImportAccountViewModel(this, account, owners));
        }

        HasAccounts = Accounts.Count > 0;
        SummaryText = DisplayText.Format(Strings.Import_Summary, plan.Dates.Count, plan.NewAccounts.Count);
        SkippedText = plan.Skipped.Count == 0 ? null
            : DisplayText.Format(Strings.Import_Skipped, string.Join(", ", plan.Skipped.Select(DisplayText.LongDate)));
        IsReviewing = true;
        RatesFetched = FetchRates(plan);
    }

    private async Task FetchRates(SnapshotImportPlan plan)
    {
        IsFetchingRates = true;
        CanImport = false;
        foreach (var date in plan.Dates)
        {
            var inFile = plan.Rates.Where(r => r.Date == date).Select(r => r.Unit).ToHashSet();
            if (!_fetched.ContainsKey(date) && WantedUnits(date).Any(u => u != ValuationUnit.Usd && !inFile.Contains(u)))
            {
                _fetched[date] = await _rateSource.FetchAsync(date, CancellationToken.None).ConfigureAwait(true);
            }

            // The dialog was closed or taken back to the files while waiting.
            if (_isClosed || _plan != plan)
            {
                return;
            }
        }

        IsFetchingRates = false;
        MissingRates.Clear();
        var weight = UnitSettings.Weight(_store, _main);
        var main = ValuationUnit.Of(_main);
        foreach (var date in plan.Dates)
        {
            var known = KnownRates(date);
            foreach (var unit in RequiredUnits(date).Where(u => u != ValuationUnit.Usd && !known.ContainsKey(u)))
            {
                // The main currency's own rate is asked as "1 USD = x main".
                var asked = unit == main ? ValuationUnit.Usd : unit;
                if (MissingRates.All(r => r.Date != date || r.Unit != asked))
                {
                    MissingRates.Add(new ImportRateViewModel(this, date, asked,
                        DisplayText.Format(Strings.Import_Rate, DisplayText.LongDate(date), SnapshotText.Unit(asked, weight), main.Code)));
                }
            }
        }

        HasMissingRates = MissingRates.Count > 0;
        Update();
    }

    /// <summary>The units a snapshot of the date cannot be saved or totalled without: its figures, the main currency and USD.</summary>
    private IEnumerable<ValuationUnit> RequiredUnits(DateOnly date) =>
        _plan!.Figures.Where(f => f.Row.Date == date).Select(f => f.Row.Unit)
            .Concat(_plan.Debts.Where(d => d.Date == date).Select(d => ValuationUnit.Of(d.Amount.Currency)))
            .Append(ValuationUnit.Of(_main)).Append(ValuationUnit.Usd).Distinct();

    private IEnumerable<ValuationUnit> WantedUnits(DateOnly date) => RequiredUnits(date).Concat(UnitSettings.Units(_store, _main)).Distinct();

    /// <summary>USD per unit from the file, else from the internet.</summary>
    private Dictionary<ValuationUnit, decimal> KnownRates(DateOnly date)
    {
        var rates = new Dictionary<ValuationUnit, decimal>();
        if (_fetched.TryGetValue(date, out var quotes))
        {
            foreach (var unit in WantedUnits(date))
            {
                if (quotes.TryGetValue(unit, out var quote))
                {
                    rates[unit] = quote.UsdPerUnit;
                }
            }
        }

        foreach (var row in _plan!.Rates.Where(r => r.Date == date))
        {
            rates[row.Unit] = row.UsdPerUnit;
        }

        rates[ValuationUnit.Usd] = 1m;
        return rates;
    }

    private RateTable Rates(DateOnly date)
    {
        var rates = KnownRates(date);
        var main = ValuationUnit.Of(_main);
        var typed = MissingRates.Where(r => r.Date == date && r.Rate is not null).ToArray();
        var byHand = _plan!.Rates.Where(r => r.Date == date && r.ByHand).Select(r => r.Unit).ToList();
        if (typed.FirstOrDefault(r => r.Unit == ValuationUnit.Usd) is { } usd && !rates.ContainsKey(main))
        {
            rates[main] = 1m / usd.Rate!.Value;
            byHand.Add(main);
        }

        if (rates.TryGetValue(main, out var mainRate))
        {
            foreach (var field in typed.Where(r => r.Unit != ValuationUnit.Usd))
            {
                rates[field.Unit] = field.Rate!.Value * mainRate;
                byHand.Add(field.Unit);
            }
        }

        return new RateTable(rates, byHand);
    }

    /// <summary>Recomputes the purchase amounts and whether the import can run.</summary>
    internal void Update()
    {
        if (_plan is null || IsFetchingRates)
        {
            return;
        }

        foreach (var field in Accounts)
        {
            var account = field.Account;
            var currency = _main;
            decimal? computed = null;
            if (account.StartRow is { } row)
            {
                if (account.Kind.IsValued())
                {
                    currency = row.Unit.AsCurrency;
                    computed = Math.Max(row.Amount, 0);
                }
                else
                {
                    var table = Rates(row.Date);
                    var main = ValuationUnit.Of(_main);
                    computed = table.Has(row.Unit) && table.Has(main) ? Math.Round(table.Convert(row.Amount, row.Unit, main), 2) : null;
                }
            }

            field.ShowCost(computed, currency);
        }

        Problem = Build().Problem;
        CanImport = Problem is null && _plan.Dates.Count > 0;
    }

    /// <summary>The accounts and snapshots as they would be written, checked against the store's rules.</summary>
    private (List<Asset> Assets, List<Snapshot> Snapshots, string? Problem) Build()
    {
        var plan = _plan!;
        var assets = new List<Asset>();
        var snapshots = new List<Snapshot>();
        (List<Asset>, List<Snapshot>, string?) Stop(string problem) => (assets, snapshots, problem);

        foreach (var field in Accounts)
        {
            var account = field.Account;
            if (account.Kind != AssetKind.BankAccount && account.Rows.Any(r => r.Amount < 0))
            {
                return Stop(DisplayText.Format(Strings.Import_NegativeKind, account.Name));
            }

            if (!account.Kind.IsBalance() && account.StartRow is null)
            {
                return Stop(DisplayText.Format(Strings.Import_NothingHeld, account.Name));
            }

            if (field.HasCost && field.Cost is null)
            {
                return Stop(DisplayText.Format(Strings.Import_CostMissing, account.Name));
            }

            assets.Add(SnapshotImportPlan.ToAsset(account, field.Cost ?? 0, _main));
        }

        var all = _assets.Concat(assets).ToDictionary(a => a.Id);
        var states = _store.LoadAssetStates().Concat(assets.Select(a => AssetState.Of(a, [], []))).ToDictionary(s => s.Asset.Id);
        var sources = KnownDebts();
        foreach (var date in plan.Dates)
        {
            var figures = new List<SnapshotAccountLine>();
            foreach (var figure in plan.Figures.Where(f => f.Row.Date == date).OrderBy(f => f.Row.Line))
            {
                var asset = all[figure.Account];
                // A zero from before a new account was first held: nothing to count.
                if (figure.Row.Amount == 0 && !SnapshotRules.IsEligible(states[asset.Id], date))
                {
                    continue;
                }

                var amount = asset.Metal is { } metal ? figure.Row.Amount / metal.PureGrams : figure.Row.Amount;
                figures.Add(new SnapshotAccountLine(asset.Id, amount, asset.Kind.IsValued() ? figure.Row.Unit.AsCurrency : null));
            }

            var lines = plan.Debts.Where(d => d.Date == date).Select(d => Line(d, sources)).ToArray();
            if (figures.Count == 0 && lines.Length == 0)
            {
                continue;
            }

            var snapshot = new Snapshot(SnapshotId.New(), date, Rates(date), figures, lines);
            switch (SnapshotChecks.Problem(snapshot, _screen.Today, _snapshots.Select(s => s.Date), states))
            {
                case null:
                    snapshots.Add(snapshot);
                    break;
                case SnapshotProblem.RateMissing:
                    return Stop(Strings.Import_RatesNeeded);
                default:
                    return Stop(DisplayText.Format(Strings.Import_DateRefused, DisplayText.LongDate(date)));
            }

            if (!snapshot.Rates.Has(ValuationUnit.Of(_main)))
            {
                return Stop(Strings.Import_RatesNeeded);
            }
        }

        return (assets, snapshots, null);
    }

    /// <summary>The source of each debt name already known, from saved snapshots and today's debts, so columns line up.</summary>
    private Dictionary<(DebtSide, string), (DebtSource Source, Guid Id)> KnownDebts()
    {
        var known = new Dictionary<(DebtSide, string), (DebtSource, Guid)>();
        var current = SnapshotDebts.Compute(SnapshotData.Sources(_store), _screen.Today, _store.Calendar);
        foreach (var line in _snapshots.OrderByDescending(s => s.Date).SelectMany(s => s.Lines).Concat(current))
        {
            if (line.SourceId is { } id)
            {
                known.TryAdd((line.Side, line.Name!), (line.Source, id));
            }
        }

        return known;
    }

    private static SnapshotDebtLine Line(DebtRow row, Dictionary<(DebtSide, string), (DebtSource Source, Guid Id)> known)
    {
        if (row.Name is null)
        {
            return new SnapshotDebtLine(Guid.NewGuid(), row.Side, DebtSource.Overdue, null, null, row.Amount, row.Corrected);
        }

        // An unknown name is kept as a personal record, with one id for all its dates.
        if (!known.TryGetValue((row.Side, row.Name), out var source))
        {
            known[(row.Side, row.Name)] = source = (DebtSource.PersonalDebt, Guid.NewGuid());
        }

        return new SnapshotDebtLine(Guid.NewGuid(), row.Side, source.Source, source.Id, row.Name, row.Amount, row.Corrected);
    }

    [RelayCommand]
    private void Import()
    {
        if (_plan is null || !CanImport)
        {
            return;
        }

        var (assets, snapshots, problem) = Build();
        if (problem is not null)
        {
            Problem = problem;
            return;
        }

        // Accounts whose every figure was a zero before they were held are not opened.
        var used = snapshots.SelectMany(s => s.Accounts).Select(a => a.Account).ToHashSet();
        foreach (var asset in assets.Where(a => used.Contains(a.Id)))
        {
            _store.AddAsset(asset);
        }

        foreach (var snapshot in snapshots)
        {
            _store.AddSnapshot(snapshot);
        }

        _isClosed = true;
        _screen.CloseDialog(changed: true);
        _screen.ReportImport(snapshots.Count);
    }

    [RelayCommand]
    private void Back()
    {
        _plan = null;
        IsReviewing = false;
        IsFetchingRates = false;
        CanImport = false;
        Problem = null;
    }

    [RelayCommand]
    private void Cancel()
    {
        _isClosed = true;
        _screen.CloseDialog();
    }

    private void ShowErrors(List<ImportError> errors)
    {
        const int Shown = 20;
        Errors.Clear();
        foreach (var error in errors.OrderBy(e => e.InRatesFile).ThenBy(e => e.Line).Take(Shown))
        {
            var file = (error.InRatesFile ? _rates : _balances)!.Name;
            var text = DisplayText.Format(Strings.ResourceManager.GetString("Import_Error_" + error.Problem, Strings.Culture)!, error.Detail);
            Errors.Add(error.Line == 0 ? $"{file}: {text}" : DisplayText.Format(Strings.Import_ErrorLine, file, error.Line, text));
        }

        if (errors.Count > Shown)
        {
            Errors.Add(DisplayText.Format(Strings.Import_MoreErrors, errors.Count - Shown));
        }

        HasErrors = errors.Count > 0;
    }
}
