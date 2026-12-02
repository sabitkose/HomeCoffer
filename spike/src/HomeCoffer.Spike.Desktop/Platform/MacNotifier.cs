using System.Diagnostics;

namespace HomeCoffer.Spike.Desktop.Platform;

/// <summary>
/// Spike fallback only: AppleScript "display notification". The notification is attributed to
/// Script Editor, not the app. The product needs UNUserNotificationCenter from a signed .app bundle.
/// </summary>
public sealed class MacNotifier : INotifier
{
    public string Backend => "osascript fallback (not product-grade)";

    public async Task ShowAsync(string title, string body)
    {
        var psi = new ProcessStartInfo("osascript") { UseShellExecute = false };
        psi.ArgumentList.Add("-e");
        psi.ArgumentList.Add($"display notification {Quote(body)} with title {Quote(title)}");
        using var p = Process.Start(psi) ?? throw new InvalidOperationException("osascript did not start");
        await p.WaitForExitAsync();
    }

    private static string Quote(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
}
