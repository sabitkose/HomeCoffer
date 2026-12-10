using HomeCoffer.App.Export;
using HomeCoffer.App.ViewModels;
using HomeCoffer.Data;
using HomeCoffer.Domain.Family;
using HomeCoffer.Platform.Secrets;

namespace HomeCoffer.App.Tests;

public sealed class BackupTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "hc-backup-" + Guid.NewGuid().ToString("N"));
    private readonly BudgetDatabase _database = BudgetDatabase.OpenInMemory();
    private readonly Saver _saver = new();
    private int _syncTurnedOff;

    public BackupTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        _database.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    private sealed class Saver : IFileSaver
    {
        private Func<byte[]>? _read;

        public byte[]? Saved => _read?.Invoke();

        public string? LastName { get; private set; }

        public Task<Stream?> OpenWriteAsync(string suggestedName, string extension)
        {
            LastName = suggestedName;
            var stream = new MemoryStream();
            _read = stream.ToArray; // works after the caller closed it
            return Task.FromResult<Stream?>(stream);
        }
    }

    private BackupViewModel New(BudgetDatabase database, string secrets) => new(database, TimeProvider.System,
        new FileSecretStore(Path.Combine(_dir, secrets)), _saver, () => Task.FromResult(_saver.Saved),
        () => _syncTurnedOff++, () => true, _dir);

    private static BudgetStore Store(BudgetDatabase database) => new(database, TimeProvider.System);

    private static void Name(BudgetDatabase database, string name) =>
        Store(database).SaveFamilyMembers([new FamilyMember(FamilyMemberId.New(), name)]);

    private static async Task<string> FirstBackup(BackupViewModel backup)
    {
        await backup.CreateCommand.ExecuteAsync(null);
        var key = backup.RecoveryKey!;
        backup.ConfirmText = key[(key.LastIndexOf('-') + 1)..].ToLowerInvariant();
        await backup.ConfirmKeyCommand.ExecuteAsync(null);
        return key;
    }

    [Fact]
    public async Task The_first_backup_confirms_a_new_key_and_later_ones_do_not_ask()
    {
        var backup = New(_database, "a");
        await backup.CreateCommand.ExecuteAsync(null);
        backup.ConfirmText = "WRONG";
        await backup.ConfirmKeyCommand.ExecuteAsync(null);
        Assert.Equal(BackupStep.ConfirmKey, backup.Step);
        Assert.Null(_saver.Saved);

        await FirstBackup(backup);
        Assert.NotNull(_saver.Saved);

        await backup.CreateCommand.ExecuteAsync(null);
        Assert.Equal(BackupStep.Idle, backup.Step);
        Assert.NotNull(backup.Result);
    }

    [Fact]
    public async Task Restoring_replaces_the_data_after_a_confirmation_and_keeps_a_copy()
    {
        Name(_database, "Mom");
        var backup = New(_database, "a");
        await FirstBackup(backup);
        Name(_database, "Dad");
        var device = _database.DeviceId;
        var restored = 0;
        backup.Restored += () => restored++;

        await backup.ChooseBackupCommand.ExecuteAsync(null);
        Assert.Equal(BackupStep.ConfirmRestore, backup.Step);
        Assert.Equal("Dad", Assert.Single(Store(_database).LoadFamilyMembers()).Name);

        backup.ReplaceCommand.Execute(null);

        Assert.Equal("Mom", Assert.Single(Store(_database).LoadFamilyMembers()).Name);
        Assert.NotEqual(device, _database.DeviceId);
        Assert.Equal((1, 1), (restored, _syncTurnedOff));
        using var copy = BudgetDatabase.OpenFile(Assert.Single(Directory.GetFiles(_dir, "homecoffer-before-restore-*.db")));
        Assert.Equal("Dad", Assert.Single(Store(copy).LoadFamilyMembers()).Name);
        Name(_database, "Ali"); // still writable
    }

    [Fact]
    public async Task Another_device_needs_the_key_and_a_wrong_one_changes_nothing()
    {
        Name(_database, "Mom");
        var key = await FirstBackup(New(_database, "a"));
        using var other = BudgetDatabase.OpenInMemory();
        var backup = New(other, "b");

        await backup.ChooseBackupCommand.ExecuteAsync(null);
        Assert.Equal(BackupStep.EnterKey, backup.Step);
        backup.KeyInput = HomeCoffer.Sync.Crypto.FamilyKey.Generate().ToRecoveryKey();
        backup.OpenWithKeyCommand.Execute(null);
        Assert.Equal(BackupStep.EnterKey, backup.Step);
        Assert.NotNull(backup.Error);

        backup.KeyInput = key;
        backup.OpenWithKeyCommand.Execute(null);
        backup.ReplaceCommand.Execute(null);
        Assert.Equal("Mom", Assert.Single(Store(other).LoadFamilyMembers()).Name);
    }
}
