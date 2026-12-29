using System.Globalization;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using HomeCoffer.Platform;
using HomeCoffer.Platform.Secrets;
using HomeCoffer.App.Reminders;
using HomeCoffer.App.Demo;
using HomeCoffer.App.Resources;
using HomeCoffer.App.Setup;
using HomeCoffer.App.ViewModels;
using HomeCoffer.Data;
using HomeCoffer.ExchangeRates;

namespace HomeCoffer.App.Views;

#pragma warning disable CA1001 // the shell is disposed when the window closes
public partial class MainWindow : Window
#pragma warning restore CA1001
{
    /// <summary>One client for the app's life; requests carry only a date and a generic product name.</summary>
    private static readonly HttpClient RatesHttp = CreateRatesHttp();

    private readonly TimeProvider _time = TimeProvider.System;
    private BudgetDatabase _database = null!; // set before the shell or wizard is shown
    private ShellViewModel? _shell;
    private readonly PlatformServices _platform;
    private readonly Action? _localized;
    private readonly List<Action> _release = [];
    private DispatcherTimer? _reminderTimer;

    public MainWindow()
        : this(new PlatformServices())
    {
    }

    public MainWindow(PlatformServices platform, Action? localized = null)
    {
        _platform = platform ?? throw new ArgumentNullException(nameof(platform));
        _localized = localized;
        Closed += (_, _) => Release();
        InitializeComponent();
        try
        {
            _database = BudgetDatabase.OpenFile(BudgetDatabase.DefaultPath);
        }
        catch (Exception ex) when (ex is Microsoft.Data.Sqlite.SqliteException or InvalidOperationException or IOException
                                       or UnauthorizedAccessException)
        {
            ShowOpenFailure(ex);
            return;
        }

        _release.Add(() => _database.Dispose());
        var store = new BudgetStore(_database, _time);
        var demo = Environment.GetCommandLineArgs().Contains("--demo", StringComparer.Ordinal);
        if (demo && store.IsEmpty)
        {
            SeedDemo();
            store = new BudgetStore(_database, _time);
        }
        else if (!demo && store.NeedsSetup)
        {
            ShowSetup();
            return;
        }

        ShowShell(store);
    }

    /// <summary>Tells the user the database could not be opened (nothing is written) instead of closing silently.</summary>
    private void ShowOpenFailure(Exception error)
    {
        DataContext = null;
        Content = new ScrollViewer
        {
            Content = new StackPanel
            {
                Margin = new Avalonia.Thickness(24),
                Spacing = 12,
                Children =
                {
                    new TextBlock { Text = Strings.DbOpenFailed_Title, FontSize = 20, FontWeight = Avalonia.Media.FontWeight.SemiBold },
                    new TextBlock
                    {
#pragma warning disable CA1863 // shown once
                        Text = string.Format(System.Globalization.CultureInfo.CurrentCulture, Strings.DbOpenFailed_Body,
                            BudgetDatabase.DefaultPath, error.Message),
#pragma warning restore CA1863
                        TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                    },
                },
            },
        };
    }

    /// <summary>
    /// Writes the demo data on an in-memory database and copies it over the empty file in one step, so an
    /// interrupted run never leaves a half-filled file.
    /// </summary>
    private void SeedDemo()
    {
        using var staging = BudgetDatabase.OpenInMemory();
        DemoData.Seed(new BudgetStore(staging, _time), DateOnly.FromDateTime(_time.GetLocalNow().DateTime));
        _database.Dispose();
        staging.CopyTo(BudgetDatabase.DefaultPath);
        _database = BudgetDatabase.OpenFile(BudgetDatabase.DefaultPath);
    }

    private void ShowShell(BudgetStore store)
    {
        var directory = Path.GetDirectoryName(BudgetDatabase.DefaultPath)!;
        var sync = new SyncViewModel(_database, _time, Path.Combine(directory, "sync.json"), new FileSecretStore(directory),
            PickSyncFolderAsync, run => Dispatcher.UIThread.Invoke(run), action => Dispatcher.UIThread.Post(action));
        var backup = new BackupViewModel(_database, _time, new FileSecretStore(directory), new WindowFileSaver(this),
            PickBackupAsync, () => sync.TurnOffCommand.Execute(null), () => sync.IsOn,
            Path.GetDirectoryName(BudgetDatabase.DefaultPath)!);
        _release.Insert(0, () => // before the database goes
        {
            _reminderTimer?.Stop();
            sync.Dispose();
            _shell?.Dispose();
        });
        backup.Restored += () => Dispatcher.UIThread.Post(() =>
        {
            store.Reload();
            OpenShell(store, sync, backup, onSettings: true);
        });
        OpenShell(store, sync, backup, onSettings: false);
        if (!Environment.GetCommandLineArgs().Contains("--demo", StringComparer.Ordinal))
        {
            // Rewritten at every start, so the entry follows a moved or updated app.
            Autostart.Apply(_platform.Autostart, DeviceSettings.LoadStartAtLogin(DeviceSettings.DefaultPath));
        }

        StartReminders(store);
    }

    /// <summary>True when the app can run without showing this window (set up and its data open).</summary>
    public bool CanStayHidden => _shell is not null;

    /// <summary>Shows the window again, from the tray or from behind others.</summary>
    public void Reveal()
    {
        var wasHidden = !IsVisible;
        Show();
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Activate();
        if (wasHidden)
        {
            _shell?.Resume();
        }
    }

    /// <summary>Closes the database and stops background work; safe to call more than once.</summary>
    public void Release()
    {
        var actions = _release.ToArray();
        _release.Clear();
        foreach (var action in actions)
        {
            action();
        }
    }

    /// <summary>Once set up, closing the window only hides it; the app goes on in the tray.</summary>
    protected override void OnClosing(WindowClosingEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (CanStayHidden && e.CloseReason == WindowCloseReason.WindowClosing && !e.IsProgrammatic)
        {
            e.Cancel = true;
            Hide();
        }

        base.OnClosing(e);
    }

    /// <summary>Checks shortly after the start (the desktop may still be loading) and then every quarter hour.</summary>
    private void StartReminders(BudgetStore store)
    {
        if (_platform.Notifier is not { } notifier)
        {
            return;
        }

        var path = DeviceSettings.DefaultPath;
        var reminders = new ReminderService(_time, notifier,
            Path.Combine(Path.GetDirectoryName(path)!, "notifications.json"), path);
        _reminderTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
        _reminderTimer.Tick += async (_, _) =>
        {
            _reminderTimer.Interval = TimeSpan.FromMinutes(15);
            try
            {
                await reminders.CheckAsync(store, reminder => Dispatcher.UIThread.Post(() =>
                {
                    Reveal();
                    _shell?.Open(reminder);
                }));
            }
#pragma warning disable CA1031 // a failed background check must not take the app down
            catch (Exception error)
#pragma warning restore CA1031
            {
                System.Diagnostics.Trace.TraceWarning("Reminder check failed: " + error);
            }
        };
        _reminderTimer.Start();
    }

    /// <summary>Builds the screens; called again after a setting changed what they show (language, formats, periods).</summary>
    private void OpenShell(BudgetStore store, SyncViewModel sync, BackupViewModel backup, bool onSettings)
    {
        _shell?.Dispose();
        var path = DeviceSettings.DefaultPath;
        var settings = new SettingsViewModel(store, path, () => Dispatcher.UIThread.Post(() =>
        {
            var language = DeviceSettings.LoadLanguage(path) ?? CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            DeviceSettings.ApplyFormats(DeviceSettings.LoadRegion(path), language);
            DeviceSettings.Apply(language);
            Title = Strings.AppTitle;
            sync.Localize();
            _localized?.Invoke();
            OpenShell(store, sync, backup, onSettings: true);
        }), _platform.Autostart, backup);
        _shell = new ShellViewModel(store, _time, OnlineRates.Create(RatesHttp), sync, DeviceSettings.LoadMember(path),
            settings, DeviceSettings.LoadStartScreen(path),
            DeviceSettings.LoadReminderDays(path), hide => DeviceSettings.SaveHideAmounts(path, hide));
        if (onSettings)
        {
            _shell.ShowSettingsCommand.Execute(null);
        }

        DataContext = _shell;
        Content = new ShellView(); // x:Static texts are read when the view is built
    }

    private async Task<string?> PickSyncFolderAsync()
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = Strings.Sync_PickFolder,
            AllowMultiple = false,
        });
        return folders.Count == 1 ? folders[0].TryGetLocalPath() : null;
    }

    private async Task<byte[]?> PickBackupAsync()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Strings.Backup_ChooseFile,
            AllowMultiple = false,
        });
        if (files.Count != 1)
        {
            return null;
        }

        await using var stream = await files[0].OpenReadAsync();
        using var copy = new MemoryStream();
        await stream.CopyToAsync(copy);
        return copy.ToArray();
    }

    /// <summary>
    /// The setup wizard on an in-memory staging database. Finishing copies it over the real database file; closing the
    /// window before that writes nothing.
    /// </summary>
    private void ShowSetup()
    {
        var staging = BudgetDatabase.OpenInMemory();
        _release.Add(staging.Dispose);
        SetupWizardViewModel? wizard = null;
        wizard = new SetupWizardViewModel(new BudgetStore(staging, _time), _time, OnlineRates.Create(RatesHttp),
            System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName,
            language =>
            {
                DeviceSettings.Apply(language);
                _localized?.Invoke();
                DeviceSettings.SaveLanguage(DeviceSettings.DefaultPath, language);
                Title = Strings.AppTitle;
                Content = new SetupWizardView { DataContext = wizard }; // x:Static texts are read when the view is built
            },
            () =>
            {
                _database.Dispose();
                staging.CopyTo(BudgetDatabase.DefaultPath);
                var directory = Path.GetDirectoryName(BudgetDatabase.DefaultPath)!;
                if (wizard!.Outcome is { } outcome)
                {
                    SetupWriter.SaveDevice(outcome, Path.Combine(directory, "sync.json"), new FileSecretStore(directory), DeviceSettings.DefaultPath);
                }

                _database = BudgetDatabase.OpenFile(BudgetDatabase.DefaultPath);
                Title = Strings.AppTitle;
                ShowShell(new BudgetStore(_database, _time));
            },
            new SetupSyncHost(staging, PickSyncFolderAsync, PickBackupAsync));
        DataContext = null;
        Content = new SetupWizardView { DataContext = wizard };
    }

    private static HttpClient CreateRatesHttp()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("HomeCoffer");
        return http;
    }
}
