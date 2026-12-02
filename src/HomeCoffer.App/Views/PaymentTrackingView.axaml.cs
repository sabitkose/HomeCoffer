using Avalonia.Controls;
using Avalonia.Threading;

namespace HomeCoffer.App.Views;

public partial class PaymentTrackingView : UserControl
{
    public PaymentTrackingView() => InitializeComponent();

    // The item dialog is created when Editor is set: put the keyboard focus in its Name field.
    private void OnEditorNameAttached(object? sender, Avalonia.VisualTreeAttachmentEventArgs e)
    {
        if (sender is TextBox box)
        {
            Dispatcher.UIThread.Post(() => box.Focus(), DispatcherPriority.Input);
        }
    }
}
