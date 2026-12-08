using Avalonia.Controls;
using HomeCoffer.App.Demo;
using HomeCoffer.App.Resources;
using HomeCoffer.App.Setup;
using HomeCoffer.App.ViewModels;
using HomeCoffer.Data;
using HomeCoffer.ExchangeRates;

namespace HomeCoffer.App.Views;

public partial class MainWindow : Window
{
    /// <summary>One client for the app's life; requests carry only a date and a generic product name.</summary>
    private static readonly HttpClient RatesHttp = CreateRatesHttp();

    private readonly TimeProvider _time = TimeProvider.System;
    private readonly object? _shellContent;
    private BudgetDatabase _database;

    public MainWindow()
    {
        InitializeComponent();
        _shellContent = Content;
        _database = BudgetDatabase.OpenFile(BudgetDatabase.DefaultPath);
        Closed += (_, _) => _database.Dispose();
        var store = new BudgetStore(_database, _time);
        var demo = Environment.GetCommandLineArgs().Contains("--demo", StringComparer.Ordinal);
        if (demo && store.IsEmpty)
        {
            DemoData.Seed(store, DateOnly.FromDateTime(_time.GetLocalNow().DateTime));
        }
        else if (!demo && store.NeedsSetup)
        {
            ShowSetup();
            return;
        }

        ShowShell(store);
    }

    private void ShowShell(BudgetStore store)
    {
        Content = _shellContent;
        DataContext = new ShellViewModel(store, _time, OnlineRates.Create(RatesHttp));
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
                _database = BudgetDatabase.OpenFile(BudgetDatabase.DefaultPath);
                ShowShell(new BudgetStore(_database, _time));
            });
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
