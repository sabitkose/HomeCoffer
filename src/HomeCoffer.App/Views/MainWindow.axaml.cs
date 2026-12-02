using Avalonia.Controls;
using HomeCoffer.App.Demo;
using HomeCoffer.App.ViewModels;
using HomeCoffer.Domain.Periods;

namespace HomeCoffer.App.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        var time = TimeProvider.System;
        var calendar = new PeriodCalendar(PeriodSettings.Default);
        var budget = new DemoBudget(DateOnly.FromDateTime(time.GetLocalNow().DateTime), calendar);
        PaymentTracking.DataContext = new PaymentTrackingViewModel(budget, time);
    }
}
