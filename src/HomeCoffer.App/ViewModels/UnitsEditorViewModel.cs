using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Data;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Snapshots;

namespace HomeCoffer.App.ViewModels;

/// <summary>One valuation unit in the Units dialog; the main currency cannot be removed.</summary>
public sealed record UnitRowViewModel(ValuationUnit Unit, string Text, bool CanRemove, IRelayCommand RemoveCommand, string RemoveLabel);

/// <summary>The household's main currency and the units net worth is shown in. A new main currency joins the list.</summary>
public sealed partial class UnitsEditorViewModel : ObservableObject
{
    private readonly BudgetStore _store;
    private readonly AssetsViewModel _screen;
    private readonly IReadOnlyList<CurrencyOption> _currencies;
    private readonly List<ValuationUnit> _units;
    private readonly bool _ready;
    private Currency? _main;

    public UnitsEditorViewModel(BudgetStore store, AssetsViewModel screen)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _screen = screen ?? throw new ArgumentNullException(nameof(screen));
        _currencies = CurrencyCatalog.Options(UnitSettings.CurrenciesInUse(store));
        var main = UnitSettings.Main(store);
        _units = [.. UnitSettings.Units(store, main)];
        CurrencyChoices = _currencies.Select(c => c.Display).ToArray();
        AddChoices = [Strings.Unit_GoldGramsChoice, .. CurrencyChoices];
        MainCurrencyText = _currencies.FirstOrDefault(c => c.Currency == main)?.Display ?? main.Code;
        _ready = true;
        Update();
    }

    public IReadOnlyList<string> CurrencyChoices { get; }

    /// <summary>Grams of gold, then every currency.</summary>
    public IReadOnlyList<string> AddChoices { get; }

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

    partial void OnAddTextChanged(string value) => AddError = null;

    [RelayCommand]
    private void Add()
    {
        var unit = AddText.Trim() == Strings.Unit_GoldGramsChoice ? ValuationUnit.GoldGram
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
            _store.SaveUnitSettings(main, _units);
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
            var text = SnapshotText.Unit(unit);
            Units.Add(new UnitRowViewModel(unit, text, unit != main, new RelayCommand(() => Remove(unit)),
                DisplayText.Format(Strings.UnitsEditor_RemoveLabel, text)));
        }

        CanSave = _main is not null;
    }
}
