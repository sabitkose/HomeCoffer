namespace HomeCoffer.Spike.Desktop.Platform;

/// <summary>Native OS notification. One implementation per OS, chosen at startup.</summary>
public interface INotifier
{
    string Backend { get; }
    Task ShowAsync(string title, string body);
}

public static class Notifier
{
    public static INotifier Create() =>
        OperatingSystem.IsLinux() ? new LinuxNotifier()
        : OperatingSystem.IsWindows() ? new WindowsNotifier()
        : OperatingSystem.IsMacOS() ? new MacNotifier()
        : throw new PlatformNotSupportedException();
}
