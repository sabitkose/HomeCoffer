using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Data;
using HomeCoffer.Domain.Loans;
using HomeCoffer.Domain.Monetary;

namespace HomeCoffer.App.ViewModels;

/// <summary>
/// Update principal: amount (zero or more) and date (today suggested, not before the loan's start nor after today);
/// adds a manual principal record.
/// </summary>
public sealed partial class PrincipalEditorViewModel : ObservableObject
{
    private readonly BudgetStore _store;
    private readonly DebtsViewModel _screen;
    private readonly LoanState _state;
    private readonly Loan _loan;
    private readonly bool _ready;
    private decimal? _amount;

    public PrincipalEditorViewModel(BudgetStore store, DebtsViewModel screen, LoanId id)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _screen = screen ?? throw new ArgumentNullException(nameof(screen));
        _state = store.LoadLoanState(id);
        _loan = _state.Loan;
        Title = DisplayText.Format(Strings.PrincipalEditor_Title, _loan.Name);
        CurrentPrincipalText = DisplayText.AmountWithCurrency(_state.LatestPrincipal.Amount);
        Date = screen.Today.ToDateTime(TimeOnly.MinValue);
        _ready = true;
        Validate();
    }

    public string Title { get; }

    public string CurrentPrincipalText { get; }

    [ObservableProperty] public partial string AmountText { get; set; } = "";
    [ObservableProperty] public partial DateTime? Date { get; set; }
    [ObservableProperty] public partial string? AmountError { get; private set; }
    [ObservableProperty] public partial string? DateError { get; private set; }
    [ObservableProperty] public partial string? SaveError { get; private set; }
    [ObservableProperty] public partial bool CanSave { get; private set; }

    private DateOnly Day => Date is { } date ? DateOnly.FromDateTime(date) : _screen.Today;

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (_ready && e.PropertyName is nameof(AmountText) or nameof(Date))
        {
            Validate();
        }
    }

    [RelayCommand]
    private void Save()
    {
        if (!Validate() || _amount is not { } amount)
        {
            return;
        }

        try
        {
            _store.SetPrincipal(new PrincipalRecord(Guid.NewGuid(), _loan.Id, Day, new Money(amount, _loan.Currency), PrincipalSource.Manual));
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

    private bool Validate()
    {
        SaveError = null;
        _amount = InputNumber.ParseDecimal(AmountText, out var bad);
        AmountError = bad ? InputNumber.ErrorFor(AmountText, Strings.CardEditor_NotANumber)
            : _amount < 0 ? Strings.CardEditor_NotNegative
            : null;
        DateError = LoanMessages.DateError(_state, Day, _screen.Today);
        CanSave = !bad && _amount is not null && AmountError is null && DateError is null;
        return CanSave;
    }
}

/// <summary>
/// Prepay: amount and date, then shorten the term (new count) or lower the instalment (new amount), and the principal
/// after the payment (filled with current principal − amount until the user edits it). The count and amount follow the
/// date's defaults until the user edits them.
/// </summary>
public sealed partial class PrepaymentEditorViewModel : ObservableObject
{
    private readonly BudgetStore _store;
    private readonly DebtsViewModel _screen;
    private readonly LoanState _state;
    private readonly bool _ready;
    private bool _principalEdited;
    private bool _fillingPrincipal;
    private bool _countEdited;
    private bool _newAmountEdited;
    private bool _fillingDefaults;
    private PrepaymentDraft? _draft;

    public PrepaymentEditorViewModel(BudgetStore store, DebtsViewModel screen, LoanId id)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _screen = screen ?? throw new ArgumentNullException(nameof(screen));
        _state = store.LoadLoanState(id);
        Title = DisplayText.Format(Strings.PrepaymentEditor_Title, _state.Loan.Name);
        CurrentPrincipalText = DisplayText.AmountWithCurrency(_state.LatestPrincipal.Amount);
        ModeOptions = [new(PrepaymentMode.ShortenTerm, Strings.PrepaymentEditor_Shorten), new(PrepaymentMode.LowerInstalment, Strings.PrepaymentEditor_Lower)];
        SelectedMode = ModeOptions[0];
        Date = screen.Today.ToDateTime(TimeOnly.MinValue); // fills the date's defaults
        _ready = true;
        Validate();
    }

    public string Title { get; }

    public string CurrentPrincipalText { get; }

    public IReadOnlyList<PrepaymentModeOption> ModeOptions { get; }

    public bool IsShorten => SelectedMode.Mode == PrepaymentMode.ShortenTerm;

    public bool IsLower => !IsShorten;

    [ObservableProperty] public partial string AmountText { get; set; } = "";
    [ObservableProperty] public partial DateTime? Date { get; set; }
    [ObservableProperty] public partial PrepaymentModeOption SelectedMode { get; set; } = null!; // set in the constructor
    [ObservableProperty] public partial string CountText { get; set; } = "";
    [ObservableProperty] public partial string NewAmountText { get; set; } = "";
    [ObservableProperty] public partial string PrincipalText { get; set; } = "";
    [ObservableProperty] public partial string? FromText { get; private set; }
    [ObservableProperty] public partial string? AmountError { get; private set; }
    [ObservableProperty] public partial string? DateError { get; private set; }
    [ObservableProperty] public partial string? CountError { get; private set; }
    [ObservableProperty] public partial string? NewAmountError { get; private set; }
    [ObservableProperty] public partial string? PrincipalError { get; private set; }
    [ObservableProperty] public partial string? SaveError { get; private set; }
    [ObservableProperty] public partial bool CanSave { get; private set; }

    private DateOnly Day => Date is { } date ? DateOnly.FromDateTime(date) : _screen.Today;

    partial void OnAmountTextChanged(string value)
    {
        if (!_principalEdited && InputNumber.ParseDecimal(value, out var bad) is { } amount && !bad)
        {
            _fillingPrincipal = true;
            PrincipalText = Math.Max(0m, _state.LatestPrincipal.Amount.Amount - amount).ToString(CultureInfo.CurrentCulture);
            _fillingPrincipal = false;
        }
    }

    partial void OnPrincipalTextChanged(string value)
    {
        if (!_fillingPrincipal)
        {
            _principalEdited = true;
        }
    }

    partial void OnDateChanged(DateTime? value) => FillDefaults();

    partial void OnCountTextChanged(string value) => _countEdited |= !_fillingDefaults;

    partial void OnNewAmountTextChanged(string value) => _newAmountEdited |= !_fillingDefaults;

    /// <summary>The date's default count and amount, in the fields the user has not edited.</summary>
    private void FillDefaults()
    {
        var defaults = PrepaymentDraft.For(_state, Day, _store.Calendar);
        _fillingDefaults = true;
        if (!_countEdited)
        {
            CountText = defaults.Count?.ToString(CultureInfo.CurrentCulture) ?? "";
        }

        if (!_newAmountEdited)
        {
            NewAmountText = defaults.NewAmount?.ToString(CultureInfo.CurrentCulture) ?? "";
        }

        _fillingDefaults = false;
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName == nameof(SelectedMode))
        {
            OnPropertyChanged(nameof(IsShorten));
            OnPropertyChanged(nameof(IsLower));
        }

        if (_ready && e.PropertyName is nameof(AmountText) or nameof(Date) or nameof(SelectedMode) or nameof(CountText)
            or nameof(NewAmountText) or nameof(PrincipalText))
        {
            Validate();
        }
    }

    [RelayCommand]
    private void Save()
    {
        Validate();
        if (_draft is not { } draft)
        {
            return;
        }

        try
        {
            _store.Prepay(draft.ToPrepayment(_state, _screen.Today, _store.Calendar));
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

    private void Validate()
    {
        SaveError = null;
        var amount = InputNumber.ParseDecimal(AmountText, out var amountBad);
        var count = InputNumber.ParseInt(CountText, out var countBad);
        var newAmount = InputNumber.ParseDecimal(NewAmountText, out var newBad);
        var principal = InputNumber.ParseDecimal(PrincipalText, out var principalBad);
        var draft = new PrepaymentDraft
        {
            Amount = amount, Date = Day, Mode = SelectedMode.Mode, Count = count, NewAmount = newAmount, Principal = principal,
        };
        var errors = draft.Validate(_state, _screen.Today, _store.Calendar);
        var pristine = AmountText.Length == 0;
        string? ErrorOf(LoanField field, bool notANumber = false, string? text = null) =>
            notANumber ? InputNumber.ErrorFor(text, Strings.CardEditor_NotANumber)
            : errors.Where(e => e.Field == field && !(pristine && e.Problem == LoanProblem.Required)).Select(LoanMessages.For).FirstOrDefault();

        AmountError = ErrorOf(LoanField.Amount, amountBad, AmountText) ?? ErrorOf(LoanField.Loan);
        DateError = ErrorOf(LoanField.Date);
        CountError = IsShorten ? ErrorOf(LoanField.Count, countBad) : null;
        NewAmountError = IsLower ? ErrorOf(LoanField.NewAmount, newBad, NewAmountText) : null;
        PrincipalError = ErrorOf(LoanField.Principal, principalBad, PrincipalText);
        FromText = LoanPlan.FirstUnpaidAfter(_state, LoanPlan.Instalments(_state, _store.Calendar), Day) is { } next
            ? DisplayText.Format(Strings.PrepaymentEditor_FromInstalment, DisplayText.Date(next.Date))
            : null;

        var anyInvalid = amountBad || principalBad || (IsShorten && countBad) || (IsLower && newBad);
        _draft = errors.Count == 0 && !anyInvalid ? draft : null;
        CanSave = _draft is not null;
    }
}

/// <summary>Change instalment: from which planned instalment, the new amount and optionally a new remaining count.</summary>
public sealed partial class PlanChangeEditorViewModel : ObservableObject
{
    private readonly BudgetStore _store;
    private readonly DebtsViewModel _screen;
    private readonly LoanState _state;
    private readonly IReadOnlyList<Instalment> _instalments;
    private readonly bool _ready;
    private PlanChangeDraft? _draft;

    public PlanChangeEditorViewModel(BudgetStore store, DebtsViewModel screen, LoanId id)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _screen = screen ?? throw new ArgumentNullException(nameof(screen));
        _state = store.LoadLoanState(id);
        _instalments = LoanPlan.Instalments(_state, store.Calendar);
        Title = DisplayText.Format(Strings.PlanChangeEditor_Title, _state.Loan.Name);
        Options = LoanPlan.ChangeableFrom(_state, _instalments, screen.Today).Take(24)
            .Select(i => new InstalmentOption(i.Date, $"{DisplayText.Date(i.Date)} · {DisplayText.AmountWithCurrency(i.Amount)}"))
            .ToArray();
        HasNoOptions = Options.Count == 0;
        SelectedInstalment = Options.Count > 0 ? Options[0] : null;
        _ready = true;
        Validate();
    }

    public string Title { get; }

    public IReadOnlyList<InstalmentOption> Options { get; }

    public bool HasNoOptions { get; }

    [ObservableProperty] public partial InstalmentOption? SelectedInstalment { get; set; }
    [ObservableProperty] public partial string AmountText { get; set; } = "";
    [ObservableProperty] public partial string CountText { get; set; } = "";
    [ObservableProperty] public partial string DefaultCountText { get; private set; } = "";
    [ObservableProperty] public partial string? FromError { get; private set; }
    [ObservableProperty] public partial string? AmountError { get; private set; }
    [ObservableProperty] public partial string? CountError { get; private set; }
    [ObservableProperty] public partial string? SaveError { get; private set; }
    [ObservableProperty] public partial bool CanSave { get; private set; }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (_ready && e.PropertyName is nameof(SelectedInstalment) or nameof(AmountText) or nameof(CountText))
        {
            Validate();
        }
    }

    [RelayCommand]
    private void Save()
    {
        Validate();
        if (_draft is not { } draft)
        {
            return;
        }

        try
        {
            _store.ChangeInstalment(draft.ToSegment(_state, _store.Calendar));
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

    private void Validate()
    {
        SaveError = null;
        var amount = InputNumber.ParseDecimal(AmountText, out var amountBad);
        var count = InputNumber.ParseInt(CountText, out var countBad);
        var draft = new PlanChangeDraft { From = SelectedInstalment?.Date, Amount = amount, Count = count };
        var errors = draft.Validate(_state, _screen.Today, _store.Calendar);
        var pristine = AmountText.Length == 0;
        string? ErrorOf(LoanField field, bool notANumber = false, string? text = null) =>
            notANumber ? InputNumber.ErrorFor(text, Strings.CardEditor_NotANumber)
            : errors.Where(e => e.Field == field && !(pristine && e.Problem == LoanProblem.Required)).Select(LoanMessages.For).FirstOrDefault();

        FromError = HasNoOptions ? null : ErrorOf(LoanField.Date) ?? ErrorOf(LoanField.Loan);
        AmountError = ErrorOf(LoanField.Amount, amountBad, AmountText);
        CountError = ErrorOf(LoanField.Count, countBad);
        DefaultCountText = SelectedInstalment is { } from
            ? LoanPlan.CountFrom(_instalments, from.Date).ToString(CultureInfo.CurrentCulture)
            : "";

        _draft = errors.Count == 0 && !amountBad && !countBad ? draft : null;
        CanSave = _draft is not null;
    }
}

/// <summary>
/// Pay off the loan: amount (suggested: the current principal) and date (not before the loan's start nor after today);
/// the plan stops and the loan closes.
/// </summary>
public sealed partial class PayoffEditorViewModel : ObservableObject
{
    private readonly BudgetStore _store;
    private readonly DebtsViewModel _screen;
    private readonly LoanState _state;
    private readonly Loan _loan;
    private readonly bool _ready;
    private decimal? _amount;

    public PayoffEditorViewModel(BudgetStore store, DebtsViewModel screen, LoanId id)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _screen = screen ?? throw new ArgumentNullException(nameof(screen));
        _state = store.LoadLoanState(id);
        _loan = _state.Loan;
        Title = DisplayText.Format(Strings.PayoffEditor_Title, _loan.Name);
        CurrentPrincipalText = DisplayText.AmountWithCurrency(_state.LatestPrincipal.Amount);
        AmountText = _state.LatestPrincipal.Amount.Amount.ToString(CultureInfo.CurrentCulture);
        Date = screen.Today.ToDateTime(TimeOnly.MinValue);
        _ready = true;
        Validate();
    }

    public string Title { get; }

    public string CurrentPrincipalText { get; }

    [ObservableProperty] public partial string AmountText { get; set; } = "";
    [ObservableProperty] public partial DateTime? Date { get; set; }
    [ObservableProperty] public partial string? AmountError { get; private set; }
    [ObservableProperty] public partial string? DateError { get; private set; }
    [ObservableProperty] public partial string? SaveError { get; private set; }
    [ObservableProperty] public partial bool CanSave { get; private set; }

    private DateOnly Day => Date is { } date ? DateOnly.FromDateTime(date) : _screen.Today;

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (_ready && e.PropertyName is nameof(AmountText) or nameof(Date))
        {
            Validate();
        }
    }

    [RelayCommand]
    private void Save()
    {
        if (!Validate() || _amount is not { } amount)
        {
            return;
        }

        try
        {
            _store.PayOff(new LoanPayment(Guid.NewGuid(), _loan.Id, LoanPaymentKind.Payoff, Day, new Money(amount, _loan.Currency)));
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

    private bool Validate()
    {
        SaveError = null;
        _amount = InputNumber.ParseDecimal(AmountText, out var bad);
        AmountError = bad ? InputNumber.ErrorFor(AmountText, Strings.CardEditor_NotANumber)
            : _amount <= 0 ? Strings.CardEditor_Positive
            : null;
        DateError = LoanMessages.DateError(_state, Day, _screen.Today);
        CanSave = !bad && _amount is not null && AmountError is null && DateError is null;
        return CanSave;
    }
}
