using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Data;
using HomeCoffer.Domain.Cards;
using HomeCoffer.Domain.Loans;

namespace HomeCoffer.App.ViewModels;

/// <summary>One plan segment or principal record in the loan dialog; <see cref="DeleteCommand"/> is null when it cannot be deleted.</summary>
public sealed record LoanHistoryRowViewModel(string Text, IRelayCommand? DeleteCommand, string DeleteLabel)
{
    public bool CanDelete => DeleteCommand is not null;
}

/// <summary>Messages and labels shared by the loan dialogs.</summary>
internal static class LoanMessages
{
    public static string For(LoanDraftError error) => error.Problem switch
    {
        LoanProblem.Required when error.Field == LoanField.Name => Strings.LoanEditor_NameRequired,
        LoanProblem.Required => Strings.CardEditor_Required,
        LoanProblem.OutOfRange => Strings.CardEditor_DayRange,
        LoanProblem.Negative => Strings.CardEditor_NotNegative,
        LoanProblem.NotOnPaymentDay => Strings.LoanEditor_NotOnPaymentDay,
        LoanProblem.PaysOff => Strings.PrepaymentEditor_PaysOff,
        LoanProblem.ChangeLater => Strings.PrepaymentEditor_ChangeLater,
        LoanProblem.Closed => Strings.LoanEditor_Closed,
        LoanProblem.NotChangeable => Strings.PlanChangeEditor_NotChangeable,
        LoanProblem.UndoLater => Strings.Loan_UndoLater,
        LoanProblem.StartLocked => Strings.LoanEditor_StartLocked,
        LoanProblem.BeforeStart => Strings.LoanEditor_DateBeforeStart,
        LoanProblem.InFuture => Strings.LoanEditor_DateInFuture,
        LoanProblem.InPast => Strings.LoanEditor_NextInPast,
        _ => Strings.CardEditor_Positive,
    };

    /// <summary>The message for a principal update, prepayment or payoff dated <paramref name="date"/>; null when the date is fine.</summary>
    public static string? DateError(LoanState state, DateOnly date, DateOnly today) =>
        LoanPlan.DateProblem(state, date, today) is { } problem ? For(new LoanDraftError(LoanField.Date, problem)) : null;

    /// <summary>The reason the store gave for refusing a loan write.</summary>
    public static string For(LoanRefusedException refusal)
    {
        ArgumentNullException.ThrowIfNull(refusal);
        return For(new LoanDraftError(LoanField.Loan, refusal.Problem));
    }

    public static string Source(SegmentSource source) => source switch
    {
        SegmentSource.Change => Strings.Loan_SourceChange,
        SegmentSource.Prepayment => Strings.Loan_PaymentPrepayment,
        _ => Strings.Loan_SourceInitial,
    };

    public static string Source(PrincipalSource source) => source switch
    {
        PrincipalSource.Manual => Strings.Loan_SourceManual,
        PrincipalSource.Instalment => Strings.Loan_SourceInstalment,
        PrincipalSource.Prepayment => Strings.Loan_PaymentPrepayment,
        PrincipalSource.Payoff => Strings.Loan_PaymentPayoff,
        _ => Strings.Loan_SourceInitial,
    };
}

/// <summary>
/// Add or edit a loan. The state-today fields can be corrected while the loan has no history and no principal update
/// (the initial principal keeps its date); editing lists the plan segments and principal records (the latest plan
/// change and manual / instalment updates can be deleted).
/// </summary>
public sealed partial class LoanEditorViewModel : ObservableObject
{
    private readonly BudgetStore _store;
    private readonly DebtsViewModel _screen;
    private readonly LoanId? _id;
    private readonly IReadOnlyList<CurrencyOption> _currencies;
    private readonly bool _ready;
    private LoanDraft? _draft;

