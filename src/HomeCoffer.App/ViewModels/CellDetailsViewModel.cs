using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Demo;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.App.ViewModels;

/// <summary>The details panel of one item cell: plan, actual entries and the realize / undo actions.</summary>
public sealed partial class CellDetailsViewModel : ObservableObject
{
    private readonly DemoBudget _budget;
    private readonly Item _item;
    private readonly BudgetMonth _month;
    private readonly PaymentTrackingViewModel _screen;

    public CellDetailsViewModel(DemoBudget budget, ItemId itemId, BudgetMonth month, PaymentTrackingViewModel screen)
    {
        _budget = budget;
        _item = budget.Item(itemId);
        _month = month;
        _screen = screen;
        Title = $"{_item.Name} · {DisplayText.MonthLong(month)}";
        FrequencyText = DisplayText.Frequency(_item.Schedule.Frequency);
        EntryDate = screen.Today.ToDateTime(TimeOnly.MinValue);
        Refresh();
    }

    public string Title { get; }

    public string FrequencyText { get; }

    [ObservableProperty]
    public partial string StatusText { get; private set; } = "";

    [ObservableProperty]
    public partial string DueText { get; private set; } = "";

    [ObservableProperty]
    public partial string PlannedText { get; private set; } = "";

    [ObservableProperty]
    public partial string ActualText { get; private set; } = "";

    [ObservableProperty]
    public partial string? DeviationText { get; private set; }

    [ObservableProperty]
    public partial string? OverdueText { get; private set; }

    [ObservableProperty]
    public partial string? PotentialText { get; private set; }

    [ObservableProperty]
    public partial bool CanRealizeAsPlanned { get; private set; }

    [ObservableProperty]
    public partial bool CanUndo { get; private set; }

    [ObservableProperty]
    public partial string AmountInput { get; set; } = "";

    [ObservableProperty]
    public partial DateTime? EntryDate { get; set; }

    [ObservableProperty]
    public partial string? Error { get; private set; }

    public ObservableCollection<string> Entries { get; } = [];

    private void Refresh()
    {
        var calendar = _budget.Calendar;
        var record = _budget.RecordOf(_item.Id, _month);
        var cell = CellEvaluator.Evaluate(_item, _month, record, _screen.Today, calendar);
        var occurrences = _item.Schedule.OccurrencesIn(calendar, calendar.YearOf(_month)).Where(o => o.Month == _month).ToArray();
        var dues = occurrences.Select(o => o.DueDate).OfType<DateOnly>().Select(DisplayText.Date).ToArray();

        StatusText = DisplayText.Status(cell.Status);
        DueText = dues.Length > 0 ? string.Join(", ", dues) : Strings.Modal_NoDue;
        PlannedText = cell.Planned is { } planned ? DisplayText.AmountWithCurrency(planned) : Strings.Modal_Unplanned;
        ActualText = cell.Actual is { } actual ? DisplayText.AmountWithCurrency(actual) : Strings.Modal_NotRealized;
        DeviationText = cell.AdverseDeviation && cell.Planned is { } p && cell.Actual is { } a
            ? DisplayText.Format(Strings.Modal_DeviationText, DisplayText.AmountWithCurrency(p), DisplayText.AmountWithCurrency(a), DisplayText.AmountWithCurrency(a - p))
            : null;
        OverdueText = cell.Status == CellStatus.Overdue ? Strings.Modal_OverdueText : null;
        PotentialText = cell.Potential.IsZero ? null : DisplayText.Format(Strings.Modal_PotentialText, DisplayText.AmountWithCurrency(cell.Potential));
        CanRealizeAsPlanned = cell.Status is CellStatus.Planned or CellStatus.Overdue;
        CanUndo = cell.Status == CellStatus.Realized;

        Entries.Clear();
        foreach (var entry in record?.SubEntries ?? [])
        {
            Entries.Add($"{DisplayText.Date(entry.Date)}   {DisplayText.AmountWithCurrency(entry.Amount)}");
        }
    }

    private DateOnly Date => EntryDate is { } date ? DateOnly.FromDateTime(date) : _screen.Today;

    [RelayCommand]
    private void RealizeAsPlanned()
    {
        var cell = CellEvaluator.Evaluate(_item, _month, _budget.RecordOf(_item.Id, _month), _screen.Today, _budget.Calendar);
        if (cell.Planned is { } planned)
        {
            _budget.AddEntry(_item.Id, _month, planned, Date);
            Changed();
        }
    }

    [RelayCommand]
    private void AddEntry()
    {
        if (!decimal.TryParse(AmountInput, NumberStyles.Number, CultureInfo.CurrentCulture, out var amount) || amount == 0)
        {
            Error = Strings.Modal_InvalidAmount;
            return;
        }

        _budget.AddEntry(_item.Id, _month, new Money(amount, _item.Currency), Date);
        AmountInput = "";
        Changed();
    }

    [RelayCommand]
    private void Undo()
    {
        _budget.UndoRealization(_item.Id, _month);
        Changed();
    }

    private void Changed()
    {
        Error = null;
        Refresh();
        _screen.Rebuild();
    }
}
