using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Data;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Periods;
using HomeCoffer.Domain.Scheduling;
using HomeCoffer.Domain.Tracking;

namespace HomeCoffer.App.ViewModels;

/// <summary>
/// The item dialog: adds or edits an item, optionally creating its group, and deletes items that were never
/// realized. Every input change re-validates the form through <see cref="ItemDraft"/>.
/// </summary>
public sealed partial class ItemEditorViewModel : ObservableObject
{
    private static readonly HashSet<string> Inputs = new(StringComparer.Ordinal)
    {
        nameof(Name), nameof(SelectedKind), nameof(CurrencyText), nameof(SelectedGroup), nameof(NewGroupName),
        nameof(SelectedParent), nameof(SelectedFrequency), nameof(AmountText), nameof(SelectedStartMonth), nameof(StartYear),
        nameof(StartDate), nameof(SelectedDue), nameof(DueDayText), nameof(DueDate), nameof(SelectedEnd), nameof(EndDate),
        nameof(EndCountText),
    };

    private readonly BudgetStore _store;
    private readonly PaymentTrackingViewModel _screen;
    private readonly ItemId? _itemId;
    private readonly IReadOnlyList<Group> _groups;
    private readonly IReadOnlyList<CurrencyOption> _currencies;
    private Currency _currency;
    private ItemDraft? _draft;
    private bool _nameTouched;
    private bool _ready;

    private ItemEditorViewModel(BudgetStore store, PaymentTrackingViewModel screen, ItemId? itemId, ItemDraft draft, bool hasRealizedCells)
    {
        _store = store;
        _screen = screen;
        _itemId = itemId;
        _groups = store.LoadGroups();
        _currencies = CurrencyCatalog.Options(store.LoadItems().Select(i => i.Currency));
        _currency = draft.Currency;

        IsNew = itemId is null;
        Title = IsNew ? Strings.Editor_NewTitle : DisplayText.Format(Strings.Editor_EditTitle, draft.Name);
        IsLocked = ItemRules.KindAndCurrencyLocked(hasRealizedCells);
        CanDelete = !IsNew && ItemRules.CanDelete(hasRealizedCells);
        ShowsDeleteBlocked = !IsNew && !CanDelete;
        ShowsDeleteButton = CanDelete;
        CurrencyChoices = _currencies.Select(c => c.Display).ToArray();
        KindOptions = [new(ItemKind.Income, Strings.Kind_Income), new(ItemKind.Expense, Strings.Kind_Expense)];
        FrequencyOptions = Enum.GetValues<Frequency>().Select(f => new FrequencyOption(f, DisplayText.Frequency(f))).ToArray();
        MonthOptions = Enumerable.Range(1, 12)
            .Select(m => new MonthOption(m, CultureInfo.CurrentCulture.DateTimeFormat.GetMonthName(m)))
            .ToArray();
        EndOptions =
        [
            new(EndKind.Never, Strings.End_Never),
            new(EndKind.OnDate, Strings.End_OnDate),
            new(EndKind.AfterOccurrences, Strings.End_AfterOccurrences),
        ];

        Name = draft.Name;
        SelectedKind = KindOptions.Single(o => o.Kind == draft.Kind);
        CurrencyText = _currencies.FirstOrDefault(c => c.Currency == draft.Currency)?.Display ?? draft.Currency.Code;
        SelectedFrequency = FrequencyOptions.Single(o => o.Frequency == draft.Frequency);
        AmountText = draft.PlannedAmount?.ToString(CultureInfo.CurrentCulture) ?? "";
        SelectedStartMonth = MonthOptions[draft.StartMonth.Month - 1];
        StartYear = draft.StartMonth.Year;
        StartDate = draft.StartDate.ToDateTime(TimeOnly.MinValue);
        DueDayText = draft.DueDay?.ToString(CultureInfo.CurrentCulture) ?? "";
        DueDate = draft.DueDate?.ToDateTime(TimeOnly.MinValue);
        SelectedEnd = EndOptions.Single(o => o.Kind == draft.End);
        EndDate = draft.EndDate?.ToDateTime(TimeOnly.MinValue);
        EndCountText = draft.EndCount?.ToString(CultureInfo.CurrentCulture) ?? "";
        RebuildGroupOptions(draft.Group is { } g ? new GroupOption(g, "", IsNew: false) : null);
        RebuildDueOptions(draft.Due);

        _ready = true;
        Update();
    }

    public string Title { get; }

    public bool IsNew { get; }

    /// <summary>Kind and currency cannot change: the item has realized cells.</summary>
    public bool IsLocked { get; }

    public bool CanDelete { get; }

    public bool ShowsDeleteBlocked { get; }

    public IReadOnlyList<KindOption> KindOptions { get; }

    public IReadOnlyList<string> CurrencyChoices { get; }

