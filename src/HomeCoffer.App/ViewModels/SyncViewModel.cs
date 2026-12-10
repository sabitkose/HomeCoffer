using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeCoffer.App.Resources;
using HomeCoffer.Data;
using HomeCoffer.Platform.Secrets;
using HomeCoffer.Sync;
using HomeCoffer.Sync.Crypto;
using HomeCoffer.Sync.Folder;

namespace HomeCoffer.App.ViewModels;

public enum SyncMode
{
    Off,
    /// <summary>The new recovery key is shown; waiting for its last group to be re-typed.</summary>
    ConfirmKey,
    /// <summary>The chosen folder already holds a family; waiting for its recovery key.</summary>
    Join,
    On,
}

/// <summary>The Sync screen: set up, join, status, "Sync now" and "Turn off" for this device.</summary>
public sealed partial class SyncViewModel : ObservableObject, IDisposable
{
    /// <summary>The name the family key is stored under in the secret store.</summary>
    internal const string KeyName = "family-key";

    private readonly BudgetDatabase _database;
    private readonly TimeProvider _time;
    private readonly string _settingsPath;
    private readonly ISecretStore _secrets;
    private readonly Func<Task<string?>> _pickFolder;
    private readonly Func<Func<SyncReport>, SyncReport> _invoke;
    private readonly Action<Action> _post;
    private SyncService? _service;
    private FamilyKey? _pendingKey;

