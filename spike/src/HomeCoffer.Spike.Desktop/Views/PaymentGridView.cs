using System.Diagnostics;
using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Layout;

namespace HomeCoffer.Spike.Desktop.Views;

/// <summary>
/// Stress test for the payment tracking screen: many items x 12 months, editable,
/// with keyboard navigation (arrows, Tab, Enter, F2) and a frozen name column.
/// </summary>
public sealed class PaymentGridView : DockPanel
{
    private readonly DataGrid _grid;
    private readonly TextBlock _status = new() { Margin = new(8), VerticalAlignment = VerticalAlignment.Center };

    public PaymentGridView()
    {
        _grid = new DataGrid
        {
            FrozenColumnCount = 1,
            CanUserReorderColumns = false,
            CanUserSortColumns = true,
            GridLinesVisibility = DataGridGridLinesVisibility.All,
            SelectionMode = DataGridSelectionMode.Extended,
        };
        AutomationProperties.SetName(_grid, "Payment tracking grid");

        _grid.Columns.Add(new DataGridTextColumn { Header = "Item", Binding = new ReflectionBinding(nameof(PaymentRow.Name)), Width = new DataGridLength(220) });
        var months = CultureInfo.CurrentCulture.DateTimeFormat.AbbreviatedMonthNames;
        for (var m = 0; m < 12; m++)
        {
            _grid.Columns.Add(new DataGridTextColumn
            {
                Header = months[m],
                Binding = new ReflectionBinding($"M{m + 1:00}") { StringFormat = "N0" },
                Width = new DataGridLength(90),
            });
        }
        _grid.Columns.Add(new DataGridTextColumn { Header = "Total", Binding = new ReflectionBinding(nameof(PaymentRow.Total)) { StringFormat = "N0" }, IsReadOnly = true, Width = new DataGridLength(110) });

        var bar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new(8) };
        foreach (var n in new[] { 100, 600, 2000, 10000 })
        {
            var b = new Button { Content = $"Load {n:N0} rows" };
            b.Click += (_, _) => Load(n);
            bar.Children.Add(b);
        }
        bar.Children.Add(_status);

        SetDock(bar, Dock.Top);
        Children.Add(bar);
        Children.Add(_grid);
        Load(600);
    }

    private void Load(int count)
    {
        var sw = Stopwatch.StartNew();
        var rnd = new Random(42);
        var rows = new List<PaymentRow>(count);
        for (var i = 0; i < count; i++)
        {
            var r = new PaymentRow { Name = $"Item {i + 1:0000}" };
            var baseAmount = rnd.Next(100, 20000);
            for (var m = 1; m <= 12; m++)
                r.Set(m, Math.Round(baseAmount * (decimal)(0.9 + rnd.NextDouble() * 0.2)));
            rows.Add(r);
        }
        _grid.ItemsSource = rows;
        // Measure until the grid has actually rendered once.
        Avalonia.Threading.Dispatcher.UIThread.Post(
            () => _status.Text = $"{count:N0} rows x 12 months bound and rendered in {sw.ElapsedMilliseconds} ms",
            Avalonia.Threading.DispatcherPriority.Background);
    }
}

public sealed class PaymentRow : System.ComponentModel.INotifyPropertyChanged
{
    private readonly decimal[] _m = new decimal[12];
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

    public string Name { get; set; } = "";
    public decimal Total => _m.Sum();

    public void Set(int month, decimal value) => _m[month - 1] = value;

    private void Update(int month, decimal value)
    {
        _m[month - 1] = value;
        PropertyChanged?.Invoke(this, new($"M{month:00}"));
        PropertyChanged?.Invoke(this, new(nameof(Total)));
    }

    public decimal M01 { get => _m[0]; set => Update(1, value); }
    public decimal M02 { get => _m[1]; set => Update(2, value); }
    public decimal M03 { get => _m[2]; set => Update(3, value); }
    public decimal M04 { get => _m[3]; set => Update(4, value); }
    public decimal M05 { get => _m[4]; set => Update(5, value); }
    public decimal M06 { get => _m[5]; set => Update(6, value); }
    public decimal M07 { get => _m[6]; set => Update(7, value); }
    public decimal M08 { get => _m[7]; set => Update(8, value); }
    public decimal M09 { get => _m[8]; set => Update(9, value); }
    public decimal M10 { get => _m[9]; set => Update(10, value); }
    public decimal M11 { get => _m[10]; set => Update(11, value); }
    public decimal M12 { get => _m[11]; set => Update(12, value); }
}
