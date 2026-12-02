using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using HomeCoffer.Spike.Ui;

namespace HomeCoffer.Spike.Mobile;

/// <summary>
/// The shared spike views in tabs, to see how the payment grid and the chart behave on a touch screen.
/// Keeps content out of the status bar, camera cutout and gesture bar (Android draws edge to edge).
/// </summary>
public sealed class MobileView : UserControl
{
    private IInsetsManager? _insets;

    public MobileView()
    {
        var tabs = new TabControl
        {
            Items =
            {
                new TabItem { Header = "Grid", Content = new PaymentGridView() },
                new TabItem { Header = "Chart", Content = new ScottPlotChartsView() },
                new TabItem { Header = "Checks", Content = new ChecksView() },
            },
        };
        AutomationProperties.SetName(tabs, "Spike sections");
        Content = tabs;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _insets = TopLevel.GetTopLevel(this)?.InsetsManager;
        if (_insets is null) return;
        _insets.SafeAreaChanged += OnSafeAreaChanged;
        Padding = _insets.SafeAreaPadding;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_insets is not null) _insets.SafeAreaChanged -= OnSafeAreaChanged;
        _insets = null;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnSafeAreaChanged(object? sender, SafeAreaChangedArgs e) => Padding = e.SafeAreaPadding;
}
