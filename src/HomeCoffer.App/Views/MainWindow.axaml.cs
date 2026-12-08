using Avalonia.Controls;
using HomeCoffer.App.Demo;
using HomeCoffer.App.ViewModels;
using HomeCoffer.Data;
using HomeCoffer.ExchangeRates;

namespace HomeCoffer.App.Views;

public partial class MainWindow : Window
{
    /// <summary>One client for the app's life; requests carry only a date and a generic product name.</summary>
    private static readonly HttpClient RatesHttp = CreateRatesHttp();

    public MainWindow()
    {
        InitializeComponent();
        var time = TimeProvider.System;
        var database = BudgetDatabase.OpenFile(BudgetDatabase.DefaultPath);
        Closed += (_, _) => database.Dispose();
        var store = new BudgetStore(database, time);
        if (store.IsEmpty)
        {
            DemoData.Seed(store, DateOnly.FromDateTime(time.GetLocalNow().DateTime));
        }

        DataContext = new ShellViewModel(store, time, OnlineRates.Create(RatesHttp));
    }

    private static HttpClient CreateRatesHttp()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("HomeCoffer");
        return http;
    }
}
