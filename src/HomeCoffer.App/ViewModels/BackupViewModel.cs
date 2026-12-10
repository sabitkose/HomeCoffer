using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Export;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.Data;
using HomeCoffer.Platform.Secrets;
using HomeCoffer.Sync;
using HomeCoffer.Sync.Crypto;
using Microsoft.Data.Sqlite;

namespace HomeCoffer.App.ViewModels;

public enum BackupStep
{
    Idle,
    /// <summary>The first backup of a device without a key: the new recovery key is shown and confirmed.</summary>
    ConfirmKey,
    /// <summary>The chosen backup does not open with this device's key.</summary>
    EnterKey,
    /// <summary>The backup is open; waiting for the go-ahead to replace the data.</summary>
    ConfirmRestore,
}

/// <summary>The backup section of the Settings screen: write an encrypted backup, or replace all data with one.</summary>
public sealed partial class BackupViewModel(
    BudgetDatabase database, TimeProvider time, ISecretStore secrets, IFileSaver saver,
    Func<Task<byte[]?>> pickBackup, Action turnSyncOff, Func<bool> isSyncOn, string safetyDirectory) : ObservableObject
{
    private FamilyKey? _pendingKey;
    private FamilyKey? _openedWith;
    private byte[]? _file;
    private BudgetDatabase? _loaded;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle), nameof(IsConfirmKey), nameof(IsEnterKey), nameof(IsConfirmRestore), nameof(SyncWillTurnOff))]
    public partial BackupStep Step { get; private set; }

    public bool IsIdle => Step == BackupStep.Idle;

    public bool IsConfirmKey => Step == BackupStep.ConfirmKey;

    public bool IsEnterKey => Step == BackupStep.EnterKey;

    public bool IsConfirmRestore => Step == BackupStep.ConfirmRestore;

    public bool SyncWillTurnOff => IsConfirmRestore && isSyncOn();

    [ObservableProperty]
    public partial string? RecoveryKey { get; private set; }

    [ObservableProperty]
    public partial string ConfirmText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string KeyInput { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string? Error { get; private set; }

    /// <summary>What the last backup or restore did; null when it did nothing.</summary>
    [ObservableProperty]
    public partial string? Result { get; private set; }

    /// <summary>Raised after the data was replaced: the screens have to be built again.</summary>
    public event Action? Restored;

    private FamilyKey? StoredKey =>
        secrets.Load(SyncViewModel.KeyName) is { } bytes ? SyncViewModel.TryKey(bytes) : null;

    [RelayCommand]
    private async Task CreateAsync()
    {
        Reset();
        if (StoredKey is { } key)
        {
            await SaveAsync(key);
            return;
        }

        _pendingKey = FamilyKey.Generate();
        RecoveryKey = _pendingKey.ToRecoveryKey();
        Step = BackupStep.ConfirmKey;
    }

    [RelayCommand]
    private async Task ConfirmKeyAsync()
    {
        if (_pendingKey is not { } key)
        {
            return;
        }

        var typed = new string(ConfirmText.Where(char.IsLetterOrDigit).ToArray());
        if (!string.Equals(typed, key.LastRecoveryGroup(), StringComparison.OrdinalIgnoreCase))
        {
            Error = Strings.Sync_ConfirmWrong;
            return;
        }

        secrets.Save(SyncViewModel.KeyName, key.ToBytes());
        Reset();
        await SaveAsync(key);
    }

    [RelayCommand]
    private async Task ChooseBackupAsync()
    {
        Reset();
        try
        {
            _file = await pickBackup();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Error = DisplayText.Format(Strings.Backup_FileUnreadable, e.Message);
            return;
        }

        if (_file is null)
        {
            return;
        }

        if (StoredKey is { } key && Open(key) is OpenResult.Ok or OpenResult.NewerFormat)
        {
            return;
        }

        Step = BackupStep.EnterKey;
    }

    [RelayCommand]
    private void OpenWithKey()
    {
        switch (FamilyKey.TryParse(KeyInput, out var key))
        {
            case RecoveryKeyResult.Ok:
                break;
            case RecoveryKeyResult.CheckFailed:
                Error = Strings.Sync_KeyCheckFailed;
                return;
            default:
                Error = Strings.Sync_KeyMalformed;
                return;
        }

        if (Open(key!) == OpenResult.Corrupt)
        {
            Error = Strings.Backup_CannotOpen;
        }
    }

    [RelayCommand]
    private void Replace()
    {
        if (_loaded is null || _openedWith is null)
        {
            return;
        }

        var copy = Path.Combine(safetyDirectory,
            "homecoffer-before-restore-" + time.GetLocalNow().ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".db");
        try
        {
            turnSyncOff(); // otherwise the family folder would bring the replaced changes back
            database.CopyTo(copy);
            database.ReplaceWith(_loaded);
            if (StoredKey is null)
            {
                secrets.Save(SyncViewModel.KeyName, _openedWith.ToBytes());
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SqliteException)
        {
            Error = DisplayText.Format(Strings.Backup_RestoreFailed, e.Message);
            return;
        }

        Reset();
        Result = DisplayText.Format(Strings.Backup_Restored, copy);
        Restored?.Invoke();
    }

    [RelayCommand]
    private void Cancel() => Reset();

    // Loads the chosen file aside; the live data is not touched until Replace.
    private OpenResult Open(FamilyKey key)
    {
        var loaded = BudgetDatabase.OpenInMemory();
        var result = BackupFile.Load(loaded, _file!, key);
        if (result == OpenResult.Ok)
        {
            _loaded = loaded;
            _openedWith = key;
            Error = null;
            Step = BackupStep.ConfirmRestore;
            return result;
        }

        loaded.Dispose();
        if (result == OpenResult.NewerFormat)
        {
            Reset();
            Error = Strings.Sync_NewerFormat;
        }

        return result;
    }

    private async Task SaveAsync(FamilyKey key)
    {
        try
        {
            var name = "homecoffer-" + time.GetLocalNow().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "." + BackupFile.Extension;
            var stream = await saver.OpenWriteAsync(name, BackupFile.Extension);
            if (stream is null)
            {
                return;
            }

            await using (stream)
            {
                await stream.WriteAsync(BackupFile.Create(database, key));
            }

            Result = DisplayText.Format(Strings.Backup_Saved, saver.LastName ?? name);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Error = DisplayText.Format(Strings.Backup_SaveFailed, e.Message);
        }
    }

    private void Reset()
    {
        _pendingKey = null;
        _openedWith = null;
        _file = null;
        _loaded?.Dispose();
        _loaded = null;
        RecoveryKey = null;
        ConfirmText = string.Empty;
        KeyInput = string.Empty;
        Error = null;
        Result = null;
        Step = BackupStep.Idle;
    }
}