    public IReadOnlyList<FrequencyOption> FrequencyOptions { get; }

    public IReadOnlyList<MonthOption> MonthOptions { get; }

    public IReadOnlyList<EndOption> EndOptions { get; }

    [ObservableProperty]
    public partial IReadOnlyList<GroupOption> GroupOptions { get; private set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<GroupOption> ParentOptions { get; private set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<DueOption> DueOptions { get; private set; } = [];

    [ObservableProperty]
    public partial string Name { get; set; } = "";

    [ObservableProperty]
    public partial KindOption SelectedKind { get; set; } = null!; // set in the constructor

    [ObservableProperty]
    public partial string CurrencyText { get; set; } = "";

    [ObservableProperty]
    public partial GroupOption SelectedGroup { get; set; } = null!; // set in the constructor

    [ObservableProperty]
    public partial string NewGroupName { get; set; } = "";

    [ObservableProperty]
    public partial GroupOption? SelectedParent { get; set; }

    [ObservableProperty]
    public partial FrequencyOption SelectedFrequency { get; set; } = null!; // set in the constructor

    [ObservableProperty]
    public partial string AmountText { get; set; } = "";

    [ObservableProperty]
    public partial MonthOption SelectedStartMonth { get; set; } = null!; // set in the constructor

    [ObservableProperty]
    public partial decimal? StartYear { get; set; }

    [ObservableProperty]
    public partial DateTime? StartDate { get; set; }

    [ObservableProperty]
    public partial DueOption? SelectedDue { get; set; }

    [ObservableProperty]
    public partial string DueDayText { get; set; } = "";

    [ObservableProperty]
    public partial DateTime? DueDate { get; set; }

    [ObservableProperty]
    public partial EndOption SelectedEnd { get; set; } = null!; // set in the constructor

    [ObservableProperty]
    public partial DateTime? EndDate { get; set; }

    [ObservableProperty]
    public partial string EndCountText { get; set; } = "";

    [ObservableProperty]
    public partial bool ConfirmingDelete { get; private set; }

    [ObservableProperty]
    public partial bool ShowsDeleteButton { get; private set; }

    [ObservableProperty]
    public partial bool ShowsNewGroup { get; private set; }

    [ObservableProperty]
    public partial bool ShowsStartMonth { get; private set; }

    [ObservableProperty]
    public partial bool ShowsStartDate { get; private set; }

    [ObservableProperty]
    public partial bool ShowsDue { get; private set; }

    [ObservableProperty]
    public partial bool ShowsDueDay { get; private set; }

    [ObservableProperty]
    public partial bool ShowsDueDate { get; private set; }

    [ObservableProperty]
    public partial bool ShowsEnd { get; private set; }

    [ObservableProperty]
    public partial bool ShowsEndDate { get; private set; }

    [ObservableProperty]
    public partial bool ShowsEndCount { get; private set; }

    [ObservableProperty]
    public partial string? NameError { get; private set; }

    [ObservableProperty]
    public partial string? CurrencyError { get; private set; }

    [ObservableProperty]
    public partial string? GroupError { get; private set; }

    [ObservableProperty]
    public partial string? AmountError { get; private set; }

    [ObservableProperty]
    public partial string? StartError { get; private set; }

    [ObservableProperty]
    public partial string? DueError { get; private set; }

    [ObservableProperty]
    public partial string? EndError { get; private set; }

    [ObservableProperty]
    public partial string? SaveError { get; private set; }

    [ObservableProperty]
    public partial bool CanSave { get; private set; }

    internal static ItemEditorViewModel ForNew(BudgetStore store, PaymentTrackingViewModel screen, ItemKind kind)
    {
        var currency = CurrencyCatalog.DefaultFor(store.LoadItems().Select(i => i.Currency));
        return new ItemEditorViewModel(store, screen, null, ItemDraft.New(kind, currency, screen.Today, store.Calendar), hasRealizedCells: false);
    }

    internal static ItemEditorViewModel ForExisting(BudgetStore store, PaymentTrackingViewModel screen, ItemId id) =>
        new(store, screen, id, ItemDraft.FromItem(store.LoadItem(id), store.Calendar), store.HasRealizedCells(id));

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (!_ready || e.PropertyName is not { } name || !Inputs.Contains(name))
        {
            return;
        }

        _ready = false; // list rebuilds below change selections; validate once at the end
        try
        {
            _nameTouched |= name == nameof(Name);
            if (name == nameof(SelectedFrequency))
            {
                RebuildDueOptions(SelectedDue?.Kind ?? DueKind.None);
            }

            if (name is nameof(SelectedKind) or nameof(CurrencyText))
            {
                _currency = CurrencyCatalog.Find(_currencies, CurrencyText)?.Currency ?? _currency;
                RebuildGroupOptions(SelectedGroup);
            }
        }
        finally
        {
            _ready = true;
        }

        Update();
    }

    // Two-way bound combo boxes can write null back (items replaced, dialog torn down); keep the previous choice.
    partial void OnSelectedKindChanged(KindOption oldValue, KindOption newValue)
    {
        if (newValue is null && oldValue is not null)
        {
            SelectedKind = oldValue;
        }
    }

    partial void OnSelectedFrequencyChanged(FrequencyOption oldValue, FrequencyOption newValue)
    {
        if (newValue is null && oldValue is not null)
        {
            SelectedFrequency = oldValue;
        }
    }

    partial void OnSelectedStartMonthChanged(MonthOption oldValue, MonthOption newValue)
    {
        if (newValue is null && oldValue is not null)
        {
            SelectedStartMonth = oldValue;
        }
    }

    partial void OnSelectedEndChanged(EndOption oldValue, EndOption newValue)
    {
        if (newValue is null && oldValue is not null)
        {
            SelectedEnd = oldValue;
        }
    }

    partial void OnSelectedGroupChanged(GroupOption oldValue, GroupOption newValue)
    {
        if (newValue is null && GroupOptions.Count > 0)
        {
            SelectedGroup = GroupOptions[0]; // "No group"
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
            if (SelectedGroup is { IsNew: true })
            {
                var group = new Group(GroupId.New(), NewGroupName.Trim(), draft.Kind, draft.Currency, SelectedParent?.Id);
                _store.AddGroup(group);
                draft = draft with { Group = group.Id };
            }

            var id = _itemId ?? ItemId.New();
            var item = draft.ToItem(id, _store.Calendar);
            if (_itemId is null)
            {
                _store.AddItem(item);
            }
            else
            {
                _store.UpdateItem(item);
            }

            _screen.ItemSaved(id);
        }
        catch (InvalidOperationException)
        {
            SaveError = Strings.Editor_SaveFailed;
        }
    }

    [RelayCommand]
    private void Cancel() => _screen.CloseEditor();

    [RelayCommand]
    private void Delete() => ConfirmingDelete = true;

    [RelayCommand]
    private void CancelDelete() => ConfirmingDelete = false;

    [RelayCommand]
    private void ConfirmDelete()
    {
        if (_itemId is not { } id || !CanDelete)
        {
            return;
        }

        try
        {
            _store.DeleteItem(id);
            _screen.ItemDeleted();
        }
        catch (InvalidOperationException)
        {
            SaveError = Strings.Editor_DeleteFailed;
        }
    }

    /// <summary>Recomputes visible fields, errors and the draft from the current inputs.</summary>
    private void Update()
    {
        if (!_ready)
        {
            return;
        }

        SaveError = null;
        var frequency = SelectedFrequency.Frequency;
        var oneTime = frequency == Frequency.OneTime;
        var dayBased = frequency is Frequency.Weekly or Frequency.Biweekly;
        var due = SelectedDue?.Kind ?? DueKind.None;
        ShowsStartMonth = !dayBased;
        ShowsStartDate = dayBased;
        ShowsDue = !dayBased;
        ShowsDueDay = !dayBased && !oneTime && due == DueKind.DayOfMonth;
        ShowsDueDate = oneTime && due == DueKind.Date;
        ShowsEnd = !oneTime;
        ShowsEndDate = ShowsEnd && SelectedEnd.Kind == EndKind.OnDate;
        ShowsEndCount = ShowsEnd && SelectedEnd.Kind == EndKind.AfterOccurrences;
        ShowsNewGroup = SelectedGroup is { IsNew: true };

        CurrencyError = CurrencyCatalog.Find(_currencies, CurrencyText) is null ? Strings.Editor_CurrencyUnknown : null;
        var amount = ParseDecimal(AmountText, out var amountInvalid);
        var dueDay = ParseInt(DueDayText, out var dueDayInvalid);
        var endCount = ParseInt(EndCountText, out var endCountInvalid);
        StartError = (dayBased ? StartDate is null : StartYear is null) ? Strings.Editor_StartRequired : null;

        var draft = new ItemDraft
        {
            Name = Name,
            Kind = SelectedKind.Kind,
            Currency = _currency,
            Group = SelectedGroup is { IsNew: false, Id: { } groupId } ? groupId : null,
            Frequency = frequency,
            PlannedAmount = amount,
            StartMonth = new BudgetMonth(StartYear is { } year ? (int)Math.Clamp(year, 1, 9999) : _screen.Today.Year, SelectedStartMonth.Month),
            StartDate = StartDate is { } start ? DateOnly.FromDateTime(start) : _screen.Today,
            Due = due,
            DueDay = dueDay,
            DueDate = DueDate is { } dueDate ? DateOnly.FromDateTime(dueDate) : null,
            End = SelectedEnd.Kind,
            EndDate = EndDate is { } endDate ? DateOnly.FromDateTime(endDate) : null,
            EndCount = endCount,
        };
        var errors = draft.Validate(_store.Calendar);
        string? ErrorOf(DraftField field) => errors.Where(e => e.Field == field).Select(Message).FirstOrDefault();

        NameError = _nameTouched || !IsNew ? ErrorOf(DraftField.Name) : null;
        AmountError = amountInvalid ? Strings.Editor_InvalidNumber : ErrorOf(DraftField.PlannedAmount);
        DueError = dueDayInvalid && ShowsDueDay ? Strings.Editor_InvalidNumber : ErrorOf(DraftField.Due);
        EndError = endCountInvalid && ShowsEndCount ? Strings.Editor_InvalidNumber : ErrorOf(DraftField.End);
        GroupError = !ShowsNewGroup ? null
            : string.IsNullOrWhiteSpace(NewGroupName) ? Strings.Editor_GroupNameRequired
            : ItemRules.IsGroupNameTaken(NewGroupName, SelectedKind.Kind, SelectedParent?.Id, _groups) ? Strings.Editor_GroupNameTaken
            : null;

        _draft = draft;
        CanSave = errors.Count == 0 && CurrencyError is null && StartError is null && GroupError is null && !amountInvalid
            && !(dueDayInvalid && ShowsDueDay) && !(endCountInvalid && ShowsEndCount);
    }

    /// <summary>Groups that fit the current kind and currency; keeps the selection when it still fits.</summary>
    private void RebuildGroupOptions(GroupOption? current)
    {
        var byId = _groups.ToDictionary(g => g.Id);
        var compatible = ItemRules.CompatibleGroups(SelectedKind.Kind, _currency, _groups)
            .Select(g => new GroupOption(g.Id, PathOf(g, byId), IsNew: false))
            .OrderBy(o => o.Label, StringComparer.CurrentCulture)
            .ToArray();
        var none = new GroupOption(null, Strings.Editor_NoGroup, IsNew: false);
        GroupOptions = [none, .. compatible, new GroupOption(null, Strings.Editor_NewGroup, IsNew: true)];
        SelectedGroup = GroupOptions.FirstOrDefault(o => o.SameChoice(current)) ?? none;

        var previousParent = SelectedParent;
        ParentOptions = [new GroupOption(null, Strings.Editor_NoParent, IsNew: false), .. compatible];
        SelectedParent = ParentOptions.FirstOrDefault(o => o.SameChoice(previousParent)) ?? ParentOptions[0];
    }

    private void RebuildDueOptions(DueKind preferred)
    {
        DueOption[] options = SelectedFrequency.Frequency switch
        {
            Frequency.OneTime => [new(DueKind.None, Strings.Due_None), new(DueKind.Date, Strings.Due_Date)],
            Frequency.Weekly or Frequency.Biweekly => [new(DueKind.None, Strings.Due_None)],
            _ => [new(DueKind.None, Strings.Due_None), new(DueKind.DayOfMonth, Strings.Due_Day)],
        };
        DueOptions = options;
        SelectedDue = options.FirstOrDefault(o => o.Kind == preferred) ?? options[0];
    }

    private static string PathOf(Group group, Dictionary<GroupId, Group> byId)
    {
        var names = new List<string> { group.Name };
        for (var current = group; current.Parent is { } parent && byId.TryGetValue(parent, out var next); current = next)
        {
            names.Insert(0, next.Name);
        }

        return string.Join(" › ", names);
    }

    private static string Message(DraftError error) => (error.Field, error.Problem) switch
    {
        (DraftField.Name, _) => Strings.Editor_NameRequired,
        (DraftField.PlannedAmount, _) => Strings.Editor_AmountPositive,
        (DraftField.Due, DraftProblem.Required) => Strings.Editor_DueRequired,
        (DraftField.Due, DraftProblem.OutOfRange) => Strings.Editor_DueDayRange,
        (DraftField.Due, _) => Strings.Editor_DueOutsideMonth,
        (DraftField.End, DraftProblem.Required) => Strings.Editor_EndRequired,
        (DraftField.End, DraftProblem.BeforeStart) => Strings.Editor_EndBeforeStart,
        _ => Strings.Editor_EndCountPositive,
    };

    private static decimal? ParseDecimal(string text, out bool invalid)
    {
        invalid = false;
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        if (decimal.TryParse(text, NumberStyles.Number, CultureInfo.CurrentCulture, out var value))
        {
            return value;
        }

        invalid = true;
        return null;
    }

    private static int? ParseInt(string text, out bool invalid)
    {
        invalid = false;
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        if (int.TryParse(text, NumberStyles.Integer, CultureInfo.CurrentCulture, out var value))
        {
            return value;
        }

        invalid = true;
        return null;
    }
}
