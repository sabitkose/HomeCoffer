using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using HomeCoffer.App.ViewModels;

namespace HomeCoffer.App.Views;

public partial class BackupView : UserControl
{
    public BackupView() => InitializeComponent();

    private async void CopyKey(object? sender, RoutedEventArgs e)
    {
        if (DataContext is BackupViewModel { RecoveryKey: { } key } && TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
        {
            await clipboard.SetTextAsync(key);
        }
    }
}
