using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Data;
using HomeCoffer.Domain.Family;

namespace HomeCoffer.App.ViewModels;

/// <summary>One family member in the list: its name can be changed; removing one that owns accounts asks first.</summary>
public sealed partial class FamilyRowViewModel : ObservableObject
{
    private readonly FamilyEditorViewModel _dialog;

    internal FamilyRowViewModel(FamilyEditorViewModel dialog, FamilyMemberId id, string name, int ownedAccounts)
    {
        _dialog = dialog;
        Id = id;
        Name = name;
        OwnedAccounts = ownedAccounts;
    }

    public FamilyMemberId Id { get; }

    /// <summary>Open (not closed) and closed accounts it owns; they become shared when it is removed.</summary>
    public int OwnedAccounts { get; }

    [ObservableProperty]
    public partial string Name { get; set; }

    [ObservableProperty]
    public partial bool ConfirmingRemove { get; private set; }

    public string RemoveLabel => DisplayText.Format(Strings.UnitsEditor_RemoveLabel, Name);

    public string OwnsAccountsText => DisplayText.Format(Strings.FamilyEditor_OwnsAccounts, Name.Trim(), OwnedAccounts);

    partial void OnNameChanged(string value)
    {
        OnPropertyChanged(nameof(RemoveLabel));
        OnPropertyChanged(nameof(OwnsAccountsText));
        _dialog.Validate();
    }

    [RelayCommand]
    private void Remove()
    {
        if (OwnedAccounts > 0)
        {
            ConfirmingRemove = true;
            return;
        }

        _dialog.RemoveRow(this);
    }

    [RelayCommand]
    private void ConfirmRemove() => _dialog.RemoveRow(this);

    [RelayCommand]
    private void CancelRemove() => ConfirmingRemove = false;
}

/// <summary>The household's family list on the settings screen: add, rename and remove members; nothing is stored until Save.</summary>
public sealed partial class FamilyEditorViewModel : ObservableObject
{
    private readonly BudgetStore _store;
    private readonly Action<bool> _close;
    private readonly IReadOnlyList<FamilyMember> _loaded;

    public FamilyEditorViewModel(BudgetStore store, Action<bool> close)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _close = close ?? throw new ArgumentNullException(nameof(close));
        var owned = store.LoadAssetStates().Where(s => s.Asset.Owner is not null).GroupBy(s => s.Asset.Owner!.Value)
            .ToDictionary(g => g.Key, g => g.Count());
        _loaded = store.LoadFamilyMembers();
        foreach (var member in _loaded)
        {
            Members.Add(new FamilyRowViewModel(this, member.Id, member.Name, owned.GetValueOrDefault(member.Id)));
        }

        Validate();
    }

    public ObservableCollection<FamilyRowViewModel> Members { get; } = [];

    /// <summary>True while the list differs from the stored one or a name is being typed.</summary>
    public bool HasEdits => AddText.Length > 0
        || !Members.Select(m => (m.Id, m.Name)).SequenceEqual(_loaded.Select(m => (m.Id, m.Name)));

    public bool HasNoMembers => Members.Count == 0;

    [ObservableProperty]
    public partial string AddText { get; set; } = "";

    [ObservableProperty]
    public partial string? ListError { get; private set; }

    [ObservableProperty]
    public partial string? SaveError { get; private set; }

    [ObservableProperty]
    public partial bool CanSave { get; private set; }

    [ObservableProperty]
    public partial bool CanAdd { get; private set; }

    partial void OnAddTextChanged(string value) => CanAdd = value.Trim().Length > 0;

    [RelayCommand]
    private void Add()
    {
        if (!CanAdd)
        {
            return;
        }

        Members.Add(new FamilyRowViewModel(this, FamilyMemberId.New(), AddText.Trim(), 0));
        AddText = "";
        OnPropertyChanged(nameof(HasNoMembers));
        Validate();
    }

    [RelayCommand]
    private void Save()
    {
        Validate();
        if (!CanSave)
        {
            return;
        }

        try
        {
            _store.SaveFamilyMembers(Members.Select(m => new FamilyMember(m.Id, m.Name)).ToArray(), _loaded);
            _close(true);
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException)
        {
            SaveError = Strings.Editor_SaveFailed;
        }
    }

    [RelayCommand]
    private void Cancel() => _close(false);

    internal void RemoveRow(FamilyRowViewModel row)
    {
        Members.Remove(row);
        OnPropertyChanged(nameof(HasNoMembers));
        Validate();
    }

    internal void Validate()
    {
        SaveError = null;
        ListError = FamilyRules.Problem(Members.Select(m => m.Name)) switch
        {
            FamilyListProblem.NameRequired => Strings.FamilyEditor_NameRequired,
            FamilyListProblem.NameTaken => Strings.FamilyEditor_NameTaken,
            _ => null,
        };
        CanSave = ListError is null;
    }
}
