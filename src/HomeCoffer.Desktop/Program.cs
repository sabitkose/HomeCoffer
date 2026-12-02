using Avalonia;

namespace HomeCoffer.Desktop;

internal static class Program
{
    // Do not touch Avalonia APIs before AppMain: nothing is initialized yet.
    [STAThread]
    public static void Main(string[] args) => BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App.App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
