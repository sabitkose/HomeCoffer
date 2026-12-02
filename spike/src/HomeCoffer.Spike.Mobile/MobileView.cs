using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using HomeCoffer.Spike.Core;
using ScottPlot.Avalonia;

namespace HomeCoffer.Spike.Mobile;

/// <summary>
/// One simple screen: runs the core crypto and SQLite checks on the device and draws a small chart,
/// to prove the shared core and the chart library work on mobile.
/// </summary>
public sealed class MobileView : DockPanel
{
    private readonly TextBlock _output = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new(12) };

    public MobileView()
    {
        var run = new Button { Content = "Run core checks", Margin = new(12), HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch };
        AutomationProperties.SetName(run, "Run core checks");
        run.Click += async (_, _) =>
        {
            _output.Text = "Running...";
            var results = await Task.Run(CoreChecks.RunAll);
            _output.Text = $"{CoreChecks.Environment}\n\n" + string.Join("\n", results) +
                           $"\n\n{results.Count(r => r.Passed)} passed, {results.Count(r => !r.Passed)} failed";
        };

        var chart = new AvaPlot { Height = 220 };
        AutomationProperties.SetName(chart, "Net worth history chart");
        double[] xs = Enumerable.Range(0, 24).Select(i => (double)i).ToArray();
        double[] ys = xs.Select(x => 100_000 * Math.Pow(1.02, x)).ToArray();
        var line = chart.Plot.Add.Scatter(xs, ys);
        line.LineWidth = 3;
        chart.Refresh();

        SetDock(run, Dock.Top);
        SetDock(chart, Dock.Top);
        Children.Add(run);
        Children.Add(chart);
        Children.Add(new ScrollViewer { Content = _output });
    }
}
