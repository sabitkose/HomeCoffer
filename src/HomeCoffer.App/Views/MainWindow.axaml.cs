using Avalonia.Controls;
using HomeCoffer.App.Demo;
using HomeCoffer.App.ViewModels;
using HomeCoffer.Data;

namespace HomeCoffer.App.Views;

public partial class MainWindow : Window
{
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

        PaymentTracking.DataContext = new PaymentTrackingViewModel(store, time);
    }
}
