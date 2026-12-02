using System.Runtime.Versioning;

namespace HomeCoffer.Spike.Desktop.Platform;

/// <summary>Start-at-login registration per OS. The app is launched with --minimized (tray only).</summary>
public static class Autostart
{
    private const string Id = "homecoffer-spike";

    private static string Executable =>
        Environment.ProcessPath ?? throw new InvalidOperationException("Process path unknown");

    public static string Location =>
        OperatingSystem.IsLinux() ? LinuxFile
        : OperatingSystem.IsMacOS() ? MacFile
        : OperatingSystem.IsWindows() ? @"HKCU\Software\Microsoft\Windows\CurrentVersion\Run\" + Id
        : "unsupported";

    public static bool IsEnabled =>
        OperatingSystem.IsWindows() ? WindowsIsEnabled()
        : File.Exists(OperatingSystem.IsLinux() ? LinuxFile : MacFile);

    public static void Set(bool enabled)
    {
        if (OperatingSystem.IsWindows()) { WindowsSet(enabled); return; }
        var file = OperatingSystem.IsLinux() ? LinuxFile : MacFile;
        if (!enabled) { File.Delete(file); return; }
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, OperatingSystem.IsLinux() ? LinuxEntry() : MacEntry());
    }

    // Linux: XDG autostart spec.
    private static string LinuxFile => Path.Combine(
        Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } x ? x
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config"),
        "autostart", Id + ".desktop");

    private static string LinuxEntry() => $"""
        [Desktop Entry]
        Type=Application
        Name=HomeCoffer spike
        Exec="{Executable}" --minimized
        X-GNOME-Autostart-enabled=true
        """;

    // macOS: per-user LaunchAgent.
    private static string MacFile => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "LaunchAgents", "org.homecoffer.spike.plist");

    private static string MacEntry() => $"""
        <?xml version="1.0" encoding="UTF-8"?>
        <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
        <plist version="1.0"><dict>
          <key>Label</key><string>org.homecoffer.spike</string>
          <key>ProgramArguments</key><array><string>{System.Security.SecurityElement.Escape(Executable)}</string><string>--minimized</string></array>
          <key>RunAtLoad</key><true/>
        </dict></plist>
        """;

    // Windows: HKCU Run key.
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    [SupportedOSPlatform("windows")]
    private static bool WindowsIsEnabled()
    {
        using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(Id) is not null;
    }

    [SupportedOSPlatform("windows")]
    private static void WindowsSet(bool enabled)
    {
        using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled) key.SetValue(Id, $"\"{Executable}\" --minimized");
        else key.DeleteValue(Id, throwOnMissingValue: false);
    }
}
