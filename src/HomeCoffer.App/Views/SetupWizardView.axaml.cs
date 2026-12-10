using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using HomeCoffer.App.ViewModels;

namespace HomeCoffer.App.Views;

public partial class SetupWizardView : UserControl
{
    public SetupWizardView() => InitializeComponent();

    private async void CopyKey(object? sender, RoutedEventArgs e)
    {
        if (DataContext is SetupWizardViewModel { RecoveryKey: { } key } && TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
        {
            await clipboard.SetTextAsync(key);
        }
    }
}
