using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.Data;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Debts;
using HomeCoffer.Domain.Loans;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.App.ViewModels;

/// <summary>The payment tracking screen: one budget year as a grid, with totals and a cell details panel.</summary>
public sealed partial class PaymentTrackingViewModel : ObservableObject
{
    private readonly BudgetStore _store;
    private readonly TimeProvider _time;
    private readonly Action? _showDebts;
    private readonly Action? _showAssets;
    private readonly HashSet<GroupId> _collapsed = [];
    private PaymentGrid? _grid;

    public PaymentTrackingViewModel(BudgetStore store, TimeProvider time, Action? showDebts = null, Action? showAssets = null)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _time = time ?? throw new ArgumentNullException(nameof(time));
        _showDebts = showDebts;
        _showAssets = showAssets;
        var currentYear = Calendar.YearOf(Today);
        Years = [currentYear.Previous(), currentYear, currentYear.Next()];
        SelectedYear = currentYear; // builds the grid
    }

    private PeriodCalendar Calendar => _store.Calendar;

    internal DateOnly Today => DateOnly.FromDateTime(_time.GetLocalNow().DateTime);

    public string TodayText => DisplayText.Format(Strings.PaymentTracking_Today, DisplayText.LongDate(Today));

    public IReadOnlyList<BudgetYear> Years { get; }

    [ObservableProperty]
    public partial BudgetYear SelectedYear { get; set; }

    [ObservableProperty]
    public partial bool ShowAll { get; set; }

    /// <summary>The open cell dialog: item, card, personal debt or loan cell details.</summary>
    [ObservableProperty]
    public partial ObservableObject? Details { get; set; }

    [ObservableProperty]
    public partial ItemEditorViewModel? Editor { get; set; }

    /// <summary>The open search (Ctrl+F), if any.</summary>
    [ObservableProperty]
    public partial SearchViewModel? Search { get; set; }

    /// <summary>A one-line message above the grid (for example: the saved item is hidden this year).</summary>
    [ObservableProperty]
    public partial string? Notice { get; set; }

    public ObservableCollection<string> MonthHeaders { get; } = [];

    /// <summary>Section headings and item/group lines, in display order.</summary>
    public ObservableCollection<object> Rows { get; } = [];

    public ObservableCollection<TotalRowViewModel> Totals { get; } = [];

    /// <summary>A dialog (cell details, item or search) is open; the grid behind it is out of reach.</summary>
    public bool IsDialogOpen => Editor is not null || Details is not null || Search is not null;

    partial void OnSearchChanged(SearchViewModel? value) => OnPropertyChanged(nameof(IsDialogOpen));

    partial void OnEditorChanged(ItemEditorViewModel? value) => OnPropertyChanged(nameof(IsDialogOpen));

    partial void OnDetailsChanged(ObservableObject? value) => OnPropertyChanged(nameof(IsDialogOpen));

    partial void OnSelectedYearChanged(BudgetYear value)
    {
        Notice = null;
        Rebuild();
    }

    partial void OnShowAllChanged(bool value)
    {
        Notice = null;
        Rebuild();
    }

    internal void Rebuild()
    {
        // The month before the year is loaded too: January's card plan includes December's unpaid part.
        var records = _store.LoadRecords(SelectedYear.First.Previous(), SelectedYear.Last);
        var loanSections = LoanRows.Build(SelectedYear, _store.LoadLoanStates(), Today, Calendar, ShowAll);
        _grid = PaymentGrid.Build(SelectedYear, _store.LoadItems(), _store.LoadGroups(), records, Today, Calendar, ShowAll,
            loanSections.InstalmentLines);
        var cardRows = CardRows.Build(SelectedYear, _store.LoadCards(), _store.LoadStatements(), records, Today, Calendar, ShowAll);
        var months = SelectedYear.Months;

        MonthHeaders.Clear();
        foreach (var month in months)
        {
            MonthHeaders.Add(DisplayText.MonthShort(month));
        }

        Rows.Clear();
        AddSection(Strings.Section_Income, ItemKind.Income, _grid.IncomeRows, months);
        AddSection(Strings.Section_Expense, ItemKind.Expense, _grid.ExpenseRows, months);
        foreach (var heading in loanSections.Headings)
        {
            Rows.Add(LineRowViewModel.ForLoanHeading(heading, loanSections.Headings.Count > 1, months));
            foreach (var row in heading.Rows)
            {
                Rows.Add(LineRowViewModel.ForLoan(row, months, this));
            }
        }
        if (cardRows.Count > 0)
        {
            Rows.Add(new NoteSectionRowViewModel(Strings.Section_CardPayments, Strings.Section_NotInTotals));
            foreach (var row in cardRows)
            {
                Rows.Add(LineRowViewModel.ForCard(row, months, this));
            }
        }

        var debtSections = DebtRows.Build(SelectedYear, _store.LoadDebtStates(), Today, Calendar, ShowAll);
        var assetRows = AssetRows.Build(SelectedYear, _store.LoadAssetStates(), Calendar);
        if (!debtSections.IsEmpty || loanSections.Movements.Count > 0 || assetRows.Count > 0)
        {
            Rows.Add(new NoteSectionRowViewModel(Strings.Section_Movements, Strings.Section_NotInTotals));
            AddDebtGroup(Strings.Section_PersonalDebtPayments, debtSections.Debts, months);
            AddDebtGroup(Strings.Section_ReceivableCollections, debtSections.Receivables, months);
            if (loanSections.Movements.Count > 0)
            {
                Rows.Add(new SubheadingRowViewModel(Strings.Section_LoanMovements));
                foreach (var row in loanSections.Movements)
                {
                    Rows.Add(LineRowViewModel.ForLoanMovement(row, months, this));
                }
            }

            if (assetRows.Count > 0)
            {
                Rows.Add(new SubheadingRowViewModel(Strings.Section_AssetMovements));
                foreach (var row in assetRows)
                {
                    Rows.Add(LineRowViewModel.ForAssetMovement(row, months, this));
                }
            }
        }

        Totals.Clear();
        foreach (var currency in _grid.AnnualTotals.Currencies)
        {
            AddTotals(currency);
        }
    }

    private void AddDebtGroup(string title, IReadOnlyList<DebtRow> rows, IReadOnlyList<BudgetMonth> months)
    {
        if (rows.Count == 0)
        {
            return;
        }

        Rows.Add(new SubheadingRowViewModel(title));
        foreach (var row in rows)
        {
            Rows.Add(LineRowViewModel.ForDebt(row, months, this));
        }
    }

    private void AddSection(string title, ItemKind kind, IReadOnlyList<GridRow> rows, IReadOnlyList<BudgetMonth> months)
    {
        Rows.Add(new SectionRowViewModel(title, DisplayText.Format(Strings.Section_AddItemTo, title), new RelayCommand(() => AddItem(kind))));
        foreach (var row in rows)
        {
            AddRow(row, months);
        }
    }

    private void AddRow(GridRow row, IReadOnlyList<BudgetMonth> months)
    {
        switch (row)
        {
            case ItemRow item:
                Rows.Add(LineRowViewModel.ForItem(item, months, this));
                break;
            case GroupRow group:
                var expanded = !_collapsed.Contains(group.Group.Id);
                Rows.Add(LineRowViewModel.ForGroup(group, expanded, months, ToggleGroup));
                if (expanded)
                {
                    foreach (var child in group.Children)
                    {
                        AddRow(child, months);
                    }
                }

                break;
        }
    }

    private void AddTotals(Currency currency)
    {
        var months = _grid!.MonthTotals.Select(t => t.For(currency)).ToArray();
        var year = _grid.AnnualTotals.For(currency);
        Totals.Add(TotalRowViewModel.Create(Strings.Total_Income, currency, months, year, t => t.Income, t => t.IncomeWithoutPotential, t => !t.PotentialIncome.IsZero));
        Totals.Add(TotalRowViewModel.Create(Strings.Total_Expense, currency, months, year, t => t.Expense, t => t.ExpenseWithoutPotential, t => !t.PotentialExpense.IsZero));
        Totals.Add(TotalRowViewModel.Create(Strings.Total_Difference, currency, months, year, t => t.Difference, t => t.DifferenceWithoutPotential, t => t.IncludesPotential, isDifference: true));
    }

    private void ToggleGroup(GroupId id)
    {
        if (!_collapsed.Remove(id))
        {
            _collapsed.Add(id);
        }

        Rebuild();
    }

    internal void OpenDetails(ItemId item, BudgetMonth month) =>
        Details = new CellDetailsViewModel(_store, item, month, this);

    /// <summary>Space on a planned cell: realize it with the planned amount, dated today.</summary>
    internal void QuickRealize(ItemId itemId, BudgetMonth month)
    {
        var item = _store.LoadItem(itemId);
        var cell = CellEvaluator.Evaluate(item, month, _store.RecordOf(itemId, month), Today, Calendar);
        if (cell.Status is CellStatus.Planned or CellStatus.Overdue && cell.Planned is { } planned)
        {
            _store.AddEntry(itemId, month, planned, Today);
            Rebuild();
        }
    }

    internal void OpenCardDetails(CardId card, BudgetMonth month) =>
        Details = new CardCellDetailsViewModel(_store, card, month, this);

    /// <summary>Space on a planned or overdue card cell: pay its plan today.</summary>
    internal void QuickRealizeCard(CardId cardId, BudgetMonth month)
    {
        var card = _store.LoadCard(cardId);
        var cell = CardEvaluator.Evaluate(card, month, _store.StatementOf(cardId, month), _store.RecordOf(cardId, month),
            _store.RecordOf(cardId, month.Previous()), Today, Calendar);
        if (cell.Status is CellStatus.Planned or CellStatus.Overdue && cell.Planned is { } planned)
        {
            _store.AddEntry(cardId, month, planned, Today);
            Rebuild();
        }
    }

    internal void OpenDebtDetails(PersonalDebtId debt, BudgetMonth month) =>
        Details = new DebtCellDetailsViewModel(_store, debt, month, this);

    /// <summary>Space on a planned or overdue debt cell: pay (or collect) its plan today.</summary>
    internal void QuickRealizeDebt(PersonalDebtId debt, BudgetMonth month)
    {
        var cell = DebtEvaluator.Evaluate(_store.LoadDebtState(debt), month, Today, Calendar);
        if (cell.Status is CellStatus.Planned or CellStatus.Overdue && cell.Planned is { } planned)
        {
            _store.AddEntry(debt, month, planned, Today);
            Rebuild();
        }
    }

    internal void OpenLoanDetails(LoanId loan, BudgetMonth month) =>
        Details = new LoanCellDetailsViewModel(_store, loan, month, this);

    /// <summary>Space on a planned or overdue instalment cell: pay its plan today.</summary>
    internal void QuickRealizeLoan(LoanId loan, BudgetMonth month)
    {
        var state = _store.LoadLoanState(loan);
        var cell = LoanEvaluator.Evaluate(state, LoanPlan.Instalments(state, Calendar), month, Today, Calendar);
        if (cell.Status is CellStatus.Planned or CellStatus.Overdue && cell.Planned is { } planned)
        {
            _store.AddEntry(loan, month, planned, Today);
            Rebuild();
        }
    }

    internal void OpenLoanMovementDetails(LoanId loan, BudgetMonth month) =>
        Details = new LoanMovementDetailsViewModel(_store, loan, month, this);

    /// <summary>Leaves for the Debts screen (closing any open cell dialog).</summary>
    internal void ShowDebts()
    {
        Details = null;
        Search = null;
        _showDebts?.Invoke();
    }

    /// <summary>Leaves for the Assets screen (closing any open cell dialog).</summary>
    internal void ShowAssets()
    {
        Details = null;
        Search = null;
        _showAssets?.Invoke();
    }

    internal void CloseDetails()
    {
        Details = null;
        Rebuild();
        Search?.Refresh();
    }

    [RelayCommand]
    internal void OpenSearch()
    {
        if (!IsDialogOpen)
        {
            Search = new SearchViewModel(_store, this);
        }
    }

    [RelayCommand]
    private void CloseSearch() => Search = null;

    internal void AddItem(ItemKind kind)
    {
        Notice = null;
        Editor = ItemEditorViewModel.ForNew(_store, this, kind);
    }

    internal void EditItem(ItemId item)
    {
        Notice = null;
        Editor = ItemEditorViewModel.ForExisting(_store, this, item);
    }

    internal void CloseEditor() => Editor = null;

    /// <summary>After a save: close the dialog, redraw, and say so if the item has nothing to show this year.</summary>
    internal void ItemSaved(ItemId item)
    {
        Editor = null;
        Rebuild();
        Notice = !ShowAll && !Contains(_grid!.IncomeRows, item) && !Contains(_grid.ExpenseRows, item)
            ? Strings.Notice_HiddenAfterSave
            : null;
    }

    internal void ItemDeleted()
    {
        Editor = null;
        Rebuild();
    }

    [RelayCommand]
    private void DismissNotice() => Notice = null;

    private static bool Contains(IEnumerable<GridRow> rows, ItemId item) =>
        rows.Any(row => row switch
        {
            ItemRow line => line.Item.Id == item,
            GroupRow group => Contains(group.Children, item),
            _ => false,
        });

    [RelayCommand]
    private void Close() => CloseDetails();
}

/// <summary>A section heading such as INCOME, with its "+ Add item" command.</summary>
public sealed record SectionRowViewModel(string Title, string AddLabel, IRelayCommand AddCommand);

/// <summary>A section heading without an add button, with a short note (CARD PAYMENTS · not in the totals).</summary>
public sealed record NoteSectionRowViewModel(string Title, string Note);

/// <summary>A subgroup heading inside a section (Personal debt payments, Receivable collections).</summary>
public sealed record SubheadingRowViewModel(string Title);
