using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.Data;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.App.ViewModels;

/// <summary>
/// Search over the realized entries of all years, by line name (item, card, personal debt, loan) or by exact amount.
/// A result opens its cell dialog above the search.
/// </summary>
public sealed partial class SearchViewModel : ObservableObject
{
    private readonly BudgetStore _store;
    private readonly PaymentTrackingViewModel _screen;
    private List<(string Name, SubEntry Entry, BudgetMonth Month, Action Open)> _entries = [];

    public SearchViewModel(BudgetStore store, PaymentTrackingViewModel screen)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _screen = screen ?? throw new ArgumentNullException(nameof(screen));
        Refresh();
    }

    [ObservableProperty]
    public partial string Query { get; set; } = "";

    [ObservableProperty]
    public partial IReadOnlyList<SearchResultViewModel> Results { get; private set; } = [];

    public bool HasNoResults => !string.IsNullOrWhiteSpace(Query) && Results.Count == 0;

    partial void OnQueryChanged(string value) => Filter();

    /// <summary>Reads the entries again (a cell dialog may have changed them).</summary>
    internal void Refresh()
    {
        var lines = new Dictionary<Guid, (string Name, Action<BudgetMonth> Open)>();
        foreach (var item in _store.LoadItems())
        {
            lines[item.Id.Value] = (item.Name, month => _screen.OpenDetails(item.Id, month));
        }

        foreach (var card in _store.LoadCards())
        {
            lines[card.Id.Value] = (card.Name, month => _screen.OpenCardDetails(card.Id, month));
        }

        foreach (var debt in _store.LoadDebts())
        {
            lines[debt.Id.Value] = (debt.Counterparty, month => _screen.OpenDebtDetails(debt.Id, month));
        }

        foreach (var loan in _store.LoadLoans())
        {
            lines[loan.Id.Value] = (loan.Name, month => _screen.OpenLoanDetails(loan.Id, month));
        }

        _entries = _store.LoadAllRecords()
            .Where(record => lines.ContainsKey(record.Line.Value))
            .SelectMany(record => record.SubEntries.Select(entry =>
            {
                var line = lines[record.Line.Value];
                var month = record.Month;
                return (line.Name, entry, month, (Action)(() => line.Open(month)));
            }))
            .OrderByDescending(e => e.entry.Date)
            .ThenBy(e => e.Name, StringComparer.CurrentCulture)
            .ToList();
        Filter();
    }

    private void Filter()
    {
        var text = Query.Trim();
        if (text.Length == 0)
        {
            Results = [];
        }
        else
        {
            var amount = InputNumber.ParseDecimal(text, out var invalid);
            var compare = System.Globalization.CultureInfo.CurrentCulture.CompareInfo;
            Results = _entries
                .Where(e => compare.IndexOf(e.Name, text, System.Globalization.CompareOptions.IgnoreCase) >= 0
                    || (!invalid && amount is { } value && Math.Abs(e.Entry.Amount.Amount) == Math.Abs(value)))
                .Select(e => new SearchResultViewModel(
                    e.Name,
                    $"{DisplayText.MonthLong(e.Month)} · {DisplayText.Date(e.Entry.Date)}",
                    DisplayText.AmountWithCurrency(e.Entry.Amount),
                    new RelayCommand(e.Open)))
                .ToArray();
        }

        OnPropertyChanged(nameof(HasNoResults));
    }
}

/// <summary>One matching entry: line name, budget month and date, amount.</summary>
public sealed record SearchResultViewModel(string Name, string When, string AmountText, IRelayCommand OpenCommand);
