using System.Diagnostics;
using HomeCoffer.Platform.Notifications;

namespace HomeCoffer.Platform.MacOS;

/// <summary>
/// AppleScript's "display notification": works without a signed app bundle, but the notification is attributed to
/// Script Editor and clicks are not reported.
/// </summary>
public sealed class AppleScriptNotifier : INotifier
{
    public async Task ShowAsync(string title, string body, Action? clicked)
    {
        // The texts are passed as arguments, never as part of the script.
        var start = new ProcessStartInfo("/usr/bin/osascript") { UseShellExecute = false };
        foreach (var argument in new[]
        {
            "-e", "on run argv", "-e", "display notification (item 2 of argv) with title (item 1 of argv)", "-e", "end run",
            title, body,
        })
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start) ?? throw new InvalidOperationException("osascript did not start.");
        await process.WaitForExitAsync().ConfigureAwait(false);
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException("osascript failed.");
        }
    }
}