    // pickFolder asks the person for a folder (null when cancelled); invoke runs a sync pass where the database
    // may be used (the UI thread); post runs an action on the UI thread without waiting.
    public SyncViewModel(BudgetDatabase database, TimeProvider time, string settingsPath, ISecretStore secrets,
        Func<Task<string?>> pickFolder, Func<Func<SyncReport>, SyncReport> invoke, Action<Action> post)
    {
        _database = database;
        _time = time;
        _settingsPath = settingsPath;
        _secrets = secrets;
        _pickFolder = pickFolder;
        _invoke = invoke;
        _post = post;
        var settings = SyncSettings.Load(settingsPath);
        FolderPath = settings.FolderPath;
        if (settings.Enabled && settings.FolderPath is not null && secrets.Load(KeyName) is { } bytes
            && TryKey(bytes) is { } key)
        {
            Mode = SyncMode.On;
            StartService(key);
        }
        else if (settings.Enabled)
        {
            Message = Strings.Sync_KeyMissing;
        }

        RefreshStatus();
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOff), nameof(IsConfirmKey), nameof(IsJoin), nameof(IsOn), nameof(IsFileFallback))]
    public partial SyncMode Mode { get; private set; }

    [ObservableProperty]
    public partial string? FolderPath { get; private set; }

    /// <summary>The recovery key being shown while <see cref="Mode"/> is <see cref="SyncMode.ConfirmKey"/>.</summary>
    [ObservableProperty]
    public partial string? RecoveryKey { get; private set; }

    [ObservableProperty]
    public partial string ConfirmText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string KeyInput { get; set; } = string.Empty;

    /// <summary>The last error or hint, already localized; null when there is none.</summary>
    [ObservableProperty]
    public partial string? Message { get; private set; }

    [ObservableProperty]
    public partial string StatusText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string? ProblemsText { get; private set; }

    /// <summary>What the last "Sync now" did, with the time; null before one and after a failed one.</summary>
    [ObservableProperty]
    public partial string? ResultText { get; private set; }

    /// <summary>Raised on the UI thread after a pass applied changes from other devices, with their number.</summary>
    public event Action<int>? Received;

    /// <summary>Runs an action on the UI thread without waiting.</summary>
    internal void Post(Action action) => _post(action);

    public bool IsOff => Mode == SyncMode.Off;

    public bool IsConfirmKey => Mode == SyncMode.ConfirmKey;

    public bool IsJoin => Mode == SyncMode.Join;

    public bool IsOn => Mode == SyncMode.On;

    /// <summary>True when the key is kept in a file instead of the OS secret store (the person is told).</summary>
    public bool IsFileFallback => !_secrets.IsOsProtected && Mode != SyncMode.Off;

    /// <summary>Asks for a pass soon; called when the person leaves a screen where they may have written data.</summary>
    public void Poke() => _service?.Poke();

    [RelayCommand]
    private async Task ChooseFolderAsync()
    {
        if (await _pickFolder() is not { } path)
        {
            return;
        }

        Message = null;
        try
        {
            if (FolderSync.HasFamily(new DirectorySyncFolder(path)))
            {
                FolderPath = path;
                KeyInput = string.Empty;
                Mode = SyncMode.Join;
                Message = Strings.Sync_FolderHasFamily;
                return;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Message = Format(Strings.Sync_FolderUnreadable, e.Message);
            return;
        }

        FolderPath = path;
        _pendingKey = StoredKey() ?? FamilyKey.Generate(); // one key for sync and backups
        RecoveryKey = _pendingKey.ToRecoveryKey();
        ConfirmText = string.Empty;
        Mode = SyncMode.ConfirmKey;
    }

    [RelayCommand]
    private async Task JoinFolderAsync()
    {
        if (await _pickFolder() is not { } path)
        {
            return;
        }

        Message = null;
        FolderPath = path;
        KeyInput = string.Empty;
        Mode = SyncMode.Join;
    }

    [RelayCommand]
    private void Confirm()
    {
        if (_pendingKey is null || FolderPath is null)
        {
            return;
        }

        var typed = new string((ConfirmText ?? string.Empty).Where(char.IsLetterOrDigit).ToArray());
        var expected = _pendingKey.LastRecoveryGroup();
        if (!string.Equals(typed, expected.Replace("-", string.Empty, StringComparison.Ordinal), StringComparison.OrdinalIgnoreCase))
        {
            Message = Strings.Sync_ConfirmWrong;
            return;
        }

        try
        {
            var folder = new DirectorySyncFolder(FolderPath);
            FolderSync.CreateFamily(folder, _pendingKey, _time);
            // History restored from a backup is under other device ids: only a snapshot carries it to a joining device.
            new FolderSync(_database, folder, _pendingKey, _time).WriteSnapshot();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Message = Format(Strings.Sync_FolderUnreadable, e.Message);
            return;
        }

        Enable(_pendingKey);
    }

    [RelayCommand]
    private void JoinWithKey()
    {
        if (FolderPath is null)
        {
            return;
        }

        switch (FamilyKey.TryParse(KeyInput, out var key))
        {
            case RecoveryKeyResult.Ok:
                break;
            case RecoveryKeyResult.CheckFailed:
                Message = Strings.Sync_KeyCheckFailed;
                return;
            default:
                Message = Strings.Sync_KeyMalformed;
                return;
        }

        var result = JoinResult.NoFamily;
        try
        {
            _invoke(() =>
            {
                result = new FolderSync(_database, new DirectorySyncFolder(FolderPath), key!, _time).Join(out var report);
                return report;
            });
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Message = Format(Strings.Sync_FolderUnreadable, e.Message);
            return;
        }

        switch (result)
        {
            case JoinResult.Joined:
                Enable(key!);
                break;
            case JoinResult.WrongKey:
                Message = Strings.Sync_WrongKey;
                break;
            case JoinResult.DatabaseNotEmpty:
                Message = Strings.Sync_DatabaseNotEmpty;
                break;
            case JoinResult.NewerFormat:
                Message = Strings.Sync_NewerFormat;
                break;
            default:
                Message = Strings.Sync_NoFamily;
                break;
        }
    }

    [RelayCommand]
    private void SyncNow()
    {
        ResultText = null;
        if (_service?.SyncNow() is not { } report)
        {
            return; // failed (the problem line says why), or a running pass will repeat
        }

        var result = report is { Sent: 0, Applied: 0 }
            ? Strings.Sync_UpToDate
            : Format(Strings.Sync_Done, report.Applied, report.Sent);
        ResultText = _time.GetLocalNow().ToString("T", CultureInfo.CurrentCulture) + " · " + result;
    }

    [RelayCommand]
    private void Cancel()
    {
        _pendingKey = null;
        RecoveryKey = null;
        Message = null;
        Mode = IsOn ? SyncMode.On : SyncMode.Off;
    }

    [RelayCommand]
    private void TurnOff()
    {
        _service?.Dispose();
        _service = null;
        new SyncSettings(false, null, null, null).Save(_settingsPath);
        FolderPath = null;
        Message = null;
        ResultText = null;
        Mode = SyncMode.Off;
        RefreshStatus();
    }

    /// <summary>Writes the status text again in the current language and formats.</summary>
    public void Localize() => RefreshStatus();

    public void Dispose() => _service?.Dispose();

    private void Enable(FamilyKey key)
    {
        _secrets.Save(KeyName, key.ToBytes());
        new SyncSettings(true, FolderPath, null, null).Save(_settingsPath);
        _pendingKey = null;
        RecoveryKey = null;
        Message = null;
        Mode = SyncMode.On;
        StartService(key);
        RefreshStatus();
    }

    private void StartService(FamilyKey key)
    {
        _service = new SyncService(_database, new DirectorySyncFolder(FolderPath!), key, _time, _invoke);
        _service.Completed += (_, report) => _post(() =>
        {
            RefreshStatus();
            if (report is { Applied: > 0 })
            {
                Received?.Invoke(report.Applied);
            }
        });
        _service.Start(FolderPath);
    }

    private void RefreshStatus()
    {
        if (_service is null)
        {
            StatusText = string.Empty;
            ProblemsText = null;
            return;
        }

        var status = _service.Status;
        StatusText = status.LastSyncUtc is { } at
            ? Format(Strings.Sync_LastSync, at.ToLocalTime().ToString("g", CultureInfo.CurrentCulture))
            : Strings.Sync_NotYet;
        if (status.Conflicts > 0)
        {
            StatusText += " · " + Format(Strings.Sync_Conflicts, status.Conflicts);
        }

        ProblemsText = status.Error is not null
            ? Format(Strings.Sync_Error, status.Error)
            : status.Problems.Count > 0
                ? Format(Strings.Sync_Problems, status.Problems.Count)
                : null;
    }

#pragma warning disable CA1863 // few, rare messages
    private static string Format(string template, params object[] args) =>
        string.Format(CultureInfo.CurrentCulture, template, args);
#pragma warning restore CA1863

    private FamilyKey? StoredKey() => _secrets.Load(KeyName) is { } bytes ? TryKey(bytes) : null;

    internal static FamilyKey? TryKey(byte[] bytes)
    {
        try
        {
            return FamilyKey.FromBytes(bytes);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
}
