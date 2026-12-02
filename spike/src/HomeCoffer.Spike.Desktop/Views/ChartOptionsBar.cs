using Avalonia.Controls;
using Avalonia.Layout;

namespace HomeCoffer.Spike.Desktop.Views;

/// <summary>Shared toggles for both chart candidates, matching the dashboard requirements.</summary>
internal sealed class ChartOptionsBar : StackPanel
{
    public readonly RadioButton Lines = new() { Content = "Single unit (lines)", IsChecked = true, GroupName = "view" };
    public readonly RadioButton Stacked = new() { Content = "Distribution (stacked area)", GroupName = "view" };
    public readonly CheckBox Log = new() { Content = "Logarithmic" };
    public readonly CheckBox Hide = new() { Content = "Hide amounts (Ctrl+Shift+H)" };
    public readonly TextBlock Info = new() { VerticalAlignment = VerticalAlignment.Center };

    public event Action? Changed;

    public ChartOptionsBar()
    {
        Orientation = Orientation.Horizontal;
        Spacing = 16;
        Margin = new(8);
        Children.AddRange([Lines, Stacked, Log, Hide, Info]);
        foreach (var t in new Avalonia.Controls.Primitives.ToggleButton[] { Lines, Stacked, Log, Hide })
            t.IsCheckedChanged += (_, _) => Changed?.Invoke();
    }

    public bool IsStacked => Stacked.IsChecked == true;
    public bool IsLog => Log.IsChecked == true;
    public bool IsHidden => Hide.IsChecked == true;

    public string Format(double v) => Format(v, IsHidden);

    /// <summary>
    /// Thread-safe formatter. Chart libraries may call label formatters on the render thread,
    /// so formatters must capture plain values, never read UI controls.
    /// </summary>
    public static string Format(double v, bool hidden) => hidden ? "••••" : v.ToString("N0");
}
