using Avalonia.Controls;
using Avalonia.Media;
using HomeCoffer.Spike.Core;

namespace HomeCoffer.Spike.Desktop.Views;

/// <summary>Runs the UI-independent crypto and SQLite checks inside the desktop process.</summary>
public sealed class ChecksView : DockPanel
{
    private readonly TextBlock _output = new() { FontFamily = new FontFamily("monospace"), Margin = new(8), TextWrapping = TextWrapping.Wrap };

    public ChecksView()
    {
        var run = new Button { Content = "Run core checks", Margin = new(8) };
        run.Click += async (_, _) =>
        {
            _output.Text = "Running...";
            var results = await Task.Run(CoreChecks.RunAll);
            _output.Text = $"{CoreChecks.Environment}\n\n" + string.Join("\n", results) +
                           $"\n\n{results.Count(r => r.Passed)} passed, {results.Count(r => !r.Passed)} failed";
        };
        SetDock(run, Dock.Top);
        Children.Add(run);
        Children.Add(new ScrollViewer { Content = _output });
    }
}
