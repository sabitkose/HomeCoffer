using System.Globalization;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using HomeCoffer.Platform.Secrets;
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

    public MainWindow()
    {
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

        Closed += (_, _) => _database.Dispose();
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
        Closed += (_, _) =>
        {
            sync.Dispose();
            _shell?.Dispose();
        };
        OpenShell(store, sync, onSettings: false);
    }

    /// <summary>Builds the screens; called again after a setting changed what they show (language, formats, periods).</summary>
    private void OpenShell(BudgetStore store, SyncViewModel sync, bool onSettings)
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
            OpenShell(store, sync, onSettings: true);
        }));
        _shell = new ShellViewModel(store, _time, OnlineRates.Create(RatesHttp), sync, DeviceSettings.LoadMember(path),
            settings, DeviceSettings.LoadStartScreen(path));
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

    /// <summary>
    /// The setup wizard on an in-memory staging database. Finishing copies it over the real database file; closing the
    /// window before that writes nothing.
    /// </summary>
    private void ShowSetup()
    {
        var staging = BudgetDatabase.OpenInMemory();
        Closed += (_, _) => staging.Dispose();
        SetupWizardViewModel? wizard = null;
        wizard = new SetupWizardViewModel(new BudgetStore(staging, _time), _time, OnlineRates.Create(RatesHttp),
            System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName,
            language =>
            {
                DeviceSettings.Apply(language);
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
            new SetupSyncHost(staging, PickSyncFolderAsync));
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
