using DesktopNotifications;
using DesktopNotifications.Windows;

namespace HomeCoffer.Spike.Desktop.Platform;

/// <summary>Windows toast notifications through DesktopNotifications.Windows.</summary>
public sealed class WindowsNotifier : INotifier
{
    private WindowsNotificationManager? _manager;

    public string Backend => "Windows toast (DesktopNotifications.Windows)";

    public async Task ShowAsync(string title, string body)
    {
        if (_manager is null)
        {
            _manager = new WindowsNotificationManager();
            await _manager.Initialize();
        }
        await _manager.ShowNotification(new Notification { Title = title, Body = body }, expirationTime: null);
    }
}
