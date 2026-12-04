using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Data;
using HomeCoffer.Domain.Loans;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.App.ViewModels;

/// <summary>
/// The dialog of one instalment cell: the item cell dialog (realize the plan, add an entry, undo) plus an optional
/// current remaining principal, saved as an instalment principal record dated like the entry.
/// </summary>
public sealed partial class LoanCellDetailsViewModel : ObservableObject
{
    private readonly BudgetStore _store;
    private readonly Loan _loan;
    private readonly BudgetMonth _month;
    private readonly PaymentTrackingViewModel _screen;

    public LoanCellDetailsViewModel(BudgetStore store, LoanId loanId, BudgetMonth month, PaymentTrackingViewModel screen)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _screen = screen ?? throw new ArgumentNullException(nameof(screen));
        _loan = store.LoadLoan(loanId);
        _month = month;
        Title = $"{_loan.Name} · {DisplayText.MonthLong(month)}";
        EntryDate = screen.Today.ToDateTime(TimeOnly.MinValue);
        Refresh();
    }

    public string Title { get; }

    [ObservableProperty] public partial string FrequencyText { get; private set; } = "";
    [ObservableProperty] public partial string StatusText { get; private set; } = "";
    [ObservableProperty] public partial string DueText { get; private set; } = "";
    [ObservableProperty] public partial string PlannedText { get; private set; } = "";
    [ObservableProperty] public partial string ActualText { get; private set; } = "";
    [ObservableProperty] public partial string CurrentPrincipalText { get; private set; } = "";
    [ObservableProperty] public partial string? DeviationText { get; private set; }
    [ObservableProperty] public partial string? OverdueText { get; private set; }
    [ObservableProperty] public partial string? PotentialText { get; private set; }
    [ObservableProperty] public partial bool CanRealizeAsPlanned { get; private set; }
    [ObservableProperty] public partial bool CanUndo { get; private set; }
    [ObservableProperty] public partial string AmountInput { get; set; } = "";
    [ObservableProperty] public partial string PrincipalInput { get; set; } = "";
    [ObservableProperty] public partial DateTime? EntryDate { get; set; }
    [ObservableProperty] public partial string? Error { get; private set; }

    public ObservableCollection<string> Entries { get; } = [];

    private DateOnly Date => EntryDate is { } date ? DateOnly.FromDateTime(date) : _screen.Today;

    private (LoanState State, IReadOnlyList<Instalment> Instalments, CellView Cell) Load()
    {
        var state = _store.LoadLoanState(_loan.Id);
        var instalments = LoanPlan.Instalments(state, _store.Calendar);
        return (state, instalments, LoanEvaluator.Evaluate(state, instalments, _month, _screen.Today, _store.Calendar));
    }

    private void Refresh()
    {
        var (state, instalments, cell) = Load();
        var dues = instalments.Where(i => i.Month == _month).Select(i => DisplayText.Date(i.Date)).ToArray();
        var latest = state.LatestPrincipal;

        FrequencyText = DisplayText.LoanFrequency(LoanPlan.SegmentAt(state, _store.Calendar.RangeOf(_month).Start).Frequency);
        StatusText = DisplayText.Status(cell.Status);
        DueText = dues.Length > 0 ? string.Join(", ", dues) : Strings.Modal_NoDue;
        PlannedText = cell.Planned is { } planned ? DisplayText.AmountWithCurrency(planned) : Strings.Modal_Unplanned;
        ActualText = cell.Actual is { } actual ? DisplayText.AmountWithCurrency(actual) : Strings.Modal_NotRealized;
        CurrentPrincipalText = DisplayText.Format(Strings.Loan_PrincipalUpdated, DisplayText.AmountWithCurrency(latest.Amount), DisplayText.Date(latest.Date));
        DeviationText = cell.AdverseDeviation && cell.Planned is { } p && cell.Actual is { } a
            ? DisplayText.Format(Strings.Modal_DeviationText, DisplayText.AmountWithCurrency(p), DisplayText.AmountWithCurrency(a), DisplayText.AmountWithCurrency(a - p))
            : null;
        OverdueText = cell.Status == CellStatus.Overdue ? Strings.Modal_OverdueText : null;
        PotentialText = cell.Potential.IsZero ? null : DisplayText.Format(Strings.Modal_PotentialText, DisplayText.AmountWithCurrency(cell.Potential));
        CanRealizeAsPlanned = cell.Status is CellStatus.Planned or CellStatus.Overdue;
        CanUndo = cell.Status == CellStatus.Realized;

        Entries.Clear();
        foreach (var entry in state.RecordOf(_month)?.SubEntries ?? [])
        {
            Entries.Add($"{DisplayText.Date(entry.Date)}   {DisplayText.AmountWithCurrency(entry.Amount)}");
        }
    }

    [RelayCommand]
    private void RealizeAsPlanned()
    {
        if (!TryReadPrincipal(out var principal) || Load().Cell.Planned is not { } planned)
        {
            return;
        }

        Save(planned, principal);
    }

    [RelayCommand]
    private void AddEntry()
    {
        if (InputNumber.ParseDecimal(AmountInput, out _) is not { } amount || amount == 0)
        {
            Error = InputNumber.ErrorFor(AmountInput, Strings.Modal_InvalidAmount);
            return;
        }

        if (!TryReadPrincipal(out var principal))
        {
            return;
        }

        if (Save(new Money(amount, _loan.Currency), principal))
        {
            AmountInput = "";
        }
    }

    [RelayCommand]
    private void Undo()
    {
        _store.UndoRealization(_loan.Id, _month);
        Changed();
    }

    [RelayCommand]
    private void OpenDebts() => _screen.ShowDebts();

    /// <summary>
    /// The optional principal: blank, or zero or more, with an entry date the loan's principal records accept. Shows the
    /// error and returns false otherwise, so nothing is written.
    /// </summary>
    private bool TryReadPrincipal(out decimal? principal)
    {
        principal = InputNumber.ParseDecimal(PrincipalInput, out var invalid);
        Error = invalid ? InputNumber.ErrorFor(PrincipalInput, Strings.CardEditor_NotANumber)
            : principal < 0 ? Strings.CardEditor_NotNegative
            : principal is not null ? LoanMessages.DateError(_store.LoadLoanState(_loan.Id), Date, _screen.Today)
            : null;
        return Error is null;
    }

    /// <summary>
    /// Adds the entry, then the optional principal (a second write). A refusal of either shows its reason; when only the
    /// principal is refused the entry stays and the principal remains in its field. Returns whether the entry was saved.
    /// </summary>
    private bool Save(Money amount, decimal? principal)
    {
        if (!TryWrite(() => _store.AddEntry(_loan.Id, _month, amount, Date)))
        {
            return false;
        }

        var principalSaved = principal is not { } value || TryWrite(() => _store.SetPrincipal(
            new PrincipalRecord(Guid.NewGuid(), _loan.Id, Date, new Money(value, _loan.Currency), PrincipalSource.Instalment)));
        var error = Error;
        Changed();
        if (principalSaved)
        {
            PrincipalInput = "";
        }
        else
        {
            Error = error;
        }

        return true;
    }

    /// <summary>Runs one store write; on a refusal shows the reason (as the debt cell dialog does) and returns false.</summary>
    private bool TryWrite(Action write)
    {
        try
        {
            write();
            return true;
        }
        catch (LoanRefusedException refusal)
        {
            Error = LoanMessages.For(refusal);
        }
        catch (Exception error) when (error is InvalidOperationException or ArgumentException)
        {
            Error = Strings.Editor_SaveFailed;
        }

        return false;
    }

    private void Changed()
    {
        Error = null;
        Refresh();
        _screen.Rebuild();
    }
}
