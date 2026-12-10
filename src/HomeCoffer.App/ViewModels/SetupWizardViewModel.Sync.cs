using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.App.Setup;
using HomeCoffer.Domain.Family;
using HomeCoffer.Sync;
using HomeCoffer.Sync.Crypto;
using HomeCoffer.Sync.Folder;

namespace HomeCoffer.App.ViewModels;

/// <summary>A family member row in the wizard; added to the staging store when the wizard finishes.</summary>
public sealed partial class SetupMemberRowViewModel(SetupWizardViewModel wizard, FamilyMemberId id, string name) : ObservableObject
{
    public FamilyMemberId Id { get; } = id;

    [ObservableProperty]
    public partial string Name { get; set; } = name;

    public string RemoveLabel => DisplayText.Format(Strings.UnitsEditor_RemoveLabel, Name);

    public override string ToString() => Name;

    partial void OnNameChanged(string value) => OnPropertyChanged(nameof(RemoveLabel));

    [RelayCommand]
    private void Remove() => wizard.RemoveMember(this);
}

// Steps 6–8 (family, sync folder, recovery key) and the "join an existing family" path.
public sealed partial class SetupWizardViewModel
{
    private FamilyKey? _pendingKey;
    private string? _joinFolder;
    private FamilyKey? _joinKey;

