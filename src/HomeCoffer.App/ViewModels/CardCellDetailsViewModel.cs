using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Data;
using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.App.ViewModels;

/// <summary>The dialog of one card payment cell: plan (statement or estimate), payments, carry-over and warnings.</summary>
public sealed partial class CardCellDetailsViewModel : ObservableObject
{
    private readonly BudgetStore _store;
    private readonly Card _card;
    private readonly BudgetMonth _month;
    private readonly PaymentTrackingViewModel _screen;

    public CardCellDetailsViewModel(BudgetStore store, CardId cardId, BudgetMonth month, PaymentTrackingViewModel screen)
    {
        _store = store;
        _card = store.LoadCard(cardId);
        _month = month;
        _screen = screen;
        Title = $"{_card.Name} · {DisplayText.MonthLong(month)}";
        DueText = DisplayText.Date(_card.DueDateIn(month, store.Calendar));
        EntryDate = screen.Today.ToDateTime(TimeOnly.MinValue);
        Refresh();
    }

    public string Title { get; }

    public string DueText { get; }

    public string ExcludedText { get; } = Strings.Modal_CardExcluded;

    [ObservableProperty]
    public partial string StatusText { get; private set; } = "";

    [ObservableProperty]
    public partial string PlannedText { get; private set; } = "";

    [ObservableProperty]
    public partial string ActualText { get; private set; } = "";

    [ObservableProperty]
    public partial string? CarryOverText { get; private set; }

    [ObservableProperty]
    public partial string? DeviationText { get; private set; }

    [ObservableProperty]
    public partial string? BelowMinimumText { get; private set; }

    [ObservableProperty]
    public partial string? OverdueText { get; private set; }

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

    private DateOnly Date => EntryDate is { } date ? DateOnly.FromDateTime(date) : _screen.Today;

    private CardCell Evaluate() => CardEvaluator.Evaluate(_card, _month, _store.StatementOf(_card.Id, _month),
        _store.RecordOf(_card.Id, _month), _store.RecordOf(_card.Id, _month.Previous()), _screen.Today, _store.Calendar);

    private void Refresh()
    {
        var cell = Evaluate();
        StatusText = DisplayText.Status(cell.Status);
        PlannedText = cell.Planned is { } planned ? DisplayText.AmountWithCurrency(planned) : Strings.Modal_Unplanned;
        ActualText = cell.Actual is { } actual ? DisplayText.AmountWithCurrency(actual) : Strings.Modal_NotRealized;
        CarryOverText = cell.CarryOver.IsZero ? null : DisplayText.Format(Strings.Modal_CarryOver, DisplayText.AmountWithCurrency(cell.CarryOver));
        DeviationText = cell.AdverseDeviation && cell.Planned is { } p && cell.Actual is { } a
            ? DisplayText.Format(Strings.Modal_DeviationText, DisplayText.AmountWithCurrency(p), DisplayText.AmountWithCurrency(a),
                DisplayText.AmountWithCurrency(a - p)) + " " + Strings.Modal_CardUnpaidCarries
            : null;
        BelowMinimumText = cell.BelowMinimum && cell.Minimum is { } min
            ? DisplayText.Format(Strings.Modal_BelowMinimum, DisplayText.AmountWithCurrency(min))
            : null;
        OverdueText = cell.Status == CellStatus.Overdue ? Strings.Modal_OverdueText : null;
        CanRealizeAsPlanned = cell.Status is CellStatus.Planned or CellStatus.Overdue;
        CanUndo = cell.Status == CellStatus.Realized;

        Entries.Clear();
        foreach (var entry in _store.RecordOf(_card.Id, _month)?.SubEntries ?? [])
        {
            Entries.Add($"{DisplayText.Date(entry.Date)}   {DisplayText.AmountWithCurrency(entry.Amount)}");
        }
    }

    [RelayCommand]
    private void RealizeAsPlanned()
    {
        if (Evaluate().Planned is { } planned)
        {
            _store.AddEntry(_card.Id, _month, planned, Date);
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

        _store.AddEntry(_card.Id, _month, new Money(amount, _card.Currency), Date);
        AmountInput = "";
        Changed();
    }

    [RelayCommand]
    private void Undo()
    {
        _store.UndoRealization(_card.Id, _month);
        Changed();
    }

    [RelayCommand]
    private void OpenDebts() => _screen.ShowDebts();

    private void Changed()
    {
        Error = null;
        Refresh();
        _screen.Rebuild();
    }
}
