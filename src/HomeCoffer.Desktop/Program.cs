using Avalonia;
using Avalonia.Threading;
using HomeCoffer.Data;
using HomeCoffer.Platform;
using HomeCoffer.Platform.Linux;
using HomeCoffer.Platform.MacOS;
using HomeCoffer.Platform.Startup;
using HomeCoffer.Platform.Windows;

namespace HomeCoffer.Desktop;

internal static class Program
{
    // Do not touch Avalonia APIs before AppMain: nothing is initialized yet.
    [STAThread]
    public static void Main(string[] args)
    {
        var directory = Path.GetDirectoryName(BudgetDatabase.DefaultPath)!;
        using var instance = SingleInstance.TryAcquire(directory);
        if (instance is null)
        {
            if (!args.Contains(IAutostart.MinimizedArgument, StringComparer.Ordinal))
            {
                SingleInstance.RequestShow(directory);
            }

            return;
        }

        BuildAvaloniaApp()
            .AfterSetup(builder => instance.Listen(() => Dispatcher.UIThread.Post(() => (builder.Instance as App.App)?.ShowMainWindow())))
            .StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure(() => new App.App(CreatePlatform()))
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();

    private static PlatformServices CreatePlatform()
    {
        // Under "dotnet HomeCoffer.dll" the process is not the app, so there is nothing to register for login.
        var executable = Environment.ProcessPath is { } path && Path.GetFileNameWithoutExtension(path) != "dotnet" ? path : null;
        if (OperatingSystem.IsWindows())
        {
            return new PlatformServices(new ToastNotifier(), executable is null ? null : new RunKeyAutostart(executable));
        }

        if (OperatingSystem.IsMacOS())
        {
            return new PlatformServices(new AppleScriptNotifier(), executable is null ? null : new LaunchAgentAutostart(executable));
        }

        return OperatingSystem.IsLinux()
            ? new PlatformServices(new DBusNotifier(), executable is null ? null : new XdgAutostart(executable))
            : new PlatformServices();
    }
}
