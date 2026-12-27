using HomeCoffer.App.Setup;
using HomeCoffer.App.ViewModels;
using HomeCoffer.Data;
using HomeCoffer.Domain.Family;
using HomeCoffer.Platform.Secrets;
using HomeCoffer.Sync;
using HomeCoffer.Sync.Crypto;
using HomeCoffer.Sync.Folder;

namespace HomeCoffer.App.Tests;

public sealed class SetupSyncTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "hc-setupsync-" + Guid.NewGuid().ToString("N"));
    private readonly BudgetDatabase _staging = BudgetDatabase.OpenInMemory();
    private readonly SetupClock _clock = new();
    private readonly SetupWizardViewModel _wizard;
    private string? _picked;
    private byte[]? _backup;
    private int _finished;

    public SetupSyncTests()
    {
        Directory.CreateDirectory(_dir);
        _wizard = new SetupWizardViewModel(new BudgetStore(_staging, _clock), _clock, null, "en", _ => { }, () => _finished++,
            new SetupSyncHost(_staging, () => Task.FromResult(_picked), () => Task.FromResult(_backup)));
    }

    public void Dispose()
    {
        _staging.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    private string NewFolder(string name) => Directory.CreateDirectory(Path.Combine(_dir, name)).FullName;

    private void GoTo(SetupStep step)
    {
        while (_wizard.Step < step)
        {
            var before = _wizard.Step;
            _wizard.NextCommand.Execute(null);
            Assert.NotEqual(before, _wizard.Step);
        }
    }

    [Fact]
    public async Task A_backup_file_and_its_key_set_up_a_new_device_without_sync()
    {
        var key = FamilyKey.Generate();
        using (var source = BudgetDatabase.OpenInMemory())
        {
            new BudgetStore(source, _clock).SaveFamilyMembers([new FamilyMember(FamilyMemberId.New(), "Anne")]);
            _backup = BackupFile.Create(source, key);
        }

        _wizard.StartRestoreCommand.Execute(null);
        await _wizard.ChooseBackupCommand.ExecuteAsync(null);
        _wizard.JoinKeyInput = FamilyKey.Generate().ToRecoveryKey();
        _wizard.NextCommand.Execute(null);
        Assert.Equal(SetupStep.JoinKey, _wizard.Step);
        Assert.NotNull(_wizard.Error);

        _wizard.JoinKeyInput = key.ToRecoveryKey();
        _wizard.NextCommand.Execute(null);
        _wizard.JoinMember = Assert.Single(_wizard.JoinMembers);
        _wizard.FinishCommand.Execute(null);

        Assert.Equal(1, _finished);
        Assert.Null(_wizard.Outcome!.Sync);
        Assert.Equal(key.ToRecoveryKey(), _wizard.Outcome.BackupKey!.ToRecoveryKey());
    }

    [Fact]
    public void Members_and_this_device_s_member_go_to_the_family_and_the_outcome()
    {
        GoTo(SetupStep.Members);
        _wizard.AddMemberText = "Anne";
        _wizard.AddMemberCommand.Execute(null);
        _wizard.AddMemberText = "Ali";
        _wizard.AddMemberCommand.Execute(null);
        _wizard.ThisDevice = _wizard.Members[1];
        GoTo(SetupStep.SyncFolder);
        Assert.True(_wizard.IsLast);
        _wizard.FinishCommand.Execute(null);

        Assert.Equal(1, _finished);
        var members = new BudgetStore(_staging, _clock).LoadFamilyMembers();
        Assert.Equal(["Anne", "Ali"], members.Select(m => m.Name));
        Assert.Null(_wizard.Outcome!.Sync);
        Assert.Equal(members[1].Id, _wizard.Outcome.DeviceMember);
    }

    [Fact]
    public async Task A_finish_that_fails_on_the_folder_writes_nothing_twice()
    {
        var folder = NewFolder("gone");
        GoTo(SetupStep.Members);
        _wizard.AddMemberText = "Anne";
        _wizard.AddMemberCommand.Execute(null);
        GoTo(SetupStep.SyncFolder);
        _picked = folder;
        await _wizard.ChooseFolderCommand.ExecuteAsync(null);
        GoTo(SetupStep.RecoveryKey);
        _wizard.ConfirmText = _wizard.RecoveryKey![(_wizard.RecoveryKey!.LastIndexOf('-') + 1)..];
        Directory.Delete(folder, recursive: true);
        File.WriteAllText(folder, "not a folder");

        _wizard.FinishCommand.Execute(null);

        Assert.Equal(0, _finished);
        Assert.NotNull(_wizard.Error);
        Assert.Empty(new BudgetStore(_staging, _clock).LoadFamilyMembers());

        File.Delete(folder);
        Directory.CreateDirectory(folder);
        _wizard.FinishCommand.Execute(null);

        Assert.Equal(1, _finished);
        Assert.Single(new BudgetStore(_staging, _clock).LoadFamilyMembers());
    }

    [Fact]
    public void Two_members_with_the_same_name_stop_the_members_step()
    {
        GoTo(SetupStep.Members);
        _wizard.AddMemberText = "Anne";
        _wizard.AddMemberCommand.Execute(null);
        _wizard.AddMemberText = "anne";
        _wizard.NextCommand.Execute(null);

        Assert.Equal(SetupStep.Members, _wizard.Step);
        Assert.NotNull(_wizard.Error);
    }

    [Fact]
    public async Task A_chosen_folder_needs_the_last_key_group_before_the_wizard_finishes()
    {
        var folder = NewFolder("shared");
        GoTo(SetupStep.SyncFolder);
        _picked = folder;
        await _wizard.ChooseFolderCommand.ExecuteAsync(null);
        Assert.False(_wizard.IsLast);
        _wizard.NextCommand.Execute(null);

        Assert.Equal(SetupStep.RecoveryKey, _wizard.Step);
        Assert.NotNull(_wizard.RecoveryKey);
        Assert.False(_wizard.CanSkip);
        _wizard.ConfirmText = "WRONG";
        _wizard.FinishCommand.Execute(null);
        Assert.Equal(0, _finished);
        Assert.NotNull(_wizard.Error);

        _wizard.ConfirmText = _wizard.RecoveryKey![(_wizard.RecoveryKey!.LastIndexOf('-') + 1)..].ToLowerInvariant();
        _wizard.FinishCommand.Execute(null);

        Assert.Equal(1, _finished);
        Assert.True(FolderSync.HasFamily(new DirectorySyncFolder(folder)));
        Assert.Equal(folder, _wizard.Outcome!.Sync!.FolderPath);
        Assert.Equal(_wizard.RecoveryKey, _wizard.Outcome.Sync.Key.ToRecoveryKey());
    }

    [Fact]
    public async Task A_folder_that_already_holds_a_family_is_refused_when_creating()
    {
        var folder = NewFolder("shared");
        FolderSync.CreateFamily(new DirectorySyncFolder(folder), FamilyKey.Generate(), _clock);
        GoTo(SetupStep.SyncFolder);
        _picked = folder;
        await _wizard.ChooseFolderCommand.ExecuteAsync(null);

        Assert.False(_wizard.HasFolder);
        Assert.NotNull(_wizard.Error);
    }

    [Fact]
    public async Task Joining_loads_the_family_and_remembers_this_device_s_member()
    {
        var folder = NewFolder("shared");
        var key = FamilyKey.Generate();
        var anne = new FamilyMember(FamilyMemberId.New(), "Anne");
        using (var source = BudgetDatabase.OpenInMemory())
        {
            var store = new BudgetStore(source, _clock);
            store.SaveCountry("TR");
            store.SaveFamilyMembers([anne]);
            FolderSync.CreateFamily(new DirectorySyncFolder(folder), key, _clock);
            new FolderSync(source, new DirectorySyncFolder(folder), key, _clock).Sync();
        }

        Assert.True(_wizard.CanJoin);
        _wizard.StartJoinCommand.Execute(null);
        Assert.Equal(SetupStep.JoinKey, _wizard.Step);
        _picked = folder;
        await _wizard.ChooseJoinFolderCommand.ExecuteAsync(null);

        _wizard.JoinKeyInput = FamilyKey.Generate().ToRecoveryKey();
        _wizard.NextCommand.Execute(null);
        Assert.Equal(SetupStep.JoinKey, _wizard.Step);
        Assert.NotNull(_wizard.Error);

        _wizard.JoinKeyInput = key.ToRecoveryKey();
        _wizard.NextCommand.Execute(null);
        Assert.Equal(SetupStep.JoinMember, _wizard.Step);
        Assert.False(_wizard.CanGoBack);
        Assert.Equal("TR", new BudgetStore(_staging, _clock).Country);
        _wizard.JoinMember = Assert.Single(_wizard.JoinMembers);
        _wizard.FinishCommand.Execute(null);

        Assert.Equal(1, _finished);
        Assert.Equal(anne.Id, _wizard.Outcome!.DeviceMember);
        Assert.Equal(folder, _wizard.Outcome.Sync!.FolderPath);
    }

    [Fact]
    public void Going_back_from_the_join_path_returns_to_the_first_step()
    {
        _wizard.StartJoinCommand.Execute(null);
        _wizard.BackCommand.Execute(null);

        Assert.Equal(SetupStep.Basics, _wizard.Step);
        Assert.False(_wizard.Joining);
    }

    [Fact]
    public void Saving_the_outcome_keeps_the_key_the_folder_and_the_member_on_this_device()
    {
        var key = FamilyKey.Generate();
        var member = FamilyMemberId.New();
        var secrets = new FileSecretStore(Path.Combine(_dir, "secrets"));
        var syncPath = Path.Combine(_dir, "sync.json");
        var devicePath = Path.Combine(_dir, "device.json");
        DeviceSettings.SaveLanguage(devicePath, "tr");

        SetupWriter.SaveDevice(new SetupOutcome(new SetupSync("/shared", key), member), syncPath, secrets, devicePath);

        var settings = SyncSettings.Load(syncPath);
        Assert.True(settings.Enabled);
        Assert.Equal("/shared", settings.FolderPath);
        Assert.Equal(key.ToBytes(), secrets.Load("family-key"));
        Assert.Equal(member, DeviceSettings.LoadMember(devicePath));
        Assert.Equal("tr", DeviceSettings.LoadLanguage(devicePath));
    }

    private sealed class SetupClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 6, 10, 12, 0, 0, TimeSpan.Zero);

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}
