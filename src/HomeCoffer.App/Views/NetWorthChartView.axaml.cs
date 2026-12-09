using System.ComponentModel;
using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using HomeCoffer.App.Resources;
using HomeCoffer.App.ViewModels;
using HomeCoffer.Domain.Snapshots;
using ScottPlot;
using ScottPlot.Avalonia;

namespace HomeCoffer.App.Views;

/// <summary>Draws <see cref="NetWorthChartViewModel"/> with ScottPlot: gross, net and optional debt lines over dates.</summary>
public partial class NetWorthChartView : UserControl
{
    private readonly AvaPlot _plot = new() { Focusable = true };
    private NetWorthChartViewModel? _model;
    private int _selected = -1;
    private ScottPlot.Plottables.Marker? _marker;

    public NetWorthChartView()
    {
        InitializeComponent();
        PlotHost.Content = _plot;
        _plot.UserInputProcessor.Disable();
        _plot.PointerMoved += (_, e) =>
        {
            if (Points.Count == 0)
            {
                return;
            }

            var p = e.GetPosition(_plot);
            var scale = (float)(TopLevel.GetTopLevel(this)?.RenderScaling ?? 1);
            Select(Nearest(_plot.Plot.GetCoordinates(new Pixel((float)p.X * scale, (float)p.Y * scale)).X));
        };
        _plot.KeyDown += (_, e) =>
        {
            if (Points.Count == 0 || e.Key is not (Key.Left or Key.Right))
            {
                return;
            }

            var from = _selected < 0 ? Points.Count - 1 : _selected;
            Select(Math.Clamp(from + (e.Key == Key.Right ? 1 : -1), 0, Points.Count - 1));
            e.Handled = true;
        };
        DataContextChanged += (_, _) => Attach();
    }

    private IReadOnlyList<NetWorthPoint> Points => _model?.Points ?? [];

    private void Attach()
    {
        if (_model is not null)
        {
            _model.PropertyChanged -= OnModelChanged;
        }

        _model = DataContext as NetWorthChartViewModel;
        if (_model is not null)
        {
            _model.PropertyChanged += OnModelChanged;
        }

        Redraw();
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(NetWorthChartViewModel.Points) or nameof(NetWorthChartViewModel.ShowDebt) or nameof(NetWorthChartViewModel.IsLog))
        {
            Redraw();
        }
    }

    private void OnToggleTable(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (_model is { } model)
        {
            model.ShowTable = !model.ShowTable;
        }
    }

    private static double X(NetWorthPoint p) => p.Date.ToDateTime(TimeOnly.MinValue).ToOADate();

    private int Nearest(double x)
    {
        var best = 0;
        for (var i = 1; i < Points.Count; i++)
        {
            if (Math.Abs(X(Points[i]) - x) < Math.Abs(X(Points[best]) - x))
            {
                best = i;
            }
        }

        return best;
    }

    private void Redraw()
    {
        var plot = _plot.Plot;
        plot.Clear();
        _selected = -1;
        _marker = null;
        if (_model is not { } model || Points.Count < 2)
        {
            _plot.Refresh();
            return;
        }

        var log = model.IsLog;
        AddLine(Points, p => p.Gross, "#2F7D9E", 1.5f, LinePattern.Solid, Strings.Chart_Gross, log);
        AddLine(Points, p => p.Net, "#1E3A5F", 3.5f, LinePattern.Solid, Strings.Chart_Net, log);
        if (model.ShowDebt)
        {
            AddLine(Points, p => p.Debt, "#B91C1C", 1.5f, LinePattern.Dashed, Strings.Chart_Debt, log);
        }

        plot.Axes.DateTimeTicksBottom();
        // ScottPlot renders on its own thread: capture plain values, never touch controls in the formatter.
        var ticks = new ScottPlot.TickGenerators.NumericAutomatic
        {
            LabelFormatter = v => Compact(log ? Math.Pow(10, v) : v),
        };
        if (log)
        {
            ticks.MinorTickGenerator = new ScottPlot.TickGenerators.LogMinorTickGenerator();
            ticks.IntegerTicksOnly = true;
        }

        plot.Axes.Left.TickGenerator = ticks;
        plot.ShowLegend(Alignment.UpperLeft);
        plot.Axes.AutoScale();
        AutomationProperties.SetName(_plot, model.SummaryText);
        _plot.Refresh();
    }

    private void AddLine(IReadOnlyList<NetWorthPoint> points, Func<NetWorthPoint, decimal> value, string color, float width,
        LinePattern pattern, string name, bool log)
    {
        var shown = points.Where(p => !log || value(p) > 0).ToArray();
        if (shown.Length == 0)
        {
            return;
        }

        var xs = shown.Select(X).ToArray();
        var ys = shown.Select(p => log ? Math.Log10((double)value(p)) : (double)value(p)).ToArray();
        var line = _plot.Plot.Add.Scatter(xs, ys);
        line.LegendText = name;
        line.LineWidth = width;
        line.LinePattern = pattern;
        line.Color = Color.FromHex(color);
        line.MarkerSize = 4;
    }

    private static string Compact(double v) => Math.Abs(v) switch
    {
        >= 1_000_000_000 => (v / 1_000_000_000).ToString("0.##", CultureInfo.CurrentCulture) + "B",
        >= 1_000_000 => (v / 1_000_000).ToString("0.##", CultureInfo.CurrentCulture) + "M",
        >= 1_000 => (v / 1_000).ToString("0.##", CultureInfo.CurrentCulture) + "k",
        _ => v.ToString("0.##", CultureInfo.CurrentCulture),
    };

    private void Select(int index)
    {
        if (_model is not { } model || index == _selected)
        {
            return;
        }

        _selected = index;
        Hover.Text = model.HoverText(Points[index]);
        AutomationProperties.SetHelpText(_plot, Hover.Text);
        if (_marker is not null)
        {
            _plot.Plot.Remove(_marker);
        }

        var net = (double)Points[index].Net;
        if (!model.IsLog || net > 0)
        {
            _marker = _plot.Plot.Add.Marker(X(Points[index]), model.IsLog ? Math.Log10(net) : net);
            _marker.MarkerSize = 12;
            _marker.Color = Color.FromHex("#1E3A5F");
        }

        _plot.Refresh();
    }
}