    // Called from the constructor: the list tells the view when the "this computer belongs to" choice has anything to pick.
    private ObservableCollection<SetupMemberRowViewModel> CreateMembers()
    {
        var members = new ObservableCollection<SetupMemberRowViewModel>();
        members.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasMembers));
        return members;
    }

    /// <summary>Set before the <c>finished</c> callback runs: the device-local results (sync folder and key, this device's member).</summary>
    public SetupOutcome? Outcome { get; private set; }

    // ---- Join path ----

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StepText), nameof(CanJoin))]
    public partial bool Joining { get; private set; }

    /// <summary>
    /// Joining is offered on the first step until anything was written to the staging store (step 5 saves settings);
    /// a joining device must start from an empty database.
    /// </summary>
    public bool CanJoin => Step == SetupStep.Basics && !Joining && Debts is null;

    [RelayCommand]
    private void StartJoin()
    {
        if (CanJoin)
        {
            Joining = true;
            Go(SetupStep.JoinKey);
        }
    }

    // ---- Restore from a backup: the join steps with a file in place of the folder ----

    private byte[]? _backup;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StepTitle), nameof(IsFolderJoin))]
    public partial bool Restoring { get; private set; }

    public bool IsFolderJoin => !Restoring;

    [ObservableProperty]
    public partial bool HasBackupFile { get; private set; }

    [RelayCommand]
    private void StartRestore()
    {
        if (CanJoin)
        {
            Restoring = true;
            StartJoin();
        }
    }

    [RelayCommand]
    private async Task ChooseBackupAsync()
    {
        if (_sync.PickBackup is null)
        {
            return;
        }

        Error = null;
        try
        {
            if (await _sync.PickBackup() is { } file)
            {
                _backup = file;
                HasBackupFile = true;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Error = DisplayText.Format(Strings.Backup_FileUnreadable, e.Message);
        }
    }

    private bool TryRestore()
    {
        if (_backup is null)
        {
            return Fail(Strings.Backup_PickFirst);
        }

        switch (FamilyKey.TryParse(JoinKeyInput, out var key))
        {
            case RecoveryKeyResult.Ok:
                break;
            case RecoveryKeyResult.CheckFailed:
                return Fail(Strings.Sync_KeyCheckFailed);
            default:
                return Fail(Strings.Sync_KeyMalformed);
        }

        var result = BackupFile.Load(_sync.Staging, _backup, key!);
        if (result != OpenResult.Ok)
        {
            return Fail(result == OpenResult.NewerFormat ? Strings.Sync_NewerFormat : Strings.Backup_CannotOpen);
        }

        _joinKey = key;
        JoinMembers = _staging.LoadFamilyMembers();
        JoinMember = null;
        return true;
    }

    [ObservableProperty]
    public partial string? JoinFolderPath { get; private set; }

    [ObservableProperty]
    public partial string JoinKeyInput { get; set; } = string.Empty;

    /// <summary>The members of the family just joined; empty when none were entered.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasJoinMembers))]
    public partial IReadOnlyList<FamilyMember> JoinMembers { get; private set; } = [];

    public bool HasJoinMembers => JoinMembers.Count > 0;

    [ObservableProperty]
    public partial FamilyMember? JoinMember { get; set; }

    [RelayCommand]
    private async Task ChooseJoinFolderAsync()
    {
        if (await _sync.PickFolder() is not { } path)
        {
            return;
        }

        Error = null;
        try
        {
            if (!FolderSync.HasFamily(new DirectorySyncFolder(path)))
            {
                Error = Strings.Sync_NoFamily;
                return;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Error = DisplayText.Format(Strings.Sync_FolderUnreadable, e.Message);
            return;
        }

        JoinFolderPath = path;
    }

    /// <summary>Loads the family in the chosen folder into the staging store (it is empty: joining is only offered before anything is written).</summary>
    private bool TryJoin()
    {
        if (JoinFolderPath is null)
        {
            return Fail(Strings.Setup_PickJoinFolder);
        }

        switch (FamilyKey.TryParse(JoinKeyInput, out var key))
        {
            case RecoveryKeyResult.Ok:
                break;
            case RecoveryKeyResult.CheckFailed:
                return Fail(Strings.Sync_KeyCheckFailed);
            default:
                return Fail(Strings.Sync_KeyMalformed);
        }

        JoinResult result;
        try
        {
            result = new FolderSync(_sync.Staging, new DirectorySyncFolder(JoinFolderPath), key!, _time).Join(out _);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return Fail(DisplayText.Format(Strings.Sync_FolderUnreadable, e.Message));
        }

        switch (result)
        {
            case JoinResult.Joined:
                _joinFolder = JoinFolderPath;
                _joinKey = key;
                JoinMembers = _staging.LoadFamilyMembers();
                JoinMember = null;
                return true;
            case JoinResult.WrongKey:
                return Fail(Strings.Sync_WrongKey);
            case JoinResult.NewerFormat:
                return Fail(Strings.Sync_NewerFormat);
            case JoinResult.DatabaseNotEmpty:
                return Fail(Strings.Sync_DatabaseNotEmpty);
            default:
                return Fail(Strings.Sync_NoFamily);
        }
    }

    // ---- Step 6: family members ----

    public ObservableCollection<SetupMemberRowViewModel> Members { get; }

    public bool HasMembers => Members.Count > 0;

    [ObservableProperty]
    public partial string AddMemberText { get; set; } = string.Empty;

    /// <summary>The member this device belongs to; saved on this device only.</summary>
    [ObservableProperty]
    public partial SetupMemberRowViewModel? ThisDevice { get; set; }

    [RelayCommand]
    private void AddMember()
    {
        var name = AddMemberText.Trim();
        if (name.Length == 0)
        {
            return;
        }

        Members.Add(new SetupMemberRowViewModel(this, FamilyMemberId.New(), name));
        AddMemberText = string.Empty;
        ThisDevice ??= Members[0];
        Error = null;
    }

    internal void RemoveMember(SetupMemberRowViewModel row)
    {
        Members.Remove(row);
        if (ThisDevice == row)
        {
            ThisDevice = Members.FirstOrDefault();
        }
    }

    private bool ValidateMembers()
    {
        if (AddMemberText.Trim().Length > 0)
        {
            AddMember(); // a typed but not yet added name counts
        }

        return FamilyRules.Problem(Members.Select(m => m.Name)) switch
        {
            FamilyListProblem.NameRequired => Fail(Strings.FamilyEditor_NameRequired),
            FamilyListProblem.NameTaken => Fail(Strings.FamilyEditor_NameTaken),
            _ => true,
        };
    }

    // ---- Step 7: sync folder ----

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLast), nameof(HasFolder))]
    public partial string? Folder { get; private set; }

    public bool HasFolder => Folder is not null;

    [RelayCommand]
    private async Task ChooseFolderAsync()
    {
        if (await _sync.PickFolder() is not { } path)
        {
            return;
        }

        Error = null;
        try
        {
            if (FolderSync.HasFamily(new DirectorySyncFolder(path)))
            {
                Error = Strings.Setup_FolderHasFamily;
                return;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Error = DisplayText.Format(Strings.Sync_FolderUnreadable, e.Message);
            return;
        }

        Folder = path;
    }

    // ---- Step 8: recovery key ----

    [ObservableProperty]
    public partial string? RecoveryKey { get; private set; }

    [ObservableProperty]
    public partial string ConfirmText { get; set; } = string.Empty;

    private bool ConfirmedKey()
    {
        var typed = new string(ConfirmText.Where(char.IsLetterOrDigit).ToArray());
        var expected = _pendingKey!.LastRecoveryGroup().Replace("-", string.Empty, StringComparison.Ordinal);
        if (string.Equals(typed, expected, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        Error = Strings.Sync_ConfirmWrong;
        return false;
    }
}
