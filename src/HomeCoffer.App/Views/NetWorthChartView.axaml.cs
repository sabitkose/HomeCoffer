using System.ComponentModel;
using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.App.Theming;
using HomeCoffer.App.ViewModels;
using HomeCoffer.Domain.Snapshots;
using ScottPlot;
using ScottPlot.Avalonia;

namespace HomeCoffer.App.Views;

/// <summary>Draws <see cref="NetWorthChartViewModel"/> with ScottPlot: lines, stacked areas or percent lines over dates.</summary>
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
            if (Marks.Count == 0)
            {
                return;
            }

            var p = e.GetPosition(_plot);
            var scale = (float)(TopLevel.GetTopLevel(this)?.RenderScaling ?? 1);
            Select(Nearest(_plot.Plot.GetCoordinates(new Pixel((float)p.X * scale, (float)p.Y * scale)).X));
        };
        _plot.PointerPressed += (_, e) =>
        {
            if (Marks.Count == 0 || !e.GetCurrentPoint(_plot).Properties.IsLeftButtonPressed)
            {
                return;
            }

            var p = e.GetPosition(_plot);
            var scale = (float)(TopLevel.GetTopLevel(this)?.RenderScaling ?? 1);
            _model?.Open(Nearest(_plot.Plot.GetCoordinates(new Pixel((float)p.X * scale, (float)p.Y * scale)).X));
        };
        _plot.KeyDown += (_, e) =>
        {
            if (Marks.Count == 0 || e.Key is not (Key.Left or Key.Right or Key.Enter))
            {
                return;
            }

            if (e.Key == Key.Enter)
            {
                if (_selected >= 0)
                {
                    _model?.Open(_selected);
                }
            }
            else
            {
                var from = _selected < 0 ? Marks.Count - 1 : _selected;
                Select(Math.Clamp(from + (e.Key == Key.Right ? 1 : -1), 0, Marks.Count - 1));
            }

            e.Handled = true;
        };
        DataContextChanged += (_, _) => Attach();
        // the plot paints its own colours, so it is drawn again when the theme changes
        ActualThemeVariantChanged += (_, _) => Redraw();
        AttachedToVisualTree += (_, _) =>
        {
            AppTheme.Changed += OnThemeChanged;
            Redraw();
        };
        DetachedFromVisualTree += (_, _) => AppTheme.Changed -= OnThemeChanged;
    }

    private void OnThemeChanged(object? sender, EventArgs e) => Redraw();

    private Color Themed(string name) => Color.FromHex(ThemePalette.Hex(name, AppTheme.Look(ActualThemeVariant), AppTheme.ColorBlind));

    private void ApplyPlotColors()
    {
        var plot = _plot.Plot;
        plot.FigureBackground.Color = Themed("Surface");
        plot.DataBackground.Color = Themed("Surface");
        plot.Axes.Color(Themed("TextMuted"));
        plot.Grid.MajorLineColor = Themed("Border").WithAlpha(0.35);
        plot.Legend.BackgroundColor = Themed("Surface");
        plot.Legend.FontColor = Themed("Text");
        plot.Legend.OutlineColor = Themed("BorderStrong");
    }

    private IReadOnlyList<NetWorthPoint> Points => _model?.Points ?? [];

    private IReadOnlyList<ChartMark> Marks => _model?.Marks ?? [];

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
        if (e.PropertyName is nameof(NetWorthChartViewModel.Marks) or nameof(NetWorthChartViewModel.ShowDebt) or nameof(NetWorthChartViewModel.ShowLiquid)
            or nameof(NetWorthChartViewModel.IsLog))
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

    private static double X(DateOnly date) => date.ToDateTime(TimeOnly.MinValue).ToOADate();

    private int Nearest(double x)
    {
        var best = 0;
        for (var i = 1; i < Marks.Count; i++)
        {
            if (Math.Abs(X(Marks[i].Date) - x) < Math.Abs(X(Marks[best].Date) - x))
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
        if (_model is not { } model || !model.HasChart)
        {
            _plot.Refresh();
            return;
        }

        var log = model.IsLog && model.IsSingle;
        if (model.IsCompare)
        {
            DrawComparison(model);
        }
        else if (model.IsBreakdown)
        {
            DrawBreakdown(model);
        }
        else
        {
            AddLine(Points, p => p.Gross, "ChartGross", 1.5f, LinePattern.Solid, Strings.Chart_Gross, log);
            if (!model.IsFiltered)
            {
                AddLine(Points, p => p.Net, "ChartNet", 3.5f, LinePattern.Solid, Strings.Chart_Net, log);
            }

            if (model.ShowDebt && model.CanDebt)
            {
                AddLine(Points, p => p.Debt, "ChartDebt", 1.5f, LinePattern.Dashed, Strings.Chart_Debt, log);
            }

            if (model.ShowLiquid && model.CanDebt)
            {
                AddLine(Points, p => p.LiquidNet, "ChartLiquid", 2f, LinePattern.Dotted, Strings.Chart_LiquidNet, log);
            }

            foreach (var goal in model.GoalLines.Where(g => !log || g.Target > 0))
            {
                var line = plot.Add.HorizontalLine(log ? Math.Log10((double)goal.Target) : (double)goal.Target);
                line.LegendText = goal.Label;
                line.LineWidth = 1.5f;
                line.LinePattern = LinePattern.Dashed;
                line.Color = Themed("ChartGoal");
            }
        }

        plot.Axes.DateTimeTicksBottom();
        // ScottPlot renders on its own thread: capture plain values, never touch controls in the formatter.
        var percent = model.IsCompare;
        var hidden = DisplayText.HideAmounts;
        var ticks = new ScottPlot.TickGenerators.NumericAutomatic
        {
            LabelFormatter = v => percent ? Compact(v) + "%" : hidden ? "" : Compact(log ? Math.Pow(10, v) : v),
        };
        if (log)
        {
            ticks.MinorTickGenerator = new ScottPlot.TickGenerators.LogMinorTickGenerator();
            ticks.IntegerTicksOnly = true;
        }

        plot.Axes.Left.TickGenerator = ticks;
        ApplyPlotColors(); // after DateTimeTicksBottom, which makes a new axis
        plot.ShowLegend(Alignment.UpperLeft);
        plot.Axes.AutoScale();
        AutomationProperties.SetName(_plot, model.SummaryText);
        _plot.Refresh();
    }

    private static readonly string[] Palette = ["Chart1", "Chart2", "Chart3", "Chart4", "Chart5", "Chart6", "Chart7", "Chart8"];

    private static readonly LinePattern[] Patterns = [LinePattern.Solid, LinePattern.Dashed, LinePattern.Dotted];

    private void DrawComparison(NetWorthChartViewModel model)
    {
        var index = 0;
        foreach (var line in model.Lines)
        {
            var scatter = _plot.Plot.Add.Scatter(line.Points.Select(p => X(p.Date)).ToArray(), line.Points.Select(p => (double)p.Percent).ToArray());
            scatter.LegendText = model.UnitTitle(line.Unit);
            scatter.LineWidth = 2.5f;
            scatter.LinePattern = Patterns[index % Patterns.Length];
            scatter.Color = Themed(Palette[index % Palette.Length]);
            scatter.MarkerSize = 4;
            index++;
        }
    }

    /// <summary>Money, investments, valuables and receivables stacked on top of each other.</summary>
    private void DrawBreakdown(NetWorthChartViewModel model)
    {
        var xs = Points.Select(p => X(p.Date)).ToArray();
        var bands = new (string Name, string Color, Func<NetWorthPoint, decimal> Value)[]
        {
            (Strings.Chart_Money, "ChartGross", p => p.MoneyAssets),
            (Strings.Chart_Investments, "Chart2", p => p.Investments),
            (Strings.Chart_Valuables, "Chart4", p => p.Valuables),
            (Strings.Chart_Receivables, "Chart3", p => p.Receivables),
        };
        var lower = new double[xs.Length];
        foreach (var (name, color, value) in bands)
        {
            var upper = lower.Select((l, i) => l + (double)value(Points[i])).ToArray();
            var fill = _plot.Plot.Add.FillY(xs, lower, upper);
            fill.LegendText = name;
            fill.FillColor = Themed(color).WithAlpha(0.75);
            fill.LineColor = Themed(color);
            lower = upper;
        }
    }

    private void AddLine(IReadOnlyList<NetWorthPoint> points, Func<NetWorthPoint, decimal> value, string color, float width,
        LinePattern pattern, string name, bool log)
    {
        var shown = points.Where(p => !log || value(p) > 0).ToArray();
        if (shown.Length == 0)
        {
            return;
        }

        var xs = shown.Select(p => X(p.Date)).ToArray();
        var ys = shown.Select(p => log ? Math.Log10((double)value(p)) : (double)value(p)).ToArray();
        var line = _plot.Plot.Add.Scatter(xs, ys);
        line.LegendText = name;
        line.LineWidth = width;
        line.LinePattern = pattern;
        line.Color = Themed(color);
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
        if (_model is not { } model || index == _selected || index >= Marks.Count)
        {
            return;
        }

        _selected = index;
        Hover.Text = model.HoverAt(index);
        AutomationProperties.SetHelpText(_plot, Hover.Text);
        if (_marker is not null)
        {
            _plot.Plot.Remove(_marker);
            _marker = null;
        }

        var y = MarkerY(model, index);
        if (y is { } value)
        {
            _marker = _plot.Plot.Add.Marker(X(Marks[index].Date), value);
            _marker.MarkerSize = 12;
            _marker.Color = Themed("ChartNet");
        }

        _plot.Refresh();
    }

    /// <summary>Where the selection dot sits: on the net line, the stack's top, or the first unit's percentage; null when off the log scale.</summary>
    private double? MarkerY(NetWorthChartViewModel model, int index)
    {
        if (model.IsCompare)
        {
            var date = Marks[index].Date;
            return model.Lines.Select(l => l.Points.FirstOrDefault(p => p.Date == date)).FirstOrDefault(p => p is not null) is { } hit ? (double)hit.Percent : null;
        }

        var point = Points[index];
        var value = (double)(model.IsBreakdown || model.IsFiltered ? point.Gross : point.Net);
        return !model.IsLog || !model.IsSingle ? value : value > 0 ? Math.Log10(value) : null;
    }
}
