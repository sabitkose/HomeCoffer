using Avalonia.Automation;
using Avalonia.Controls;
using HomeCoffer.Spike.Desktop.Views;
using HomeCoffer.Spike.Ui;

namespace HomeCoffer.Spike.Desktop;

public sealed class MainWindow : Window
{
    /// <summary>Set only by the tray "Quit" item; otherwise closing hides to tray.</summary>
    public bool AllowClose { get; set; }

    public MainWindow()
    {
        Title = "HomeCoffer spike";
        Width = 1280;
        Height = 820;
        Icon = AppIcon.Create();

        var tabs = new TabControl
        {
            Items =
            {
                Tab("Payment grid", new PaymentGridView()),
                Tab("Charts: ScottPlot", new ScottPlotChartsView()),
                Tab("Charts: OxyPlot", new OxyPlotChartsView()),
                Tab("Platform", new PlatformView()),
                Tab("Core checks", new ChecksView()),
            },
        };
        AutomationProperties.SetName(tabs, "Spike sections");
        // HOMECOFFER_SPIKE_TAB=<index> opens a given tab at startup (for diagnostics).
        if (int.TryParse(Environment.GetEnvironmentVariable("HOMECOFFER_SPIKE_TAB"), out var tab))
            tabs.SelectedIndex = tab;
        Content = tabs;
    }

    private static TabItem Tab(string header, Control content) => new() { Header = header, Content = content };

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (!AllowClose)
        {
            e.Cancel = true;
            Hide();
        }
        base.OnClosing(e);
    }
}
