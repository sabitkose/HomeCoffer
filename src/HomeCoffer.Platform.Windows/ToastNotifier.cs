using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text;
using HomeCoffer.Platform.Notifications;
using Microsoft.Win32;

namespace HomeCoffer.Platform.Windows;

/// <summary>
/// A toast raised through Windows PowerShell, so the app needs no Windows-specific target framework or package. The
/// app id is registered for the current user; clicks are not reported.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class ToastNotifier : INotifier
{
    private const string AppId = "HomeCoffer";

    // Constant script; the texts arrive in environment variables and are added as XML text nodes.
    private const string Script = """
        $ErrorActionPreference = 'Stop'
        $null = [Windows.UI.Notifications.ToastNotificationManager, Windows.UI.Notifications, ContentType = WindowsRuntime]
        $xml = [Windows.UI.Notifications.ToastNotificationManager]::GetTemplateContent([Windows.UI.Notifications.ToastTemplateType]::ToastText02)
        $text = $xml.GetElementsByTagName('text')
        $null = $text.Item(0).AppendChild($xml.CreateTextNode($env:HOMECOFFER_TITLE))
        $null = $text.Item(1).AppendChild($xml.CreateTextNode($env:HOMECOFFER_BODY))
        [Windows.UI.Notifications.ToastNotificationManager]::CreateToastNotifier('HomeCoffer').Show([Windows.UI.Notifications.ToastNotification]::new($xml))
        """;

    public async Task ShowAsync(string title, string body, Action? clicked)
    {
        using (var key = Registry.CurrentUser.CreateSubKey(@"Software\Classes\AppUserModelId\" + AppId))
        {
            key.SetValue("DisplayName", "HomeCoffer");
        }

        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        start.ArgumentList.Add("-NoProfile");
        start.ArgumentList.Add("-NonInteractive");
        start.ArgumentList.Add("-EncodedCommand");
        start.ArgumentList.Add(Convert.ToBase64String(Encoding.Unicode.GetBytes(Script)));
        start.Environment["HOMECOFFER_TITLE"] = title;
        start.Environment["HOMECOFFER_BODY"] = body;
        using var process = Process.Start(start) ?? throw new InvalidOperationException("PowerShell did not start.");
        await process.WaitForExitAsync().ConfigureAwait(false);
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException("The toast could not be shown.");
        }
    }
}
