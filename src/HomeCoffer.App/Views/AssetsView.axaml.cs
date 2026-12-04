using Avalonia.Controls;

namespace HomeCoffer.App.Views;

public partial class AssetsView : UserControl
{
    public AssetsView() => InitializeComponent();

    // A dialog is created when Dialog is set: put the keyboard focus in its first field.
    /// <summary>The amount takes the first focus of a trade dialog only while the quantity box is hidden.</summary>
    private void OnTradeAmountAttached(object? sender, Avalonia.VisualTreeAttachmentEventArgs e)
    {
        if (sender is TextBox { DataContext: ViewModels.TradeEditorViewModel { HasQuantity: false } })
        {
            OnFirstFieldAttached(sender, e);
        }
    }

    private void OnFirstFieldAttached(object? sender, Avalonia.VisualTreeAttachmentEventArgs e)
    {
        if (sender is TextBox box)
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(() => box.Focus(), Avalonia.Threading.DispatcherPriority.Input);
        }
    }
}
