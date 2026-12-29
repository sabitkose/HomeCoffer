using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using System.Globalization;
using HomeCoffer.App.Formatting;
using HomeCoffer.App.Resources;
using HomeCoffer.App.Setup;
using HomeCoffer.App.Theming;
using HomeCoffer.App.Views;
using HomeCoffer.Platform;
using HomeCoffer.Platform.Startup;

namespace HomeCoffer.App;

#pragma warning disable CA1001 // the tray icon lives as long as the process
public partial class App : Application
#pragma warning restore CA1001
{
    private readonly PlatformServices _platform;
    private MainWindow? _window;
    private TrayIcon? _tray;

    public App()
        : this(new PlatformServices())
    {
    }

    public App(PlatformServices platform) => _platform = platform ?? throw new ArgumentNullException(nameof(platform));

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        AppTheme.Apply(DeviceSettings.LoadTheme(DeviceSettings.DefaultPath), DeviceSettings.LoadColorBlind(DeviceSettings.DefaultPath));
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var language = DeviceSettings.LoadLanguage(DeviceSettings.DefaultPath)
                ?? DeviceSettings.DefaultLanguage(CultureInfo.CurrentUICulture);
            DeviceSettings.ApplyFormats(DeviceSettings.LoadRegion(DeviceSettings.DefaultPath), language);
            DeviceSettings.Apply(language);
            DisplayText.HideAmounts = DeviceSettings.LoadHideAmounts(DeviceSettings.DefaultPath);

            // The app lives on in the tray after its window is closed; only "Quit" (or the OS) ends it.
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var icon = AppIcon.Create();
            _window = new MainWindow(_platform, LocalizeTray) { Icon = icon };
            _window.Closed += (_, _) => desktop.Shutdown(); // closed for good (setup, open failure), not hidden
            desktop.Exit += (_, _) => _window.Release();
            AddTray(desktop, icon);

            // Started at login: stay in the tray. First run and errors always show the window.
            var minimized = desktop.Args?.Contains(IAutostart.MinimizedArgument, StringComparer.Ordinal) == true;
            if (!minimized || !_window.CanStayHidden)
            {
                desktop.MainWindow = _window;
            }

            if (this.TryGetFeature(typeof(IActivatableLifetime)) is IActivatableLifetime activatable)
            {
                activatable.Activated += (_, e) =>
                {
                    if (e.Kind == ActivationKind.Reopen) // a click on the macOS dock icon
                    {
                        ShowMainWindow();
                    }
                };
            }
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>Brings the window back from the tray.</summary>
    public void ShowMainWindow() => _window?.Reveal();

    private void AddTray(IClassicDesktopStyleApplicationLifetime desktop, WindowIcon icon)
    {
        var open = new NativeMenuItem();
        open.Click += (_, _) => ShowMainWindow();
        var quit = new NativeMenuItem();
        quit.Click += (_, _) => desktop.Shutdown();
        _tray = new TrayIcon { Icon = icon, Menu = new NativeMenu { Items = { open, new NativeMenuItemSeparator(), quit } } };
        _tray.Clicked += (_, _) => ShowMainWindow();
        TrayIcon.SetIcons(this, [_tray]);
        LocalizeTray();
    }

    private void LocalizeTray()
    {
        if (_tray?.Menu is { } menu)
        {
            _tray.ToolTipText = Strings.AppTitle;
            ((NativeMenuItem)menu.Items[0]).Header = Strings.Tray_Open;
            ((NativeMenuItem)menu.Items[2]).Header = Strings.Tray_Quit;
        }
    }
}
