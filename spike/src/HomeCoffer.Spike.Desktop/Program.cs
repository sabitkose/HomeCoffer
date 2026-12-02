using Avalonia;

namespace HomeCoffer.Spike.Desktop;

internal static class Program
{
    // Do not touch Avalonia APIs before AppMain: nothing is initialized yet.
    [STAThread]
    public static void Main(string[] args)
    {
        // Avalonia warnings and binding errors go to stderr so platform problems are visible.
        System.Diagnostics.Trace.Listeners.Add(new System.Diagnostics.ConsoleTraceListener(useErrorStream: true));
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace(Avalonia.Logging.LogEventLevel.Warning);
}
