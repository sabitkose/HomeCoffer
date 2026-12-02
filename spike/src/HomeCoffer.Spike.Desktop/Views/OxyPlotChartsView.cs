using Avalonia.Automation;
using Avalonia.Controls;
using HomeCoffer.Spike.Ui;
using OxyPlot;
using OxyPlot.Annotations;
using OxyPlot.Axes;
using OxyPlot.Legends;
using OxyPlot.Series;
using PlotView = OxyPlot.Avalonia.PlotView;

namespace HomeCoffer.Spike.Desktop.Views;

/// <summary>Dashboard history chart built with OxyPlot (native log axis and tracker).</summary>
public sealed class OxyPlotChartsView : DockPanel
{
    private readonly PlotView _view = new() { Focusable = true };
    private readonly ChartOptionsBar _options = new();

    public OxyPlotChartsView()
    {
        AutomationProperties.SetName(_view, "Net worth history chart");
        SetDock(_options, Dock.Top);
        Children.AddRange([_options, _view]);
        _options.Changed += Rebuild;
        Rebuild();
    }

    private void Rebuild()
    {
        var model = new PlotModel();
        model.Legends.Add(new Legend { LegendPosition = LegendPosition.TopLeft });
        model.Axes.Add(new DateTimeAxis { Position = AxisPosition.Bottom, StringFormat = "MMM yy" });
        Axis y = _options.IsLog ? new LogarithmicAxis() : new LinearAxis();
        y.Position = AxisPosition.Left;
        var hidden = _options.IsHidden;
        y.LabelFormatter = v => ChartOptionsBar.Format(v, hidden);
        if (!_options.IsStacked)
            y.Maximum = Math.Max(SampleData.Target, SampleData.Gross.Max()) * 1.05; // keep the target line in view
        y.MajorGridlineStyle = LineStyle.Dot;
        model.Axes.Add(y);

        // Tracker text follows "hide amounts" too.
        var tracker = _options.IsHidden ? "{0}\n{2:MMM yyyy}\n••••" : "{0}\n{2:MMM yyyy}\n{4:N0}";

        if (_options.IsStacked)
        {
            var lower = new double[SampleData.X.Length];
            for (var k = 0; k < SampleData.Classes.Length; k++)
            {
                var area = new AreaSeries { Title = SampleData.Classes[k], TrackerFormatString = tracker };
                var upper = lower.Zip(SampleData.Subtotals[k], (a, b) => a + b).ToArray();
                for (var i = 0; i < upper.Length; i++)
                {
                    area.Points.Add(new DataPoint(SampleData.X[i], upper[i]));
                    area.Points2.Add(new DataPoint(SampleData.X[i], Math.Max(lower[i], 1)));
                }
                model.Series.Add(area);
                lower = upper;
            }
        }
        else
        {
            model.Series.Add(Line("Gross", SampleData.Gross, 1.5, LineStyle.Solid, tracker));
            model.Series.Add(Line("Net", SampleData.Net, 3.5, LineStyle.Solid, tracker));
            model.Series.Add(Line("Debt", SampleData.Debt, 1.5, LineStyle.Dash, tracker));
            model.Series.Add(Line("Liquid net", SampleData.LiquidNet, 1.5, LineStyle.Dot, tracker));
            model.Annotations.Add(new LineAnnotation
            {
                Type = LineAnnotationType.Horizontal, Y = SampleData.Target, LineStyle = LineStyle.Dash, Text = "Target",
            });
        }

        _view.Model = model;
    }

    private static LineSeries Line(string title, double[] values, double width, LineStyle style, string tracker)
    {
        var s = new LineSeries
        {
            Title = title, StrokeThickness = width, LineStyle = style,
            MarkerType = MarkerType.Circle, MarkerSize = 2.5, TrackerFormatString = tracker,
        };
        for (var i = 0; i < values.Length; i++)
            s.Points.Add(new DataPoint(SampleData.X[i], values[i]));
        return s;
    }
}
