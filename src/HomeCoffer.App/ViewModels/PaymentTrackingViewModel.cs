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
        RefreshYears();
        // With no year yet the screen shows the empty state; the current year only stands in for the selection.
        SelectedYear = Years.Count > 0 ? Years.Contains(Calendar.YearOf(Today)) ? Calendar.YearOf(Today) : Years[^1] : Calendar.YearOf(Today);
    }

    private PeriodCalendar Calendar => _store.Calendar;

    internal DateOnly Today => DateOnly.FromDateTime(_time.GetLocalNow().DateTime);

    public string TodayText => DisplayText.Format(Strings.PaymentTracking_Today, DisplayText.LongDate(Today));

    /// <summary>The years the household created plus every year that holds data, oldest first.</summary>
    public ObservableCollection<BudgetYear> Years { get; } = [];

    /// <summary>At least one year is listed; otherwise the screen offers only "Add year".</summary>
    public bool HasYears => Years.Count > 0;

    /// <summary>The year typed in the "Add year" box (its start year).</summary>
    [ObservableProperty]
    public partial decimal? NewYear { get; set; }

    /// <summary>The selected year was created by the household and holds no record or plan, so it can be removed from the list.</summary>
    public bool CanRemoveYear => HasYears && _store.LoadYears().Contains(SelectedYear.StartYear) && !YearHasData(SelectedYear);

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
        OnPropertyChanged(nameof(CanRemoveYear));
    }

    /// <summary>Creates the year typed in the box (past or future) and selects it.</summary>
    [RelayCommand]
    private void AddYear()
    {
        if (NewYear is not { } typed || typed is < 1900 or > 2200)
        {
            return;
        }

        var year = new BudgetYear((int)typed, Calendar.Settings.YearStartMonth);
        _store.AddYear(year.StartYear);
        SelectYear(year);
    }

    /// <summary>Removes the selected year from the list; allowed only when it holds no record or plan.</summary>
    [RelayCommand]
    private void RemoveYear()
    {
        if (!CanRemoveYear)
        {
            return;
        }

        var removed = SelectedYear;
        _store.RemoveYear(removed.StartYear);
        RefreshYears();
        SelectedYear = Years.LastOrDefault(y => y.StartYear < removed.StartYear, Years.Count > 0 ? Years[0] : Calendar.YearOf(Today));
        Rebuild();
        OnPropertyChanged(nameof(CanRemoveYear));
    }

    /// <summary>Selects a year, listing it first when it holds data. False when the year is not listed (nothing to show).</summary>
    internal bool SelectYear(BudgetYear year)
    {
        RefreshYears();
        if (!Years.Contains(year))
        {
            return false;
        }

        if (SelectedYear == year)
        {
            Rebuild();
        }
        else
        {
            SelectedYear = year;
        }

        OnPropertyChanged(nameof(CanRemoveYear));
        return true;
    }

    private bool YearHasData(BudgetYear year) => DataMonths().Any(year.Contains);

    /// <summary>Months that already hold something: records, card statements and plans that started by today.</summary>
    private IEnumerable<BudgetMonth> DataMonths()
    {
        var thisMonth = Calendar.MonthOf(Today);
        return _store.LoadAllRecords().Select(r => r.Month)
            .Concat(_store.LoadStatements().Select(st => st.Month))
            .Concat(_store.LoadItems().Select(i => i.Schedule.FirstMonth(Calendar)).Where(m => m <= thisMonth));
    }

    private void RefreshYears()
    {
        var wanted = YearList.Build(_store.LoadYears(), DataMonths(), Calendar);
        if (wanted.SequenceEqual(Years))
        {
            return;
        }

        Years.Clear();
        foreach (var year in wanted)
        {
            Years.Add(year);
        }

        OnPropertyChanged(nameof(HasYears));
    }

    partial void OnShowAllChanged(bool value)
    {
        Notice = null;
        Rebuild();
    }

    internal void Rebuild()
    {
        RefreshYears();
        var table = BuildTable(_collapsed);
        _grid = table.Grid;
        MonthHeaders.Clear();
        foreach (var header in table.MonthHeaders)
        {
            MonthHeaders.Add(header);
        }

        Rows.Clear();
        foreach (var row in table.Rows)
        {
            Rows.Add(row);
        }

        Totals.Clear();
        foreach (var total in table.Totals)
        {
            Totals.Add(total);
        }
    }

    /// <summary>The selected year's rows and totals; the screen passes its collapsed groups, the exports none.</summary>
    private TrackingTable BuildTable(IReadOnlySet<GroupId> collapsed)
    {
        // The month before the year is loaded too: January's card plan includes December's unpaid part.
        var records = _store.LoadRecords(SelectedYear.First.Previous(), SelectedYear.Last);
        var loanSections = LoanRows.Build(SelectedYear, _store.LoadLoanStates(), Today, Calendar, ShowAll);
        var grid = PaymentGrid.Build(SelectedYear, _store.LoadItems(), _store.LoadGroups(), records, Today, Calendar, ShowAll,
            loanSections.InstalmentLines);
        var cardRows = CardRows.Build(SelectedYear, _store.LoadCards(), _store.LoadStatements(), records, Today, Calendar, ShowAll);
        var months = SelectedYear.Months;

        var rows = new List<object>();
        AddSection(Strings.Section_Income, ItemKind.Income, grid.IncomeRows, months, rows, collapsed);
        AddSection(Strings.Section_Expense, ItemKind.Expense, grid.ExpenseRows, months, rows, collapsed);
        foreach (var heading in loanSections.Headings)
        {
            rows.Add(LineRowViewModel.ForLoanHeading(heading, loanSections.Headings.Count > 1, months));
            foreach (var row in heading.Rows)
            {
                rows.Add(LineRowViewModel.ForLoan(row, months, this));
            }
        }
        if (cardRows.Count > 0)
        {
            rows.Add(new NoteSectionRowViewModel(Strings.Section_CardPayments, Strings.Section_NotInTotals));
            foreach (var row in cardRows)
            {
                rows.Add(LineRowViewModel.ForCard(row, months, this));
            }
        }

        var debtSections = DebtRows.Build(SelectedYear, _store.LoadDebtStates(), Today, Calendar, ShowAll);
        var assetRows = AssetRows.Build(SelectedYear, _store.LoadAssetStates(), Calendar);
        if (!debtSections.IsEmpty || loanSections.Movements.Count > 0 || assetRows.Count > 0)
        {
            rows.Add(new NoteSectionRowViewModel(Strings.Section_Movements, Strings.Section_NotInTotals));
            AddDebtGroup(Strings.Section_PersonalDebtPayments, debtSections.Debts, months, rows);
            AddDebtGroup(Strings.Section_ReceivableCollections, debtSections.Receivables, months, rows);
            if (loanSections.Movements.Count > 0)
            {
                rows.Add(new SubheadingRowViewModel(Strings.Section_LoanMovements));
                foreach (var row in loanSections.Movements)
                {
                    rows.Add(LineRowViewModel.ForLoanMovement(row, months, this));
                }
            }

            if (assetRows.Count > 0)
            {
                rows.Add(new SubheadingRowViewModel(Strings.Section_AssetMovements));
                foreach (var row in assetRows)
                {
                    rows.Add(LineRowViewModel.ForAssetMovement(row, months, this));
                }
            }
        }

        var totals = grid.AnnualTotals.Currencies.SelectMany(currency => TotalsOf(grid, currency)).ToList();
        return new TrackingTable(grid, months.Select(DisplayText.MonthShort).ToList(), rows, totals);
    }

    private void AddDebtGroup(string title, IReadOnlyList<DebtRow> debts, IReadOnlyList<BudgetMonth> months, List<object> rows)
    {
        if (debts.Count == 0)
        {
            return;
        }

        rows.Add(new SubheadingRowViewModel(title));
        foreach (var row in debts)
        {
            rows.Add(LineRowViewModel.ForDebt(row, months, this));
        }
    }

    private void AddSection(string title, ItemKind kind, IReadOnlyList<GridRow> lines, IReadOnlyList<BudgetMonth> months,
        List<object> rows, IReadOnlySet<GroupId> collapsed)
    {
        rows.Add(new SectionRowViewModel(title, DisplayText.Format(Strings.Section_AddItemTo, title), new RelayCommand(() => AddItem(kind))));
        foreach (var row in lines)
        {
            AddRow(row, months, rows, collapsed);
        }
    }

    private void AddRow(GridRow row, IReadOnlyList<BudgetMonth> months, List<object> rows, IReadOnlySet<GroupId> collapsed)
    {
        switch (row)
        {
            case ItemRow item:
                rows.Add(LineRowViewModel.ForItem(item, months, this));
                break;
            case GroupRow group:
                var expanded = !collapsed.Contains(group.Group.Id);
                rows.Add(LineRowViewModel.ForGroup(group, expanded, months, ToggleGroup, EditGroup));
                if (expanded)
                {
                    foreach (var child in group.Children)
                    {
                        AddRow(child, months, rows, collapsed);
                    }
                }

                break;
        }
    }

    private static IEnumerable<TotalRowViewModel> TotalsOf(PaymentGrid grid, Currency currency)
    {
        var months = grid.MonthTotals.Select(t => t.For(currency)).ToArray();
        var year = grid.AnnualTotals.For(currency);
        return
        [
            TotalRowViewModel.Create(Strings.Total_Income, currency, months, year, t => t.Income, t => t.IncomeWithoutPotential, t => !t.PotentialIncome.IsZero),
            TotalRowViewModel.Create(Strings.Total_Expense, currency, months, year, t => t.Expense, t => t.ExpenseWithoutPotential, t => !t.PotentialExpense.IsZero),
            TotalRowViewModel.Create(Strings.Total_Difference, currency, months, year, t => t.Difference, t => t.DifferenceWithoutPotential, t => t.IncludesPotential, isDifference: true),
        ];
    }

    private void ToggleGroup(GroupId id)
    {
        if (!_collapsed.Remove(id))
        {
            _collapsed.Add(id);
        }

        Rebuild();
    }

    /// <summary>A line dropped on another of its level: it goes below one it was above, and above one it was below.</summary>
    internal void Drop(RowOrder row, RowOrder target)
    {
        if (!row.CanMoveNextTo(target))
        {
            return;
        }

        var level = Level(row);
        var after = level.IndexOf(row) < level.IndexOf(target);
        if (row.IsGroup)
        {
            _store.MoveGroup(new GroupId(row.Id), new GroupId(target.Id), after);
        }
        else
        {
            _store.MoveItem(new ItemId(row.Id), new ItemId(target.Id), after);
        }

        Rebuild();
    }

    /// <summary>Alt+Up / Alt+Down: one place among the shown lines of the same level.</summary>
    internal void MoveBy(RowOrder row, int step)
    {
        var level = Level(row);
        var to = level.IndexOf(row) + step;
        if (to >= 0 && to < level.Count)
        {
            Drop(row, level[to]);
        }
    }

    private List<RowOrder> Level(RowOrder row) =>
        [.. Rows.OfType<LineRowViewModel>().Select(r => r.Order).OfType<RowOrder>()
            .Where(o => o == row || row.CanMoveNextTo(o))];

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

    internal void EditGroup(GroupId group)
    {
        Notice = null;
        Details = new GroupEditorViewModel(_store, this, group);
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

/// <summary>One budget year as the grid shows it.</summary>
internal sealed record TrackingTable(PaymentGrid Grid, IReadOnlyList<string> MonthHeaders, IReadOnlyList<object> Rows,
    IReadOnlyList<TotalRowViewModel> Totals);

/// <summary>A section heading such as INCOME, with its "+ Add item" command.</summary>
public sealed record SectionRowViewModel(string Title, string AddLabel, IRelayCommand AddCommand);

/// <summary>A section heading without an add button, with a short note (CARD PAYMENTS · not in the totals).</summary>
public sealed record NoteSectionRowViewModel(string Title, string Note);

/// <summary>A subgroup heading inside a section (Personal debt payments, Receivable collections).</summary>
public sealed record SubheadingRowViewModel(string Title);