    private LoanEditorViewModel(BudgetStore store, DebtsViewModel screen, LoanState? state, LoanDraft draft)
    {
        _store = store;
        _screen = screen;
        _id = state?.Loan.Id;
        _currencies = CurrencyCatalog.Options(store.LoadItems().Select(i => i.Currency).Concat(store.LoadCards().Select(c => c.Currency))
            .Concat(store.LoadDebts().Select(d => d.Currency)).Concat(store.LoadLoans().Select(l => l.Currency)));
        IsNew = state is null;
        Title = IsNew ? Strings.LoanEditor_TitleNew : Strings.LoanEditor_TitleEdit;
        IncludesStart = draft.IncludesStart;
        IsCurrencyLocked = state?.IsCurrencyLocked ?? false;
        CanDelete = state is not null && state.Records.Count == 0 && state.Payments.Count == 0;
        ShowsDeleteBlocked = state is not null && !CanDelete;
        CurrencyChoices = _currencies.Select(c => c.Display).ToArray();
        InterestPeriodOptions = [new(InterestPeriod.Monthly, Strings.CardEditor_Monthly), new(InterestPeriod.Yearly, Strings.CardEditor_Yearly)];
        FrequencyOptions =
        [
            new(LoanFrequency.Monthly, Strings.Frequency_Monthly),
            new(LoanFrequency.Biweekly, Strings.Frequency_Biweekly),
            new(LoanFrequency.Weekly, Strings.Frequency_Weekly),
        ];

        NameText = draft.Name;
        CurrencyText = _currencies.FirstOrDefault(c => c.Currency == draft.Currency)?.Display ?? draft.Currency.Code;
        InterestText = Text(draft.InterestRate);
        SelectedInterestPeriod = InterestPeriodOptions.Single(o => o.Period == draft.InterestPeriod);
        OriginalText = Text(draft.OriginalAmount);
        TotalText = Text(draft.TotalInstalments);
        NoteText = draft.Note ?? "";
        PrincipalText = Text(draft.Principal);
        AmountText = Text(draft.Amount);
        CountText = Text(draft.Count);
        SelectedFrequency = FrequencyOptions.Single(o => o.Frequency == draft.Frequency);
        NextDate = draft.NextDate?.ToDateTime(TimeOnly.MinValue);
        PaymentDayText = Text(draft.PaymentDay);
        ShowsDeleteButton = CanDelete;
        RefreshHistory();
        _ready = true;
        Update();
    }

    public static LoanEditorViewModel ForNew(BudgetStore store, DebtsViewModel screen)
    {
        ArgumentNullException.ThrowIfNull(store);
        return new LoanEditorViewModel(store, screen, null, LoanDraft.New(CurrencyCatalog.DefaultFor(store.LoadItems().Select(i => i.Currency), store.MainCurrency)));
    }

    public static LoanEditorViewModel ForExisting(BudgetStore store, DebtsViewModel screen, LoanId id)
    {
        ArgumentNullException.ThrowIfNull(store);
        var state = store.LoadLoanState(id);
        return new LoanEditorViewModel(store, screen, state, LoanDraft.FromState(state));
    }

    public string Title { get; }

    public bool IsNew { get; }

    /// <summary>The state-today fields can be edited (a new loan, or one without history or principal updates).</summary>
    public bool IncludesStart { get; }

    public bool ShowsStartLocked => !IncludesStart;

    public bool HasHistory => !IsNew;

    public bool IsCurrencyLocked { get; }

    public bool CanDelete { get; }

    public bool ShowsDeleteBlocked { get; }

    public IReadOnlyList<string> CurrencyChoices { get; }

    public IReadOnlyList<InterestPeriodOption> InterestPeriodOptions { get; }

    public IReadOnlyList<LoanFrequencyOption> FrequencyOptions { get; }

    public bool IsMonthly => SelectedFrequency.Frequency == LoanFrequency.Monthly;

    public ObservableCollection<LoanHistoryRowViewModel> Segments { get; } = [];

    public ObservableCollection<LoanHistoryRowViewModel> Principals { get; } = [];

    [ObservableProperty] public partial string NameText { get; set; } = "";
    [ObservableProperty] public partial string CurrencyText { get; set; } = "";
    [ObservableProperty] public partial string InterestText { get; set; } = "";
    [ObservableProperty] public partial InterestPeriodOption SelectedInterestPeriod { get; set; } = null!; // set in the constructor
    [ObservableProperty] public partial string OriginalText { get; set; } = "";
    [ObservableProperty] public partial string TotalText { get; set; } = "";
    [ObservableProperty] public partial string NoteText { get; set; } = "";
    [ObservableProperty] public partial string PrincipalText { get; set; } = "";
    [ObservableProperty] public partial string AmountText { get; set; } = "";
    [ObservableProperty] public partial string CountText { get; set; } = "";
    [ObservableProperty] public partial LoanFrequencyOption SelectedFrequency { get; set; } = null!; // set in the constructor
    [ObservableProperty] public partial DateTime? NextDate { get; set; }
    [ObservableProperty] public partial string PaymentDayText { get; set; } = "";

