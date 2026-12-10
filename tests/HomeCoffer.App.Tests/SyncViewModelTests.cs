using HomeCoffer.App.ViewModels;
using HomeCoffer.Data;
using HomeCoffer.Platform.Secrets;
using HomeCoffer.Sync;

namespace HomeCoffer.App.Tests;

public sealed class SyncViewModelTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "hc-syncvm-" + Guid.NewGuid().ToString("N"));
    private readonly BudgetDatabase _database = BudgetDatabase.OpenInMemory();

    public SyncViewModelTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        _database.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    private SyncViewModel New(string? folder) => new(_database, TimeProvider.System, Path.Combine(_dir, "sync.json"),
        new FileSecretStore(Path.Combine(_dir, "secrets")), () => Task.FromResult(folder), run => run(), action => action());

    [Fact]
    public async Task Setup_needs_the_last_key_group_and_then_survives_a_restart_until_turned_off()
    {
        var folder = Directory.CreateDirectory(Path.Combine(_dir, "shared")).FullName;
        using var sync = New(folder);
        await sync.ChooseFolderCommand.ExecuteAsync(null);
        Assert.Equal(SyncMode.ConfirmKey, sync.Mode);

        sync.ConfirmText = "WRONG";
        sync.ConfirmCommand.Execute(null);
        Assert.Equal(SyncMode.ConfirmKey, sync.Mode);
        Assert.NotNull(sync.Message);

        var shown = sync.RecoveryKey;
        sync.ConfirmText = sync.RecoveryKey![(sync.RecoveryKey!.LastIndexOf('-') + 1)..].ToLowerInvariant();
        sync.ConfirmCommand.Execute(null);
        Assert.Equal(SyncMode.On, sync.Mode);
        Assert.True(File.Exists(Path.Combine(folder, "family.json")));

        using var again = New(null);
        Assert.Equal(SyncMode.On, again.Mode);

        again.TurnOffCommand.Execute(null);
        Assert.Equal(SyncMode.Off, again.Mode);
        using var off = New(folder);
        Assert.Equal(SyncMode.Off, off.Mode);

        // The key outlives sync: a new folder is set up with the same one.
        Directory.Delete(folder, recursive: true);
        Directory.CreateDirectory(folder);
        await off.ChooseFolderCommand.ExecuteAsync(null);
        Assert.Equal(shown, off.RecoveryKey);
    }

    [Fact]
    public async Task A_folder_with_a_family_asks_for_its_key_and_a_wrong_key_is_refused()
    {
        var folder = Directory.CreateDirectory(Path.Combine(_dir, "shared")).FullName;
        using (var first = New(folder))
        {
            await first.ChooseFolderCommand.ExecuteAsync(null);
            first.ConfirmText = first.RecoveryKey![(first.RecoveryKey!.LastIndexOf('-') + 1)..];
            first.ConfirmCommand.Execute(null);
        }

        using var other = New(folder);
        await other.ChooseFolderCommand.ExecuteAsync(null);
        Assert.Equal(SyncMode.Join, other.Mode);

        other.KeyInput = "nonsense";
        other.JoinWithKeyCommand.Execute(null);
        Assert.Equal(SyncMode.Join, other.Mode);
        Assert.NotNull(other.Message);
    }
}
