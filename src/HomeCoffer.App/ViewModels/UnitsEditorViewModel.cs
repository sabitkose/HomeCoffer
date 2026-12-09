using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Data;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Snapshots;

namespace HomeCoffer.App.ViewModels;

/// <summary>One valuation unit in the Units dialog; the main currency cannot be removed.</summary>
public sealed record UnitRowViewModel(ValuationUnit Unit, string Text, bool CanRemove, IRelayCommand RemoveCommand, string RemoveLabel);

/// <summary>
/// The household's main currency, the units net worth is shown in (currencies and grams of metals) and the weight unit
/// metal units are shown in. A new main currency joins the list.
/// </summary>
public sealed partial class UnitsEditorViewModel : ObservableObject
{
    private readonly BudgetStore _store;
    private readonly AssetsViewModel _screen;
    private readonly IReadOnlyList<CurrencyOption> _currencies;
    private readonly List<ValuationUnit> _units;
    private readonly bool _ready;
    private readonly IReadOnlyList<CurrencyOption> _cryptos = ValuationUnit.Cryptos.Select(u => new CurrencyOption(Currency.Parse(u.Code), u.Code == "BTC" ? "Bitcoin" : "Ether")).ToArray();
    private Currency? _main;

    public UnitsEditorViewModel(BudgetStore store, AssetsViewModel screen)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _screen = screen ?? throw new ArgumentNullException(nameof(screen));
        _currencies = CurrencyCatalog.Options(UnitSettings.CurrenciesInUse(store));
        var main = UnitSettings.Main(store);
        _units = [.. UnitSettings.Units(store, main)];
        CurrencyChoices = _currencies.Select(c => c.Display).ToArray();
        AddChoices = [.. Enum.GetValues<Metal>().Select(AssetText.MetalChoice), .. _cryptos.Select(c => c.Display), .. CurrencyChoices];
        DirectionChoices = Enum.GetValues<RateDirection>().Select(d => new RateDirectionOption(d, AssetText.DirectionChoice(d))).ToArray();
        SelectedDirection = DirectionChoices.Single(c => c.Direction == UnitSettings.Direction(store, main));
        WeightChoices = Enum.GetValues<WeightUnit>().Select(u => new WeightUnitOption(u, AssetText.WeightChoice(u))).ToArray();
        SelectedWeight = WeightChoices.Single(c => c.Unit == UnitSettings.Weight(store, main));
        MainCurrencyText = _currencies.FirstOrDefault(c => c.Currency == main)?.Display ?? main.Code;
        _ready = true;
        Update();
    }

    public IReadOnlyList<string> CurrencyChoices { get; }

    /// <summary>The metals, then every currency.</summary>
    public IReadOnlyList<string> AddChoices { get; }

    public IReadOnlyList<WeightUnitOption> WeightChoices { get; }

    public IReadOnlyList<RateDirectionOption> DirectionChoices { get; }

    [ObservableProperty]
    public partial RateDirectionOption SelectedDirection { get; set; }

    [ObservableProperty]
    public partial WeightUnitOption SelectedWeight { get; set; }

    public ObservableCollection<UnitRowViewModel> Units { get; } = [];

    [ObservableProperty]
    public partial string MainCurrencyText { get; set; } = "";

    [ObservableProperty]
    public partial string? MainCurrencyError { get; private set; }

    [ObservableProperty]
    public partial string AddText { get; set; } = "";

    [ObservableProperty]
    public partial string? AddError { get; private set; }

    [ObservableProperty]
    public partial string? SaveError { get; private set; }

    [ObservableProperty]
    public partial bool CanSave { get; private set; }

    partial void OnMainCurrencyTextChanged(string value) => Update();

    partial void OnSelectedWeightChanged(WeightUnitOption value) => Update();

    partial void OnAddTextChanged(string value) => AddError = null;

    [RelayCommand]
    private void Add()
    {
        var metal = Enum.GetValues<Metal>().Where(m => AssetText.MetalChoice(m) == AddText.Trim()).Select(m => (Metal?)m).FirstOrDefault();
        var unit = metal is { } chosen ? ValuationUnit.MetalGram(chosen)
            : CurrencyCatalog.Find(_cryptos, AddText)?.Currency is { } coin ? ValuationUnit.Of(coin)
            : CurrencyCatalog.Find(_currencies, AddText)?.Currency is { } currency ? ValuationUnit.Of(currency)
            : (ValuationUnit?)null;
        if (unit is not { } added)
        {
            AddError = Strings.Editor_CurrencyUnknown;
            return;
        }

        if (!_units.Contains(added))
        {
            _units.Add(added);
        }

        AddText = "";
        Update();
    }

    [RelayCommand]
    private void Save()
    {
        if (!CanSave || _main is not { } main)
        {
            return;
        }

        try
        {
            _store.SaveUnitSettings(main, _units, SelectedWeight.Unit, SelectedDirection.Direction);
            _screen.CloseDialog(changed: true);
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException)
        {
            SaveError = Strings.Editor_SaveFailed;
        }
    }

    [RelayCommand]
    private void Cancel() => _screen.CloseDialog();

    private void Remove(ValuationUnit unit)
    {
        _units.Remove(unit);
        Update();
    }

    private void Update()
    {
        if (!_ready)
        {
            return;
        }

        _main = CurrencyCatalog.Find(_currencies, MainCurrencyText)?.Currency;
        MainCurrencyError = _main is null ? Strings.Editor_CurrencyUnknown : null;
        var main = _main is { } m ? ValuationUnit.Of(m) : (ValuationUnit?)null;
        if (main is { } chosen && !_units.Contains(chosen))
        {
            _units.Insert(0, chosen);
        }

        Units.Clear();
        foreach (var unit in _units)
        {
            var text = SnapshotText.Unit(unit, SelectedWeight.Unit);
            Units.Add(new UnitRowViewModel(unit, text, unit != main, new RelayCommand(() => Remove(unit)),
                DisplayText.Format(Strings.UnitsEditor_RemoveLabel, text)));
        }

        CanSave = _main is not null;
    }
}