    [ObservableProperty] public partial string? NameError { get; private set; }
    [ObservableProperty] public partial string? CurrencyError { get; private set; }
    [ObservableProperty] public partial string? InterestError { get; private set; }
    [ObservableProperty] public partial string? OriginalError { get; private set; }
    [ObservableProperty] public partial string? TotalError { get; private set; }
    [ObservableProperty] public partial string? PrincipalError { get; private set; }
    [ObservableProperty] public partial string? AmountError { get; private set; }
    [ObservableProperty] public partial string? CountError { get; private set; }
    [ObservableProperty] public partial string? NextDateError { get; private set; }
    [ObservableProperty] public partial string? PaymentDayError { get; private set; }
    [ObservableProperty] public partial string? SaveError { get; private set; }
    [ObservableProperty] public partial bool CanSave { get; private set; }
    [ObservableProperty] public partial bool ConfirmingDelete { get; private set; }
    [ObservableProperty] public partial bool ShowsDeleteButton { get; private set; }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName == nameof(SelectedFrequency))
        {
            OnPropertyChanged(nameof(IsMonthly));
        }

        if (e.PropertyName is nameof(NameText) or nameof(CurrencyText) or nameof(InterestText) or nameof(SelectedInterestPeriod)
            or nameof(OriginalText) or nameof(TotalText) or nameof(NoteText) or nameof(PrincipalText) or nameof(AmountText)
            or nameof(CountText) or nameof(SelectedFrequency) or nameof(NextDate) or nameof(PaymentDayText))
        {
            Update();
        }
    }

    partial void OnConfirmingDeleteChanged(bool value) => ShowsDeleteButton = CanDelete && !value;

    [RelayCommand]
    private void Save()
    {
        Update();
        if (!CanSave || _draft is not { } draft)
        {
            return;
        }

        try
        {
            if (_id is not { } id)
            {
                var newId = LoanId.New();
                _store.AddLoan(draft.ToLoan(newId), draft.ToStart(newId, _screen.Today));
            }
            else
            {
                var state = _store.LoadLoanState(id);
                var start = draft.IncludesStart && draft.StartDiffersFrom(state) ? draft.ToStart(id, state.StartDate) : null;
                _store.UpdateLoan(draft.ToLoan(id), start);
            }

            _screen.LoansChanged();
        }
        catch (LoanRefusedException refusal)
        {
            SaveError = LoanMessages.For(refusal);
        }
        catch (Exception error) when (error is InvalidOperationException or ArgumentException)
        {
            SaveError = Strings.Editor_SaveFailed;
        }
    }

    [RelayCommand]
    private void Cancel() => _screen.CloseLoanDialog();

    [RelayCommand]
    private void Delete() => ConfirmingDelete = true;

    [RelayCommand]
    private void CancelDelete() => ConfirmingDelete = false;

    [RelayCommand]
    private void ConfirmDelete()
    {
        if (_id is not { } id || !CanDelete)
        {
            return;
        }

        try
        {
            _store.DeleteLoan(id);
            _screen.LoansChanged();
        }
        catch (InvalidOperationException)
        {
            SaveError = Strings.Editor_DeleteFailed;
        }
    }

    private void DeleteRow(Action delete)
    {
        try
        {
            delete();
            RefreshHistory();
            _screen.Refresh();
        }
        catch (InvalidOperationException)
        {
            SaveError = Strings.Editor_DeleteFailed;
        }
    }

    private void RefreshHistory()
    {
        Segments.Clear();
        Principals.Clear();
        if (_id is not { } id)
        {
            return;
        }

        var state = _store.LoadLoanState(id);
        foreach (var segment in state.Segments)
        {
            var text = $"{DisplayText.Date(segment.Start)} · {segment.Count.ToString(CultureInfo.CurrentCulture)} × "
                + $"{DisplayText.AmountWithCurrency(segment.Amount)} · {DisplayText.LoanFrequency(segment.Frequency)} · {LoanMessages.Source(segment.Source)}";
            var deletable = segment.Source == SegmentSource.Change && segment == state.Segments[^1];
            Segments.Add(new LoanHistoryRowViewModel(text,
                deletable ? new RelayCommand(() => DeleteRow(() => _store.DeletePlanChange(segment.Id))) : null,
                DisplayText.Format(Strings.LoanEditor_DeleteRowLabel, text)));
        }

        foreach (var principal in state.Principals)
        {
            var text = $"{DisplayText.Date(principal.Date)} · {DisplayText.AmountWithCurrency(principal.Amount)} · {LoanMessages.Source(principal.Source)}";
            Principals.Add(new LoanHistoryRowViewModel(text,
                principal.IsDeletable ? new RelayCommand(() => DeleteRow(() => _store.DeletePrincipal(principal.Id))) : null,
                DisplayText.Format(Strings.LoanEditor_DeleteRowLabel, text)));
        }
    }

    private void Update()
    {
        if (!_ready)
        {
            return;
        }

        SaveError = null;
        var currency = CurrencyCatalog.Find(_currencies, CurrencyText)?.Currency;
        CurrencyError = currency is null ? Strings.Editor_CurrencyUnknown : null;
        var interest = InputNumber.ParseDecimal(InterestText, out var interestBad);
        var original = InputNumber.ParseDecimal(OriginalText, out var originalBad);
        var total = InputNumber.ParseInt(TotalText, out var totalBad);
        var principal = InputNumber.ParseDecimal(PrincipalText, out var principalBad);
        var amount = InputNumber.ParseDecimal(AmountText, out var amountBad);
        var count = InputNumber.ParseInt(CountText, out var countBad);
        var day = InputNumber.ParseInt(PaymentDayText, out var dayBad);

        var draft = new LoanDraft
        {
            Name = NameText,
            Currency = currency ?? CurrencyCatalog.DefaultFor([]),
            InterestRate = interest,
            InterestPeriod = SelectedInterestPeriod.Period,
            OriginalAmount = original,
            TotalInstalments = total,
            Note = NoteText,
            IncludesStart = IncludesStart,
            Principal = principal,
            Amount = amount,
            Count = count,
            Frequency = SelectedFrequency.Frequency,
            NextDate = NextDate is { } next ? DateOnly.FromDateTime(next) : null,
            PaymentDay = IsMonthly ? day : null,
            EarliestNextDate = IsNew ? _screen.Today : null,
        };
        var errors = draft.Validate(_store.Calendar);

        // A pristine new dialog shows no "required" errors until the user has typed something.
        var pristine = IsNew && NameText.Length == 0 && PrincipalText.Length == 0 && AmountText.Length == 0 && CountText.Length == 0
            && NextDate is null;
        string? ErrorOf(LoanField field, bool notANumber = false, string? text = null) =>
            notANumber ? InputNumber.ErrorFor(text, Strings.CardEditor_NotANumber)
            : errors.Where(e => e.Field == field && !(pristine && e.Problem == LoanProblem.Required)).Select(LoanMessages.For).FirstOrDefault();

        NameError = ErrorOf(LoanField.Name);
        InterestError = ErrorOf(LoanField.InterestRate, interestBad, InterestText);
        OriginalError = ErrorOf(LoanField.OriginalAmount, originalBad, OriginalText);
        TotalError = ErrorOf(LoanField.TotalInstalments, totalBad);
        PrincipalError = ErrorOf(LoanField.Principal, IncludesStart && principalBad, PrincipalText);
        AmountError = ErrorOf(LoanField.Amount, IncludesStart && amountBad, AmountText);
        CountError = ErrorOf(LoanField.Count, IncludesStart && countBad);
        NextDateError = ErrorOf(LoanField.Date);
        PaymentDayError = ErrorOf(LoanField.PaymentDay, IncludesStart && IsMonthly && dayBad);

        var anyInvalid = interestBad || originalBad || totalBad
            || (IncludesStart && (principalBad || amountBad || countBad || (IsMonthly && dayBad)));
        _draft = errors.Count == 0 && currency is not null && !anyInvalid ? draft : null;
        CanSave = _draft is not null;
    }

    private static string Text(decimal? value) => value?.ToString(CultureInfo.CurrentCulture) ?? "";

    private static string Text(int? value) => value?.ToString(CultureInfo.CurrentCulture) ?? "";
}
