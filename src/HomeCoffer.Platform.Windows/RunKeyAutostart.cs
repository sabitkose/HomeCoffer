using System.Runtime.Versioning;
using HomeCoffer.Platform.Startup;
using Microsoft.Win32;

namespace HomeCoffer.Platform.Windows;

/// <summary>A value under the current user's Run key.</summary>
[SupportedOSPlatform("windows")]
public sealed class RunKeyAutostart(string executable) : IAutostart
{
    public void Apply(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
        if (enabled)
        {
            key.SetValue("HomeCoffer", $"\"{executable}\" {IAutostart.MinimizedArgument}");
        }
        else
        {
            key.DeleteValue("HomeCoffer", throwOnMissingValue: false);
        }
    }
}
