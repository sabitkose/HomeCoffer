using System.Globalization;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using HomeCoffer.Spike.Desktop.Platform;

namespace HomeCoffer.Spike.Desktop.Views;

/// <summary>Tray, native notification, autostart and regional format checks.</summary>
public sealed class PlatformView : ScrollViewer
{
    private readonly INotifier _notifier = Notifier.Create();
    private readonly TextBlock _log = new() { TextWrapping = Avalonia.Media.TextWrapping.Wrap };

    public PlatformView()
    {
        var now = new Button { Content = "Send notification now" };
        now.Click += async (_, _) => await Notify("Payment due soon", "Rent: 17,000 due on the 5th");

        var later = new Button { Content = "Send in 10 s (close the window first to test from tray)" };
        later.Click += (_, _) =>
        {
            Log("Notification scheduled in 10 s.");
            DispatcherTimer.RunOnce(async () => await Notify("Payment due soon", "Sent while the window was hidden"), TimeSpan.FromSeconds(10));
        };

        var locked = new Button { Content = "Send locked-mode notification (no amounts)" };
        locked.Click += async (_, _) => await Notify("Payment due soon", "Rent payment is due soon");

        var autostart = new CheckBox { Content = "Start at login (minimized to tray)", IsChecked = Autostart.IsEnabled };
        autostart.IsCheckedChanged += (_, _) =>
        {
            try
            {
                Autostart.Set(autostart.IsChecked == true);
                Log($"Autostart {(Autostart.IsEnabled ? "enabled" : "disabled")}: {Autostart.Location}");
            }
            catch (Exception ex) { Log($"Autostart failed: {ex.Message}"); }
        };

        var c = CultureInfo.CurrentCulture;
        var region = $"Culture {c.Name} | date {DateTime.Today:d} | number {1234567.89:N2} | first day of week {c.DateTimeFormat.FirstDayOfWeek} | UI culture {CultureInfo.CurrentUICulture.Name}";

        Content = new StackPanel
        {
            Margin = new(16),
            Spacing = 12,
            Children =
            {
                Header("Tray"),
                new TextBlock { Text = "Close the window: the app must keep running in the tray. Use the tray icon menu to show it again or quit.", TextWrapping = Avalonia.Media.TextWrapping.Wrap },
                Header($"Notifications ({_notifier.Backend})"),
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { now, later, locked } },
                Header("Autostart"),
                autostart,
                new TextBlock { Text = $"Location: {Autostart.Location}" },
                Header("Regional formats (from OS)"),
                new TextBlock { Text = region },
                Header("Log"),
                _log,
            },
        };
    }

    private static TextBlock Header(string text) => new() { Text = text, FontSize = 18, FontWeight = Avalonia.Media.FontWeight.SemiBold };

    private async Task Notify(string title, string body)
    {
        try
        {
            await _notifier.ShowAsync(title, body);
            Log($"Notification sent via {_notifier.Backend}.");
        }
        catch (Exception ex) { Log($"Notification failed: {ex.GetType().Name}: {ex.Message}"); }
    }

    private void Log(string line) => _log.Text = $"{DateTime.Now:T}  {line}\n{_log.Text}";
}
