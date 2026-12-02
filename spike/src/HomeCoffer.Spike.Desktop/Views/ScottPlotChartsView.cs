using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using ScottPlot;
using ScottPlot.Avalonia;

namespace HomeCoffer.Spike.Desktop.Views;

/// <summary>Dashboard history chart built with ScottPlot 5.</summary>
public sealed class ScottPlotChartsView : DockPanel
{
    private readonly AvaPlot _plot = new() { Focusable = true };
    private readonly ChartOptionsBar _options = new();
    private readonly TextBlock _hover = new() { Margin = new(8) };
    private ScottPlot.Plottables.Marker? _marker;
    private int _index = SampleData.Months.Length - 1;

    public ScottPlotChartsView()
    {
        AutomationProperties.SetName(_plot, "Net worth history chart");
        SetDock(_options, Dock.Top);
        SetDock(_hover, Dock.Bottom);
        Children.AddRange([_options, _hover, _plot]);

        _options.Changed += Rebuild;
        _plot.PointerMoved += (_, e) =>
        {
            var p = e.GetPosition(_plot);
            var scale = (float)(TopLevel.GetTopLevel(this)?.RenderScaling ?? 1);
            var c = _plot.Plot.GetCoordinates(new Pixel((float)p.X * scale, (float)p.Y * scale));
            Select(NearestIndex(c.X));
        };
        _plot.PointerReleased += (_, _) => _hover.Text = $"Click: would open asset count of {SampleData.Months[_index]:MMM yyyy} in Asset History";
        // Keyboard: arrow keys walk the asset counts, the value is announced through the status text.
        _plot.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Left) Select(Math.Max(0, _index - 1));
            else if (e.Key == Key.Right) Select(Math.Min(SampleData.Months.Length - 1, _index + 1));
            else return;
            e.Handled = true;
        };
        Rebuild();
    }

    private static int NearestIndex(double x)
    {
        var best = 0;
        for (var i = 1; i < SampleData.X.Length; i++)
            if (Math.Abs(SampleData.X[i] - x) < Math.Abs(SampleData.X[best] - x)) best = i;
        return best;
    }

    private double Y(double v) => _options.IsLog ? Math.Log10(Math.Max(v, 1)) : v;
    private double[] Y(double[] v) => v.Select(Y).ToArray();

    private void Rebuild()
    {
        var plot = _plot.Plot;
        plot.Clear();
        _marker = null;
        var x = SampleData.X;

        if (_options.IsStacked)
        {
            var lower = new double[x.Length];
            var palette = new ScottPlot.Palettes.Category10();
            for (var k = 0; k < SampleData.Classes.Length; k++)
            {
                var upper = lower.Zip(SampleData.Subtotals[k], (a, b) => a + b).ToArray();
                var fill = plot.Add.FillY(x, Y(lower), Y(upper));
                fill.FillColor = palette.GetColor(k).WithAlpha(0.6);
                fill.LegendText = SampleData.Classes[k];
                lower = upper;
            }
        }
        else
        {
            AddLine("Gross", SampleData.Gross, 1.5f, LinePattern.Solid);
            AddLine("Net", SampleData.Net, 3.5f, LinePattern.Solid);
            AddLine("Debt", SampleData.Debt, 1.5f, LinePattern.Dashed);
            AddLine("Liquid net", SampleData.LiquidNet, 1.5f, LinePattern.Dotted);
            var target = plot.Add.HorizontalLine(Y(SampleData.Target));
            target.LinePattern = LinePattern.Dashed;
            target.LegendText = "Target";
        }

        plot.Axes.DateTimeTicksBottom();
        // ScottPlot renders on Avalonia's render thread: capture plain values, do not touch controls here.
        var log = _options.IsLog;
        var hidden = _options.IsHidden;
        var ticks = new ScottPlot.TickGenerators.NumericAutomatic
        {
            LabelFormatter = v => ChartOptionsBar.Format(log ? Math.Pow(10, v) : v, hidden),
        };
        if (log)
        {
            ticks.MinorTickGenerator = new ScottPlot.TickGenerators.LogMinorTickGenerator();
            ticks.IntegerTicksOnly = true;
        }
        plot.Axes.Left.TickGenerator = ticks;
        plot.ShowLegend(Alignment.UpperLeft);
        plot.Axes.AutoScale();
        Select(_index);
    }

    private void AddLine(string name, double[] values, float width, LinePattern pattern)
    {
        var s = _plot.Plot.Add.Scatter(SampleData.X, Y(values));
        s.LegendText = name;
        s.LineWidth = width;
        s.LinePattern = pattern;
        s.MarkerSize = 4;
    }

    private void Select(int i)
    {
        _index = i;
        var y = _options.IsStacked ? SampleData.Gross[i] : SampleData.Net[i];
        if (_marker is not null) _plot.Plot.Remove(_marker);
        _marker = _plot.Plot.Add.Marker(SampleData.X[i], Y(y));
        _marker.MarkerSize = 12;
        var f = _options.Format;
        _hover.Text = $"{SampleData.Months[i]:MMM yyyy}  gross {f(SampleData.Gross[i])}  debt {f(SampleData.Debt[i])}  net {f(SampleData.Net[i])}";
        AutomationProperties.SetHelpText(_plot, _hover.Text);
        _plot.Refresh();
    }
}
